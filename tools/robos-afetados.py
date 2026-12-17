#!/usr/bin/env python3
"""Quais robôs rodam neste PR (CI seletivo, dono 24/11/2026: "30 min de CI para falhar é foda; rodar só o alterado").

Uso: python3 tools/robos-afetados.py <mudou.txt> [--completo]
Escreve no $GITHUB_OUTPUT (ou na saída, sem ele):
  modo=completo|seletivo
  matriz=<JSON da matriz do job robos-do-roteiro: {"include": [{"parte": ..., "filtro": ...}, ...]}>
e explica a escolha na saída (aparece no log do job "mudancas").

Regras:
- main, rodada manual "completo" e PR que mexe no que é de todas as telas (Design/, wwwroot/, Moldura/, Components/, Entrada/,
  Previa/, Program.cs, a infraestrutura, a base dos robôs, o próprio CI) → a bateria COMPLETA, nas 3 partes fixas e a sobra em
  PARTES_DA_SOBRA partes do mesmo tamanho.
- PR que mexe em tela, componente, contrato ou regra de uma área → a FUMAÇA (todas as telas em 1366 e o login) e os robôs
  afetados: o robô que mudou; os que citam a rota (@page) ou o item do menu da tela mudada (e das telas que usam o componente
  mudado); sem citação direta, os robôs da área inteira. Arquivo de src/ que não se liga a nenhuma área → completo (na dúvida,
  roda tudo).
- Muitos robôs afetados (mais de 60% do tempo total) → completo; o resto vai em partes de até ~4 min (tools/robos-duracoes.json,
  o tempo de cada robô no CI de 24/11), no máximo 3, além da fumaça.
"""
import json
import os
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
WEB = RAIZ / "src" / "CDML.Web"
ROBOS = RAIZ / "tests" / "CDML.Robos"

# A bateria completa (a mesma de antes do seletivo). Mapa do corpo e folhas A4 ficam juntos: a evolução impressa usa o exame
# por região que o robô do mapa grava.
_PESADOS = ["MapaDoCorpoTests", "DocumentosA4EmPdfTests", "FinanceiroResponsivoTests", "RoteiroDaRecepcaoTests"]
_TRES_FIXAS = [
    {"parte": "telas-1024", "filtro": "FullyQualifiedName~TodasAsTelasTests&FullyQualifiedName~1024"},
    {"parte": "telas-demais", "filtro": "FullyQualifiedName~TodasAsTelasTests&FullyQualifiedName!~1024"},
    {"parte": "mapa-a4-financeiro", "filtro": "|".join(f"FullyQualifiedName~{c}" for c in _PESADOS)},
]
# v120 (issue #3): a parte "demais" era a sobra de todo robô fora das 3 fixas, numa fila só (uma coleção do xUnit, uma prévia),
# e cresceu de ~10 para 44 min: bateu no teto de 45 e foi cancelada. Agora a sobra vai em PARTES_DA_SOBRA partes do mesmo tamanho
# (tools/robos-duracoes.json, medido no CI da v120), cada uma com banco e prévia próprios. As primeiras levam os robôs pelo nome; a
# última é o "resto" pelo filtro negativo: robô novo, sem tempo medido ou fora do Roteiro cai nela sozinho, e nada deixa de rodar.
PARTES_DA_SOBRA = 5


def _sobra_em_partes(classes: list[str], duracoes: dict[str, int], partes: int = PARTES_DA_SOBRA) -> list[dict]:
    fixas = ["TodasAsTelasTests", *_PESADOS]
    sobra = sorted((c for c in set(classes) if not any(f in c for f in fixas)), key=lambda c: (-int(duracoes.get(c, 30)), c))
    tempo = lambda caixa: sum(int(duracoes.get(c, 30)) for c in caixa)
    caixas: list[list[str]] = [[] for _ in range(partes)]
    for c in sobra:   # o mais pesado primeiro, na parte mais leve
        min(caixas, key=tempo).append(c)
    caixas.sort(key=tempo, reverse=True)   # a mais leve vira o resto (ela ganha o que não tem tempo medido)
    nomeadas = [sorted(c) for c in caixas[:-1] if c]
    matriz = [
        {"parte": f"demais-{i}", "filtro": "|".join(f"FullyQualifiedName~.{c}." for c in caixa)}
        for i, caixa in enumerate(nomeadas, 1)
    ]
    resto = [f"FullyQualifiedName!~{c}" for c in fixas] + [f"FullyQualifiedName!~.{c}." for caixa in nomeadas for c in caixa]
    matriz.append({"parte": f"demais-{len(matriz) + 1}", "filtro": "&".join(resto)})
    return matriz


