#!/usr/bin/env python3
"""Transforma os achados dos robôs (TestResults/robos/achados.json) em issues do GitHub.

Um defeito, uma issue. A "assinatura" do defeito é o robô, a tela e o problema sem números (largura,
ids, portas, horários), então o mesmo defeito achado de novo vira COMENTÁRIO na issue que já existe.
Se a issue estava fechada (o defeito voltou), ela é reaberta. Cada issue leva o rótulo "robô" e o do
módulo, o passo a passo, a semente para repetir e o link da execução (com as capturas no artefato).

Roda no GitHub Actions, depois de uma falha dos robôs na main ou na madrugada (nunca em PR: falha de
PR é de quem abriu o PR). Usa o gh com o GH_TOKEN da execução.

Uso:
  tools/robos-para-issues.py [pasta]            # padrão: TestResults/robos
  tools/robos-para-issues.py --simular [pasta]  # só mostra o que faria (sem gh); para conferir à mão
"""
import hashlib
import json
import os
import pathlib
import re
import subprocess
import sys

ROTULO = "robô"
LIMITE_DE_ISSUES_NOVAS = 10  # uma rodada ruim não inunda a lista: o resto fica no relatório da execução
MODULOS = [  # (começo do endereço, rótulo do módulo); o primeiro que casar vale
    ("/recepcao", "recepção"), ("/minha-agenda", "recepção"), ("/recados", "recepção"),
    ("/faturamento", "faturamento"), ("/configuracao", "cadastros"), ("/indicadores", "análise"),
    ("(", "ambiente"), ("/acessos", "acesso"), ("/minha-conta", "acesso"), ("/entrar", "acesso"),
]
CORES = {ROTULO: "b60205", "recepção": "0e8a16", "faturamento": "1d76db", "financeiro": "5319e7",
         "cadastros": "c5def5", "análise": "fbca04", "acesso": "d93f0b", "início": "bfdadc", "ambiente": "000000"}


def modulo(tela: str) -> str:
    if tela in ("/", ""):
        return "início"
    for comeco, rotulo in MODULOS:
        if tela.startswith(comeco):
            return rotulo
    return "financeiro"


def sem_numeros(texto: str) -> str:
    """O problema sem o que muda de uma rodada para outra: endereço com porta, ids, números, aspas com id."""
    texto = re.sub(r"https?://[^/\s]+", "", texto)
    texto = re.sub(r"'[A-Za-z0-9_\-]{16,}'", "'…'", texto)
    texto = re.sub(r"\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", "#", texto)
    texto = re.sub(r"\d+", "#", texto)
    return re.sub(r"\s+", " ", texto).strip()


def assinatura(robo: str, tela: str, problema: str) -> str:
    # "Roteiro · todas as telas em 1024" e "… em 1366" são o mesmo robô; o explorador é um só.
    momento = os.environ.get("CDML_RELOGIO", "")
    return hashlib.sha1(f"{sem_numeros(robo)}|{tela}|{sem_numeros(problema)}{'|' + momento if momento else ''}".encode()).hexdigest()[:16]


def execucao() -> str:
    """O link da execução do GitHub Actions, em markdown; fora dele, só o texto."""
    servidor, repo, numero = (os.environ.get(k) for k in ("GITHUB_SERVER_URL", "GITHUB_REPOSITORY", "GITHUB_RUN_ID"))
    return f"[execução]({servidor}/{repo}/actions/runs/{numero})" if servidor and repo and numero else "execução local"


def rastro(achado: dict) -> list[str]:
    """v97: o endereço na hora da falha e as últimas navegações (o ?acao= ainda estava lá? a página recarregou?)."""
    linhas = []
    if achado.get("endereco"):
        linhas += [f"**Endereço na falha:** `{achado['endereco']}`", ""]
    if achado.get("navegacoes"):
        linhas += ["<details><summary>Últimas navegações</summary>", "", *[f"- `{n}`" for n in achado["navegacoes"]], "", "</details>", ""]
    return linhas


def corpo(achado: dict, problema: str, notas: list, marca: str) -> str:
    passos = "\n".join(f"{i}. {p}" for i, p in enumerate(achado["passos"], 1))
    outros = [p for p in achado["problemas"] if p != problema]
    linhas = [
        f"O **{achado['robo']}** achou um defeito em `{achado['tela']}`, em {achado['largura']} px.",
        *([f"Com o relógio da clínica fixado em **{os.environ['CDML_RELOGIO']}** (`CDML_RELOGIO`, lição 1 do CI): reproduza com "
           f"`CDML_RELOGIO={os.environ['CDML_RELOGIO']}`."] if os.environ.get("CDML_RELOGIO") else []),
        "",
        "**O que deu errado**",
        "",
        "```",
        problema,
        "```",
    ]
    if outros:
        linhas += ["", "Na mesma hora o vigia viu também:", ""] + [f"- `{o}`" for o in outros]
    linhas += ["", "**Passo a passo**", "", passos, ""] + rastro(achado) + [
        f"**Captura e registro do servidor:** no artefato da {execucao()}"
        + (f" (`{achado['captura']}`, `servidor.log`)." if achado.get("captura") else " (`servidor.log`)."),
    ]
    if notas:
        linhas += ["", "**Contexto da rodada**", ""] + [f"- {n}" for n in notas]
    linhas += [
        "", "**Para corrigir:** reproduza com o passo a passo (ou com a semente acima, `CDML_ROBOS_SEMENTE`), corrija e",
        "acrescente ao roteiro o passo que reprova sem a correção (`tests/CDML.Robos`). No PR, escreva `Closes #<este número>`",
        "(a palavra tem de ser a do GitHub, em inglês, para a issue fechar sozinha quando o PR entrar).",
        "Se não for defeito, ensine o vigia a ignorar (`tests/CDML.Robos/Apoio/Vigia.cs`) e feche com o motivo.",
        "", f"<!-- assinatura do robô: {marca} -->",
        f"Assinatura: `{marca}` (o robô comenta aqui se achar o mesmo defeito de novo)",
    ]
    return "\n".join(linhas)


