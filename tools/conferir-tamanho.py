#!/usr/bin/env python3
"""Orçamento de tamanho (plano das páginas grandes, item 11; dono, 30/11/2026).

Uso:
  python3 tools/conferir-tamanho.py              (roda no CI junto com os outros tools/conferir-*.py, em segundos)
                                                 Rode DEPOIS do git add: a lista vem do git ls-files, e o arquivo novo
                                                 ainda fora do git não é contado.
  python3 tools/conferir-tamanho.py --atualizar  (regrava a base: só DESCE e acrescenta os arquivos novos já dentro do limite)
  python3 tools/conferir-tamanho.py --provar     (prova negativa: o erro plantado reprova e o certo passa)

As regras, para o código de src/, tests/ e tools/ (.cs, .razor, .css, .js, .py):
- **Arquivo novo** (fora da base tools/tamanhos.json): até 400 linhas.
- **Arquivo que já existia:** pode crescer até 800 linhas. O que já passava de 800 em 30/11/2026 (Agenda, RecepcaoDoDia e outros)
  não cresce nem uma linha: o que entra sai em componente ou em classe. Para crescer, divida.
- A base só desce: quem diminui um arquivo grande roda --atualizar para o teto descer junto. Arquivo apagado sai da base.
Ficam de fora as migrações (código gerado) e as pastas de prova das conferências.
Sai com código 1 se algum arquivo passar do orçamento.
"""
import json
import subprocess
import sys
import tempfile
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
BASE = RAIZ / "tools" / "tamanhos.json"
PASTAS = ("src", "tests", "tools")
EXTENSOES = {".cs", ".razor", ".css", ".js", ".py"}
NOVO = 400
EXISTENTE = 800


def fora(caminho: str) -> bool:
    return "/Migracoes/" in caminho or caminho.endswith(".Designer.cs") or "/padroes-provas/" in caminho or "/bin/" in caminho or "/obj/" in caminho


def arquivos(raiz: Path) -> dict[str, int]:
    """Os arquivos de código e as linhas de cada um (pelo git quando há repositório, senão pela pasta)."""
    try:
        saida = subprocess.run(["git", "ls-files", *PASTAS], cwd=raiz, capture_output=True, text=True, check=True).stdout.split("\n")
        nomes = [n for n in saida if n]
    except (subprocess.CalledProcessError, FileNotFoundError):
        nomes = [str(p.relative_to(raiz)) for pasta in PASTAS if (raiz / pasta).exists() for p in (raiz / pasta).rglob("*") if p.is_file()]
    medidas = {}
    for nome in nomes:
        if Path(nome).suffix not in EXTENSOES or fora("/" + nome):
            continue
        arquivo = raiz / nome
        if arquivo.is_file():
            with arquivo.open(encoding="utf-8", errors="replace") as f:
                medidas[nome] = sum(1 for _ in f)
    return medidas


def teto(nome: str, base: dict[str, int]) -> int:
    if nome not in base:
        return NOVO
    return max(EXISTENTE, base[nome]) if base[nome] <= EXISTENTE else base[nome]


def conferir(medidas: dict[str, int], base: dict[str, int]) -> list[str]:
    achados = []
    for nome, linhas in sorted(medidas.items()):
        limite = teto(nome, base)
        if linhas > limite:
            if nome not in base:
                motivo = f"arquivo novo com {linhas} linhas (o limite é {NOVO}): divida em partes"
            elif base[nome] > EXISTENTE:
                motivo = f"já passava de {EXISTENTE} ({base[nome]} linhas) e cresceu para {linhas}: o que entra sai em componente ou em classe"
            else:
                motivo = f"passou de {EXISTENTE} linhas ({linhas}): divida antes de crescer"
            achados.append(f"{nome}: {motivo}")
    return achados


def atualizar(medidas: dict[str, int], base: dict[str, int]) -> dict[str, int]:
    """Só desce: arquivo apagado sai; o que encolheu leva o teto junto; o novo entra só se já cabe no limite de novo."""
    nova = {}
    for nome, linhas in medidas.items():
        if nome in base:
            nova[nome] = min(base[nome], max(linhas, 0)) if base[nome] > EXISTENTE else base[nome]
        elif linhas <= NOVO:
            nova[nome] = linhas
    return dict(sorted(nova.items()))


def provar() -> int:
    """Prova negativa numa pasta de mentira: o novo grande, o grande que cresceu e o existente acima de 800 reprovam; o resto passa."""
    with tempfile.TemporaryDirectory() as pasta:
        raiz = Path(pasta)
        (raiz / "src").mkdir()
        def escrever(nome: str, linhas: int) -> None:
            (raiz / "src" / nome).write_text("x\n" * linhas, encoding="utf-8")
        base = {"src/Grande.razor": 900, "src/Media.razor": 500, "src/Pequena.cs": 100}
        casos = [
            ("novo de 401 linhas", "src/Nova.razor", 401, True),
            ("novo de 400 linhas", "src/Nova.razor", 400, False),
            ("grande que cresceu 1 linha", "src/Grande.razor", 901, True),
            ("grande que encolheu", "src/Grande.razor", 850, False),
            ("existente que passou de 800", "src/Media.razor", 801, True),
            ("existente que cresceu até 800", "src/Media.razor", 800, False),
            ("pequeno existente que cresceu até 700", "src/Pequena.cs", 700, False),
        ]
        erros = 0
        for descricao, nome, linhas, deve_reprovar in casos:
            for f in (raiz / "src").glob("*"):
                f.unlink()
            escrever(nome.split("/")[1], linhas)
            reprovou = bool(conferir(arquivos(raiz), base))
            situacao = "ok " if reprovou == deve_reprovar else "ERRO"
            erros += situacao == "ERRO"
            print(f"{situacao} {descricao}: {'reprovou' if reprovou else 'passou'}")
        if erros:
            print("Prova negativa FALHOU: a regra não separa o certo do errado.")
            return 1
        print("Prova negativa: o erro plantado reprova e o certo passa.")
        return 0


def main() -> int:
    if "--provar" in sys.argv:
        return provar()
    medidas = arquivos(RAIZ)
    base = json.loads(BASE.read_text(encoding="utf-8")) if BASE.exists() else {}
    if "--atualizar" in sys.argv or not BASE.exists():
        nova = atualizar(medidas, base) if base else dict(sorted(medidas.items()))
        BASE.write_text(json.dumps(nova, ensure_ascii=False, indent=0) + "\n", encoding="utf-8")
        print(f"tamanhos.json: {len(nova)} arquivos na base.")
        return 0
    achados = conferir(medidas, base)
    if achados:
        print("Orçamento de tamanho (arquivo novo até 400 linhas; o que existia, até 800; o que já passava de 800 não cresce):")
        for a in achados:
            print("  - " + a)
        return 1
    grandes = sum(1 for n, l in medidas.items() if l > EXISTENTE)
    print(f"Orçamento de tamanho: ok ({len(medidas)} arquivos; {grandes} acima de {EXISTENTE} linhas, presos no tamanho de 30/11).")
    # A prova negativa roda junto (segundos): uma regra quebrada não passa calada no CI.
    return provar()


if __name__ == "__main__":
    sys.exit(main())