def completa() -> list[dict]:
    """A bateria completa: as 3 partes fixas e a sobra em partes do mesmo tamanho."""
    duracoes = json.loads(ler(RAIZ / "tools" / "robos-duracoes.json") or "{}")
    return _TRES_FIXAS + _sobra_em_partes(list(robos()), duracoes)

# A fumaça de todo PR: todas as telas em 1366 (abre, não corta, sem erro) e a entrada/acessos (o login).
FUMACA = {"parte": "fumaca", "filtro": "FullyQualifiedName~.TodasAsTelasTests.Toda_tela_abre_inteira_em_1366|FullyQualifiedName~.RoteiroDosAcessosTests."}
NA_FUMACA = {"RoteiroDosAcessosTests"}

# O que é de todas as telas: mexeu, roda tudo.
COMPARTILHADO = re.compile(
    r"^(src/CDML\.Web/(Design|wwwroot|Moldura|Components|Entrada|Previa|Implantacao|Properties)/"
    r"|src/CDML\.Web/[^/]+$"                       # Program.cs, _Imports.razor, RegistroDasTelas.cs, appsettings, csproj
    r"|src/CDML\.Infraestrutura/(Persistencia|Identidade|Arquivos)/|src/CDML\.Infraestrutura/[^/]+$"
    r"|src/CDML\.(Dominio|Aplicacao)/[^/]+$"
    r"|src/[^/]+$"
    r"|tests/CDML\.Robos/(?!Roteiro/[^/]+Tests\.cs$)"   # a base dos robôs (Apoio, Ajuda, csproj); um robô só não é base
    r"|\.github/|tools/robos-afetados\.py$|tools/robos-duracoes\.json$|global\.json$|Directory\.|[^/]*\.sln$)"
)

# Pasta de regra (Dominio/Aplicacao/Infraestrutura) → pasta de telas. Sem par aqui e sem pasta de telas igual: completo.
AREA_DAS_TELAS = {
    "Recepcao": ["Telas/Recepcao"], "Consultorio": ["Telas/Consultorio"], "Financeiro": ["Telas/Financeiro"],
    "Cobranca": ["Telas/Financeiro"], "Faturamento": ["Telas/Faturamento"], "Analise": ["Telas/Analise"],
    "Equipe": ["Telas/Equipe"], "Crm": ["Telas/Recepcao"], "Cadastros": ["Telas/Configuracao"],
    "Implantacao": ["Telas/Configuracao"], "Integracoes": ["Telas/Configuracao"], "Email": ["Telas/Configuracao"],
    "Portal": ["Portal"], "Treinamento": [],
}

PAGINA = re.compile(r'^@page\s+"([^"]+)"', re.M)
ITEM_DO_MENU = re.compile(r'new\("([^"]*)",\s*"([^"]+)"')
CLASSE = re.compile(r"\bclass\s+(\w+Tests)\b")


def ler(p: Path) -> str:
    try:
        return p.read_text(encoding="utf-8")
    except (OSError, UnicodeDecodeError):
        return ""


def robos() -> dict[str, str]:
    """Os robôs do roteiro: classe → texto do arquivo."""
    achados = {}
    for f in sorted((ROBOS / "Roteiro").glob("*Tests.cs")):
        texto = ler(f)
        for c in CLASSE.findall(texto):
            achados[c] = texto
    return achados


def rotulos_do_menu() -> dict[str, str]:
    """Rota (sem a barra) → o nome do item no menu."""
    texto = ler(WEB / "Moldura" / "MenuDoSistema.cs")
    return {rota.strip("/"): nome for rota, nome in ITEM_DO_MENU.findall(texto) if rota}