def comentario(achado: dict) -> str:
    passos = "\n".join(f"{i}. {p}" for i, p in enumerate(achado["passos"], 1))
    return (f"Visto de novo pelo **{achado['robo']}** em {achado['largura']} px ({execucao()}).\n\n"
            f"<details><summary>Passo a passo desta vez</summary>\n\n{passos}\n\n</details>"
            + ("\n\n" + "\n".join(rastro(achado)) if rastro(achado) else ""))


def titulo(achado: dict, problema: str) -> str:
    curto = problema.split("\n")[0]
    curto = curto if len(curto) <= 90 else curto[:89] + "…"
    # Lote "robôs no relógio" (lição 1 do CI): o momento fixado vai no título, porque só acontece naquele dia/hora.
    momento = os.environ.get("CDML_RELOGIO")
    return f"[robô{' · ' + momento if momento else ''}] {achado['tela']}: {curto}"


class GitHub:
    def __init__(self, simular: bool):
        self.simular = simular

    def gh(self, *args: str, entrada: str | None = None) -> str:
        if self.simular:
            print("gh " + " ".join(a if " " not in a else repr(a) for a in args)[:300])
            return "[]" if "list" in args else ""
        r = subprocess.run(["gh", *args], input=entrada, capture_output=True, text=True, check=False)
        if r.returncode != 0:
            raise RuntimeError(f"gh {' '.join(args[:3])}… falhou: {r.stderr.strip()}")
        return r.stdout

    def garantir_rotulos(self, rotulos: set) -> None:
        for r in sorted(rotulos):
            self.gh("label", "create", r, "--color", CORES.get(r, "ededed"), "--force",
                    "--description", "Achado pelos robôs de teste" if r == ROTULO else f"Módulo {r}")

    def achar(self, marca: str) -> dict | None:
        saida = self.gh("issue", "list", "--label", ROTULO, "--state", "all", "--search", f"{marca} in:body",
                        "--json", "number,state", "--limit", "5")
        achadas = json.loads(saida or "[]")
        abertas = [i for i in achadas if i["state"] == "OPEN"]
        return (abertas or achadas or [None])[0]


def main() -> int:
    args = [a for a in sys.argv[1:] if a != "--simular"]
    simular = "--simular" in sys.argv
    pasta = pathlib.Path(args[0] if args else "TestResults/robos")
    arquivo = pasta / "achados.json"
    if not arquivo.exists():
        print(f"Sem {arquivo}: os robôs não chegaram a gravar o relatório (falha antes de subir?). Nada a abrir.")
        return 0

    dados = json.loads(arquivo.read_text(encoding="utf-8"))
    notas, achados = dados.get("notas", []), dados.get("achados", [])
    if not achados:
        print("Nenhum achado nesta rodada.")
        return 0

    # Um defeito por (robô, tela, problema sem números); repetições na mesma rodada viram um só.
    unicos: dict[str, tuple[dict, str]] = {}
    for a in achados:
        for p in a["problemas"]:
            unicos.setdefault(assinatura(a["robo"], a["tela"], p), (a, p))

    github = GitHub(simular)
    github.garantir_rotulos({ROTULO} | {modulo(a["tela"]) for a, _ in unicos.values()})
    novas = 0
    for marca, (achado, problema) in unicos.items():
        existente = github.achar(marca)
        if existente:
            numero = str(existente["number"])
            if existente["state"] != "OPEN":
                github.gh("issue", "reopen", numero)
                github.gh("issue", "comment", numero, "--body", "**O defeito voltou.**\n\n" + comentario(achado))
                print(f"#{numero} reaberta: {problema[:80]}")
            else:
                github.gh("issue", "comment", numero, "--body", comentario(achado))
                print(f"#{numero} comentada: {problema[:80]}")
            continue
        if novas >= LIMITE_DE_ISSUES_NOVAS:
            print(f"Limite de {LIMITE_DE_ISSUES_NOVAS} issues novas por rodada: o resto está no relatório da execução.")
            break
        github.gh("issue", "create", "--title", titulo(achado, problema), "--body-file", "-",
                  "--label", ROTULO, "--label", modulo(achado["tela"]), entrada=corpo(achado, problema, notas, marca))
        novas += 1
        print(f"Issue nova: {titulo(achado, problema)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
