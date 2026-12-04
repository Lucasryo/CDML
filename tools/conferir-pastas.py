#!/usr/bin/env python3
"""Cada recurso novo numa pasta só (docs/decisoes/recurso-numa-pasta-so.md; rodada v113, 04/12/2026).

Uso:
  python3 tools/conferir-pastas.py              (roda no CI junto com os outros tools/conferir-*.py, em segundos)
                                                Rode DEPOIS do git add: a lista vem do git ls-files.
  python3 tools/conferir-pastas.py --atualizar  (regrava a base tools/pastas.json: só DESCE; quem integra a rodada roda)
  python3 tools/conferir-pastas.py --provar     (prova negativa: o erro plantado reprova e o certo passa)

A regra, para o código de src/ e tests/ (.cs, .razor, .css, .js):
- **Pasta com até 20 arquivos soltos** (arquivos direto nela, sem contar as subpastas): pode receber arquivo até chegar a 20.
- **Pasta que já tinha mais de 20 em 04/12/2026** (Telas/Recepcao, Aplicacao/Recepcao, Testes/Telas e outras): não recebe
  nem um arquivo solto a mais. O recurso novo entra na pasta DELE (Telas/Recepcao/<Recurso>/, Aplicacao/Recepcao/<Recurso>/,
  Testes/Recepcao/<Recurso>/), com o mesmo nome nas camadas.
- A base só desce: quem move arquivos de uma pasta cheia para a pasta do recurso roda --atualizar para o teto descer junto.
Ficam de fora as migrações (código gerado), os robôs do roteiro (pasta única, de propósito: o CI escolhe por nome), o wwwroot
e as pastas de prova das conferências.
Sai com código 1 se alguma pasta passar do orçamento.
"""
import json
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
BASE = RAIZ / "tools" / "pastas.json"
PASTAS = ("src", "tests")
EXTENSOES = {".cs", ".razor", ".css", ".js"}
LIMITE = 20
FORA = ("/Migracoes/", "/Roteiro/", "/wwwroot/", "/padroes-provas/", "/bin/", "/obj/")


def fora(caminho: str) -> bool:
    return any(trecho in caminho for trecho in FORA)


def soltos(raiz: Path) -> dict[str, int]:
    """Quantos arquivos de código há soltos em cada pasta (pelo git quando há repositório, senão pela pasta)."""
    try:
        saida = subprocess.run(["git", "ls-files", *PASTAS], cwd=raiz, capture_output=True, text=True, check=True).stdout.split("\n")
        nomes = [n for n in saida if n]
    except (subprocess.CalledProcessError, FileNotFoundError):
        nomes = [str(p.relative_to(raiz)) for pasta in PASTAS if (raiz / pasta).exists() for p in (raiz / pasta).rglob("*") if p.is_file()]
    contagem: Counter[str] = Counter()
    for nome in nomes:
        if Path(nome).suffix not in EXTENSOES or fora("/" + nome) or not (raiz / nome).is_file():
            continue
        contagem[str(Path(nome).parent).replace("\\", "/")] += 1
    return dict(contagem)


def teto(pasta: str, base: dict[str, int]) -> int:
    return max(LIMITE, base.get(pasta, 0))


def conferir(medidas: dict[str, int], base: dict[str, int]) -> list[str]:
    achados = []
    for pasta, quantos in sorted(medidas.items()):
        limite = teto(pasta, base)
        if quantos <= limite:
            continue
        if base.get(pasta, 0) > LIMITE:
            motivo = (f"já tinha {base[pasta]} arquivos soltos e passou para {quantos}: o recurso novo entra numa pasta dele "
                      f"({pasta}/<Recurso>/), com o mesmo nome nas outras camadas")
        else:
            motivo = f"passou de {LIMITE} arquivos soltos ({quantos}): separe por recurso, uma pasta para cada um"
        achados.append(f"{pasta}: {motivo}")
    return achados


def atualizar(medidas: dict[str, int], base: dict[str, int]) -> dict[str, int]:
    """Só as pastas acima do limite ficam na base, e só descem; a pasta que voltou a caber em 20 sai dela."""
    nova = {}
    for pasta, quantos in medidas.items():
        if quantos > LIMITE:
            nova[pasta] = min(base[pasta], quantos) if base.get(pasta, 0) > LIMITE else quantos
    return dict(sorted(nova.items()))


def provar() -> int:
    """Prova negativa numa pasta de mentira: a cheia que cresceu e a nova que passou de 20 reprovam; o resto passa."""
    base = {"src/Cheia": 30}
    casos = [
        ("pasta cheia que ganhou 1 arquivo solto", {"src/Cheia": 31}, True),
        ("pasta cheia do mesmo tamanho", {"src/Cheia": 30}, False),
        ("pasta cheia que encolheu", {"src/Cheia": 25}, False),
        ("recurso novo na pasta dele, dentro da cheia", {"src/Cheia": 30, "src/Cheia/Recurso": 6}, False),
        ("pasta nova com 21 arquivos soltos", {"src/Nova": 21}, True),
        ("pasta nova com 20 arquivos soltos", {"src/Nova": 20}, False),
    ]
    erros = 0
    with tempfile.TemporaryDirectory() as lugar:
        for n, (descricao, pastas, deve_reprovar) in enumerate(casos):
            raiz = Path(lugar) / str(n)
            for pasta, quantos in pastas.items():
                (raiz / pasta).mkdir(parents=True, exist_ok=True)
                for i in range(quantos):
                    (raiz / pasta / f"A{i}.cs").write_text("x\n", encoding="utf-8")
            reprovou = bool(conferir(soltos(raiz), base))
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
    medidas = soltos(RAIZ)
    base = json.loads(BASE.read_text(encoding="utf-8")) if BASE.exists() else {}
    if "--atualizar" in sys.argv or not BASE.exists():
        nova = atualizar(medidas, base)
        BASE.write_text(json.dumps(nova, ensure_ascii=False, indent=0) + "\n", encoding="utf-8")
        print(f"pastas.json: {len(nova)} pastas acima de {LIMITE} arquivos soltos, presas no tamanho de hoje.")
        return 0
    achados = conferir(medidas, base)
    if achados:
        print(f"Cada recurso numa pasta só (pasta nova até {LIMITE} arquivos soltos; a que já passava não cresce):")
        for a in achados:
            print("  - " + a)
        return 1
    print(f"Cada recurso numa pasta só: ok ({len(medidas)} pastas; {len(base)} acima de {LIMITE} arquivos soltos, presas no tamanho de 04/12).")
    # A prova negativa roda junto (segundos): uma regra quebrada não passa calada no CI.
    return provar()


if __name__ == "__main__":
    sys.exit(main())
