#!/usr/bin/env python3
"""v113: AVISA no CI quando um pacote NuGet nosso (direto ou indireto) tem falha de segurança. Nunca reprova.

Uso (no job de testes, depois do build; segundos):
  dotnet list CDML.sln package --vulnerable --include-transitive --format json > vulneraveis.json
  python3 tools/pacotes-vulneraveis.py vulneraveis.json
  python3 tools/pacotes-vulneraveis.py --prova     (prova: a lista plantada é classificada certo; não escreve anotação)

Dono, 04/12/2026: é aviso, não trava. O passo sai sempre com código 0.
- Alta (High) ou crítica (Critical): anotação ::warning com "ALTA/CRÍTICA" na frente e linha no resumo do job.
- Moderada ou baixa: ::warning; entram no PR semanal do Dependabot.
- Lista que não dá para ler (o comando falhou, sem rede): ::warning dizendo que NADA foi conferido. Não ler não é "sem falha".
Quem trata o aviso e como: docs/qualidade/bibliotecas-com-falha.md.
"""
import json
import os
import sys
from pathlib import Path

GRAVES = {"high", "critical"}


def achados(dados: dict) -> list[tuple[str, str, str, str, str, str]]:
    """(gravidade, pacote, versão, projeto, direto|indireto, aviso), sem repetir o mesmo pacote no mesmo projeto."""
    vistos, saida = set(), []
    for projeto in dados["projects"]:
        nome = Path(projeto["path"]).stem
        for alvo in projeto.get("frameworks", []):
            for chave, tipo in (("topLevelPackages", "direto"), ("transitivePackages", "indireto")):
                for pacote in alvo.get(chave, []):
                    for falha in pacote.get("vulnerabilities", []):
                        item = (falha["severity"], pacote["id"], pacote.get("resolvedVersion", "?"), nome, tipo, falha.get("advisoryurl", ""))
                        if item not in vistos:
                            vistos.add(item)
                            saida.append(item)
    return saida


def resumir(linhas: list[str]) -> None:
    """Escreve no resumo do job (GITHUB_STEP_SUMMARY), quando há."""
    destino = os.environ.get("GITHUB_STEP_SUMMARY")
    if destino:
        with open(destino, "a", encoding="utf-8") as arquivo:
            arquivo.write("\n".join(["### Pacotes com falha de segurança", "", *linhas, ""]) + "\n")


def conferir(dados: dict, anotar: bool = True) -> int:
    """Devolve quantas falhas altas ou críticas há. Com anotar, escreve os avisos e o resumo do job."""
    lista = achados(dados)
    graves = [a for a in lista if a[0].lower() in GRAVES]
    if not anotar:
        return len(graves)
    linhas = []
    for gravidade, pacote, versao, projeto, tipo, aviso in sorted(lista, key=lambda a: a[0].lower() not in GRAVES):
        marca = "ALTA/CRÍTICA: " if gravidade.lower() in GRAVES else ""
        print(f"::warning title=Pacote com falha de segurança::{marca}{pacote} {versao} ({tipo}, em {projeto}): {gravidade}. {aviso}")
        linhas.append(f"- {marca}`{pacote}` {versao} ({tipo}, em {projeto}): {gravidade}. {aviso}")
    frase = (f"pacotes-vulneraveis: {len(graves)} falha(s) alta(s) ou crítica(s) e {len(lista) - len(graves)} moderada(s) ou baixa(s). "
             "É aviso: o CI não reprova. Ver docs/qualidade/bibliotecas-com-falha.md.") if lista else "pacotes-vulneraveis: nenhum pacote com falha conhecida."
    print(frase)
    resumir(linhas + ["", frase] if linhas else [frase])
    return len(graves)


def prova() -> int:
    def lista(gravidade: str | None) -> dict:
        falhas = [] if gravidade is None else [{"severity": gravidade, "advisoryurl": "https://exemplo.invalid/aviso"}]
        return {"projects": [{"path": "/x/Fictício.csproj", "frameworks": [{"framework": "net8.0", "transitivePackages": [
            {"id": "Pacote.Ficticio", "resolvedVersion": "1.0.0", "vulnerabilities": falhas}]}]}, {"path": "/x/SemNada.csproj"}]}
    esperado = {"Critical": 1, "High": 1, "Moderate": 0, "Low": 0, None: 0}
    # Sem anotação: a lista plantada não pode aparecer como aviso de verdade num run verde.
    ok = all(conferir(lista(g), anotar=False) == graves for g, graves in esperado.items())
    print("Prova: alta e crítica contam como graves; moderada, baixa e lista limpa não." if ok else "PROVA FALHOU: a classificação das gravidades mudou.")
    return 0 if ok else 1


def main() -> int:
    if len(sys.argv) == 2 and sys.argv[1] == "--prova":
        return prova()
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    try:
        texto = Path(sys.argv[1]).read_text(encoding="utf-8")
        dados = json.loads(texto[texto.index("{"):])
        dados["projects"]
    except (OSError, ValueError, KeyError) as erro:
        frase = f"não consegui ler a lista ({erro}); o comando dotnet list falhou? NADA foi conferido neste run."
        print(f"::warning title=Pacotes vulneráveis::{frase}")
        resumir([frase])
        return 0
    # O dotnet list devolve "problems" quando não alcançou a fonte dos avisos: a lista limpa, aí, não quer dizer "sem falha".
    problemas = [p.get("text", "") for p in dados.get("problems", []) if p.get("level", "").lower() in ("error", "warning")]
    if problemas:
        frase = f"o dotnet list avisou de {len(problemas)} problema(s) ao ler os avisos ({problemas[0][:200]}); a lista pode estar incompleta."
        print(f"::warning title=Pacotes vulneráveis::{frase}")
        resumir([frase])
    conferir(dados)
    return 0


if __name__ == "__main__":
    sys.exit(main())