def razors() -> list[Path]:
    return sorted(WEB.rglob("*.razor"))


def paginas_que_usam(componente: str, vistos: set[str]) -> list[Path]:
    """As telas (com @page) que usam o componente, direta ou indiretamente (até 3 níveis)."""
    if componente in vistos or len(vistos) > 3:
        return []
    vistos.add(componente)
    uso = re.compile(rf"<{re.escape(componente)}[\s/>]")
    achadas = []
    for r in razors():
        texto = ler(r)
        if not uso.search(texto):
            continue
        if PAGINA.search(texto):
            achadas.append(r)
        else:
            achadas += paginas_que_usam(r.stem, vistos)
    return achadas


def citam(robo: str, rotas: list[str], rotulos: list[str]) -> bool:
    for rota in rotas:
        fixa = rota.split("{")[0].strip("/")
        if not fixa:
            continue   # o Início ("/") é de todos: não serve para escolher
        if "{" in rota:
            if re.search(rf"[\"'/]{re.escape(fixa)}/", robo):
                return True
        elif re.search(rf"[\"'/]{re.escape(fixa)}[\"'?#]", robo):
            return True
    return any(f'"{r}"' in robo for r in rotulos)


def rotas_de(arquivos: list[Path]) -> list[str]:
    return [r for a in arquivos for r in PAGINA.findall(ler(a))]


