#!/usr/bin/env python3
"""v113: reprova o CI quando um pacote NuGet nosso (direto ou indireto) tem falha de segurança ALTA ou CRÍTICA.

Uso (no job de testes, depois do build; segundos):
  dotnet list CDML.sln package --vulnerable --include-transitive --format json > vulneraveis.json
  python3 tools/pacotes-vulneraveis.py vulneraveis.json
  python3 tools/pacotes-vulneraveis.py --prova     (prova negativa: a lista plantada reprova, a limpa passa)

- Alta (High) ou crítica (Critical): sai com código 1 e diz o pacote, a versão, o projeto e o endereço do aviso.
- Moderada ou baixa: só avisa (::warning no GitHub); entram no PR semanal do Dependabot.
- Lista que não dá para ler (o comando falhou, sem rede): sai com código 2. Falha em ler não é "sem falha".
O que fazer quando reprova: docs/qualidade/bibliotecas-com-falha.md.
"""
import json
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


def conferir(dados: dict) -> int:
    lista = achados(dados)
    graves = [a for a in lista if a[0].lower() in GRAVES]
    for gravidade, pacote, versao, projeto, tipo, aviso in lista:
        grave = gravidade.lower() in GRAVES
        print(f"{'::error' if grave else '::warning'} title=Pacote com falha de segurança::{pacote} {versao} ({tipo}, em {projeto}): {gravidade}. {aviso}")
    if graves:
        print(f"pacotes-vulneraveis: {len(graves)} falha(s) alta(s) ou crítica(s). Atualize o pacote (docs/qualidade/bibliotecas-com-falha.md).")
        return 1
    print(f"pacotes-vulneraveis: nenhuma falha alta ou crítica ({len(lista)} moderada(s) ou baixa(s)).")
    return 0


def prova() -> int:
    def lista(gravidade: str | None) -> dict:
        falhas = [] if gravidade is None else [{"severity": gravidade, "advisoryurl": "https://exemplo.invalid/aviso"}]
        return {"projects": [{"path": "/x/Fictício.csproj", "frameworks": [{"framework": "net8.0", "transitivePackages": [
            {"id": "Pacote.Ficticio", "resolvedVersion": "1.0.0", "vulnerabilities": falhas}]}]}, {"path": "/x/SemNada.csproj"}]}
    esperado = {"Critical": 1, "High": 1, "Moderate": 0, "Low": 0, None: 0}
    ok = all(conferir(lista(g)) == codigo for g, codigo in esperado.items())
    print("Prova negativa: alta e crítica reprovam; moderada, baixa e lista limpa passam." if ok else "PROVA FALHOU")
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
        print(f"::error title=Pacotes vulneráveis::não consegui ler a lista ({erro}); o comando dotnet list falhou?")
        return 2
    return conferir(dados)


if __name__ == "__main__":
    sys.exit(main())
