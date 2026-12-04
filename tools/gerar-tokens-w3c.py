#!/usr/bin/env python3
"""Gera docs/design-system/cdml.tokens.json, no formato Design Tokens do W3C (versão estável 2025.10), a partir de
src/CDML.Web/wwwroot/css/tokens.css. O tokens.css continua sendo a fonte: este arquivo é só a tradução para as ferramentas
que leem o padrão (Figma, Style Dictionary, Tokens Studio). Nenhum valor muda.

Uso:
  python3 tools/gerar-tokens-w3c.py             # regera o arquivo
  python3 tools/gerar-tokens-w3c.py --conferir  # sai com 1 se o arquivo gravado difere do que o tokens.css gera

Grupos (pelo seletor do bloco): base (:root), claro, escuro, papeis (:root, [data-tema]) e movimento-reduzido.
Cada token leva o texto exato do CSS em $extensions["br.com.cdml.css"]: é o que o teste TokensW3cTests compara.
Valor que o padrão não tipa (sombra composta, fonte abreviada, calc, lista) fica em $extensions["br.com.cdml.sem-tipo"] do grupo.
"""
import json
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
CSS = RAIZ / "src" / "CDML.Web" / "wwwroot" / "css" / "tokens.css"
SAIDA = RAIZ / "docs" / "design-system" / "cdml.tokens.json"
EXT_CSS, EXT_SEM_TIPO = "br.com.cdml.css", "br.com.cdml.sem-tipo"

GRUPOS = [
    (r'^:root$', "base"),
    (r'^:root,\s*\[data-tema="claro"\]$', "claro"),
    (r'^\[data-tema="escuro"\]$', "escuro"),
    (r'^:root,\s*\[data-tema\]$', "papeis"),
    (r'^\[data-movimento="reduzido"\]$', "movimento-reduzido"),
    (r'^@supports linear\(\)$', "com-linear"),
]


def blocos(css: str):
    """(seletor, corpo) de cada bloco de declarações, na ordem; o @media de reduzir movimento e o @supports do linear() contam pelo bloco de dentro."""
    css = re.sub(r"/\*.*?\*/", "", css, flags=re.S)
    css = re.sub(r"@font-face\s*\{.*?\}", "", css, flags=re.S)
    reduzido = re.search(r"@media\s*\(prefers-reduced-motion:\s*reduce\)\s*\{\s*:root\s*\{(.*?)\}\s*\}", css, flags=re.S)
    css = re.sub(r"@media[^{]*\{\s*:root\s*\{.*?\}\s*\}", "", css, flags=re.S)
    com_linear = re.search(r"@supports\s*\(animation-timing-function:\s*linear\([^{]*\{\s*:root\s*\{(.*?)\}\s*\}", css, flags=re.S)
    css = re.sub(r"@supports[^{]*\{\s*:root\s*\{.*?\}\s*\}", "", css, flags=re.S)
    for m in re.finditer(r"([^{}]+)\{([^{}]*)\}", css):
        yield m.group(1).strip(), m.group(2)
    if reduzido:
        yield '[data-movimento="reduzido"]', reduzido.group(1)
    if com_linear:
        yield '@supports linear()', com_linear.group(1)


def grupo_de(seletor: str):
    for padrao, nome in GRUPOS:
        if re.match(padrao, seletor):
            return nome
    raise SystemExit(f"tokens.css: bloco sem grupo conhecido: {seletor!r}. Acrescente em GRUPOS (tools/gerar-tokens-w3c.py).")


def ler():
    grupos = {nome: {} for _, nome in GRUPOS}
    for seletor, corpo in blocos(CSS.read_text(encoding="utf-8")):
        g = grupos[grupo_de(seletor)]
        for m in re.finditer(r"(--[A-Za-z0-9_-]+)\s*:\s*([^;]+);", corpo):
            g[m.group(1)[2:]] = " ".join(m.group(2).split())
    return grupos