def escolher(mudou: list[str], completo: bool) -> tuple[str, list[dict], list[str]]:
    por_que = []
    if completo:
        return "completo", completa(), ["pedido: bateria completa"]
    compartilhado = [m for m in mudou if COMPARTILHADO.search(m)]
    if compartilhado:
        return "completo", completa(), [f"mexe no que é de todas as telas: {', '.join(compartilhado[:5])}"]

    todos = robos()
    menu = rotulos_do_menu()
    afetados: set[str] = set()

    def pelas_telas(telas: list[Path], origem: str) -> bool:
        rotas = rotas_de(telas)
        rotulos = [menu[r.strip("/")] for r in rotas if r.strip("/") in menu]
        # O de todas as telas cita toda rota, mas já está na fumaça (1366): só entra inteiro quando o próprio arquivo muda.
        achados = {c for c, t in todos.items() if c not in NA_FUMACA | {"TodasAsTelasTests"} and citam(t, rotas, rotulos)}
        if achados:
            por_que.append(f"{origem} → {', '.join(sorted(achados))}")
        afetados.update(achados)
        return bool(achados)

    def pela_area(pastas: list[str], origem: str):
        telas = [r for p in pastas for r in (WEB / p).rglob("*.razor") if PAGINA.search(ler(r))]
        if not pelas_telas(telas, f"{origem} (área {', '.join(pastas)})"):
            por_que.append(f"{origem}: nenhum robô cita a área; fica a fumaça")

    for m in mudou:
        caminho = RAIZ / m
        partes = m.split("/")
        if not m.startswith(("src/", "tests/CDML.Robos/")):
            continue   # testes de unidade, documentação e ferramentas não mudam a tela
        if m.startswith("tests/CDML.Robos/Roteiro/"):
            nomes = CLASSE.findall(ler(caminho)) or [Path(m).stem]
            afetados.update(nomes)
            por_que.append(f"{m}: o próprio robô")
            continue
        if m.startswith(("src/CDML.Web/Telas/", "src/CDML.Web/Portal/")) and m.endswith((".razor", ".razor.cs", ".razor.css")):
            nome = Path(m).name.split(".")[0]
            tela = caminho.with_name(nome + ".razor")
            telas = [tela] if PAGINA.search(ler(tela)) else paginas_que_usam(nome, set())
            if not pelas_telas(telas, m):
                pasta = "/".join(partes[2:4]) if partes[2] == "Telas" else "Portal"
                pela_area([pasta], m)
            continue
        if m.startswith(("src/CDML.Web/Telas/", "src/CDML.Web/Portal/")):
            pasta = "/".join(partes[2:4]) if partes[2] == "Telas" else "Portal"
            pela_area([pasta], m)
            continue
        if m.startswith(("src/CDML.Web/Contratos/", "src/CDML.Web/Ligacoes/")):
            nome = re.sub(r"(SobreOMotor|SobreOServico|SobreAsLeituras|SobreAsTelas|NaWeb)$", "", Path(m).stem)
            telas = [r for r in razors() if PAGINA.search(ler(r)) and re.search(rf"\b\w*{re.escape(nome)}\w*\b", ler(r))]
            if telas and pelas_telas(telas, m):
                continue
            return "completo", completa(), [f"{m}: não achei a tela que usa \"{nome}\" (na dúvida, tudo)"]
        regra = re.match(r"src/CDML\.(Dominio|Aplicacao|Infraestrutura)/([^/]+)/", m)
        if regra and regra.group(2) in AREA_DAS_TELAS:
            pastas = AREA_DAS_TELAS[regra.group(2)]
            if pastas:
                pela_area(pastas, m)
            continue
        return "completo", completa(), [f"{m}: não se liga a uma área (na dúvida, tudo)"]

    afetados &= set(todos)
    afetados -= NA_FUMACA
    if "TodasAsTelasTests" in afetados:
        return "completo", completa(), por_que + ["o robô de todas as telas mudou: as 6 larguras"]
    if "DocumentosA4EmPdfTests" in afetados:
        afetados.add("MapaDoCorpoTests")   # a evolução impressa usa o exame por região que o robô do mapa grava

    duracoes = json.loads(ler(RAIZ / "tools" / "robos-duracoes.json") or "{}")
    tempo = lambda c: int(duracoes.get(c, 30))
    total = sum(tempo(c) for c in todos if c != "TodasAsTelasTests")
    if afetados and sum(tempo(c) for c in afetados) > 0.6 * total:
        return "completo", completa(), por_que + ["mais de 60% do tempo dos robôs: bateria completa"]

    # Partes de até ~240 s (mais pesado primeiro); a dupla mapa+A4 fica junta.
    grupos = []
    if {"MapaDoCorpoTests", "DocumentosA4EmPdfTests"} <= afetados:
        grupos.append(["MapaDoCorpoTests", "DocumentosA4EmPdfTests"])
        resto = afetados - {"MapaDoCorpoTests", "DocumentosA4EmPdfTests"}
    else:
        resto = set(afetados)
    grupos += [[c] for c in resto]
    grupos.sort(key=lambda g: -sum(tempo(c) for c in g))
    partes_: list[list[str]] = []
    for g in grupos:
        alvo = min(partes_, key=lambda p: sum(tempo(c) for c in p), default=None)
        if alvo is not None and (sum(tempo(c) for c in alvo) + sum(tempo(c) for c in g) <= 240 or len(partes_) >= 3):
            alvo += g
        else:
            partes_.append(list(g))

    matriz = [FUMACA] + [
        {"parte": f"afetados-{i}", "filtro": "|".join(f"FullyQualifiedName~.{c}." for c in sorted(p))}
        for i, p in enumerate(partes_, 1)
    ]
    if not afetados:
        por_que.append("nenhum robô além da fumaça")
    return "seletivo", matriz, por_que


def main() -> int:
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    mudou = [l.strip() for l in Path(sys.argv[1]).read_text(encoding="utf-8").splitlines() if l.strip()]
    modo, matriz, por_que = escolher(mudou, "--completo" in sys.argv)
    print(f"modo: {modo}")
    for p in por_que:
        print(f"  {p}")
    for m in matriz:
        print(f"  parte {m['parte']}: {m['filtro']}")
    saida = os.environ.get("GITHUB_OUTPUT")
    linhas = f"modo={modo}\nmatriz={json.dumps({'include': matriz}, ensure_ascii=False)}\n"
    if saida:
        with open(saida, "a", encoding="utf-8") as f:
            f.write(linhas)
    else:
        print(linhas, end="")
    return 0


if __name__ == "__main__":
    sys.exit(main())