def cor(hexa: str):
    h = hexa[1:]
    if len(h) in (3, 4):
        h = "".join(c * 2 for c in h)
    canais = [round(int(h[i:i + 2], 16) / 255, 4) for i in (0, 2, 4)]
    valor = {"colorSpace": "srgb", "components": canais, "hex": "#" + h[:6].lower()}
    if len(h) == 8:
        valor["alpha"] = round(int(h[6:8], 16) / 255, 4)
    return valor


def numero(texto: str):
    n = float(texto)
    return int(n) if n == int(n) else n


def tipar(nome: str, bruto: str, grupo: str, grupos):
    """(tipo, valor) no padrão, ou None quando o padrão não tipa o valor."""
    if re.fullmatch(r"#[0-9A-Fa-f]{3,8}", bruto) and len(bruto) in (4, 5, 7, 9):
        return "color", cor(bruto)
    m = re.fullmatch(r"(-?\d+(?:\.\d+)?)(px|rem)", bruto)
    if m:
        return "dimension", {"value": numero(m.group(1)), "unit": m.group(2)}
    m = re.fullmatch(r"(\d+(?:\.\d+)?)(ms|s)", bruto)
    if m:
        return "duration", {"value": numero(m.group(1)), "unit": m.group(2)}
    m = re.fullmatch(r"cubic-bezier\(([^)]+)\)", bruto)
    if m:
        return "cubicBezier", [numero(p.strip()) for p in m.group(1).split(",")]
    if nome.startswith("peso-") and re.fullmatch(r"\d+", bruto):
        return "fontWeight", int(bruto)
    if re.fullmatch(r"-?\d+(?:\.\d+)?", bruto):
        return "number", numero(bruto)
    m = re.fullmatch(r"var\(--([A-Za-z0-9_-]+)\)", bruto)
    if m:
        alvo = m.group(1)
        for onde in (grupo, "base", "claro"):   # o apelido aponta para o próprio grupo, a base ou o tema padrão
            if alvo in grupos[onde] and tipar(alvo, grupos[onde][alvo], onde, grupos):
                tipo, _ = tipar(alvo, grupos[onde][alvo], onde, grupos)
                return tipo, "{" + onde + "." + alvo + "}"
    return None


def montar():
    grupos = ler()
    saida = {
        "$description": "Tokens do design system v6 do CDML no formato Design Tokens do W3C (2025.10). Gerado por tools/gerar-tokens-w3c.py a partir de src/CDML.Web/wwwroot/css/tokens.css; não edite à mão.",
    }
    for nome_do_grupo, tokens in grupos.items():
        g, sem_tipo = {}, {}
        for nome, bruto in tokens.items():
            tipado = tipar(nome, bruto, nome_do_grupo, grupos)
            if tipado:
                g[nome] = {"$type": tipado[0], "$value": tipado[1], "$extensions": {EXT_CSS: bruto}}
            else:
                sem_tipo[nome] = bruto
        if sem_tipo:
            g["$extensions"] = {EXT_SEM_TIPO: sem_tipo}
        saida[nome_do_grupo] = g
    return json.dumps(saida, ensure_ascii=False, indent=2) + "\n"


def main():
    novo = montar()
    if "--conferir" in sys.argv:
        atual = SAIDA.read_text(encoding="utf-8") if SAIDA.exists() else ""
        if atual != novo:
            print("cdml.tokens.json difere do tokens.css. Rode: python3 tools/gerar-tokens-w3c.py", file=sys.stderr)
            return 1
        print("cdml.tokens.json confere com o tokens.css.")
        return 0
    SAIDA.write_text(novo, encoding="utf-8")
    dados = json.loads(novo)
    total = sum(len([k for k in g if not k.startswith("$")]) + len(g.get("$extensions", {}).get(EXT_SEM_TIPO, {})) for k, g in dados.items() if isinstance(g, dict))
    print(f"{SAIDA.relative_to(RAIZ)}: {total} tokens.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
