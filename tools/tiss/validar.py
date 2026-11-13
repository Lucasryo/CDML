#!/usr/bin/env python3
"""Valida um XML do Padrão TISS contra os schemas oficiais da ANS em tools/tiss/xsd/ e confere o hash.

Uso:
    python3 tools/tiss/validar.py arquivo.xml [outro.xml ...]
    python3 tools/tiss/validar.py --sem-hash arquivo.xml      # só o schema
    python3 tools/tiss/validar.py --mostrar-hash arquivo.xml  # imprime o hash calculado

O que confere, nesta ordem:
  1. Que o arquivo é XML bem formado.
  2. Que é válido no schema da versão em tools/tiss/xsd/: a raiz `mensagemTISS` (arquivo de lote,
     o que vai por upload no portal) usa `tissV4_03_00.xsd`; as raízes de web service
     (`loteGuiasWS`, `pedidoElegibilidadeWS`...) usam `tissWebServicesV4_03_00.xsd`.
  3. Que o hash do epílogo (`epilogo/hash` na mensagemTISS, `hash` no web service) é o MD5, em
     hexadecimal, da concatenação do conteúdo das tags, em ISO-8859-1 — a regra do Componente
     Organizacional do Padrão TISS (item 148). Ver "Como o hash é calculado" abaixo.

Saída: 0 = tudo válido; 1 = algum arquivo inválido; 2 = erro de uso ou dependência ausente.

Depende de `lxml` (o Python não valida XSD sozinho): `pip install lxml`.

Como o hash é calculado (a ANS descreve a regra em texto, não em algoritmo; esta é a leitura
adotada, a mesma das ferramentas de mercado):
  - entram, na ordem do documento, os textos dos elementos que NÃO têm elementos filhos;
  - não entram o próprio elemento de hash nem a assinatura digital (`ds:Signature`);
  - o texto entra como está (sem aparar espaços); o espaço de indentação ENTRE tags não entra,
    porque não é conteúdo de tag;
  - os bytes são os do texto em ISO-8859-1; o resultado é o MD5 em hexadecimal minúsculo.
  A operadora é quem decide se aceita: se ela recusar com "5014 - código hash inválido" um arquivo
  que este script aprova, a regra dela difere e precisa ser registrada em docs/faturamento/tiss.md.
"""
from __future__ import annotations

import hashlib
import pathlib
import sys

PASTA_XSD = pathlib.Path(__file__).resolve().parent / "xsd"
VERSAO = "4.03.00"
NS_ANS = "http://www.ans.gov.br/padroes/tiss/schemas"
NS_DS = "http://www.w3.org/2000/09/xmldsig#"
SCHEMA_MENSAGEM = PASTA_XSD / "tissV4_03_00.xsd"
SCHEMA_WEBSERVICE = PASTA_XSD / "tissWebServicesV4_03_00.xsd"

try:
    from lxml import etree
except ImportError:  # pragma: no cover - depende do ambiente
    print("Falta a biblioteca lxml, que valida XML contra XSD. Instale com: pip install lxml", file=sys.stderr)
    sys.exit(2)


def _sem_rede() -> "etree.XMLParser":
    """Parser que não busca nada na internet (DTD, entidade externa) — o schema é local."""
    return etree.XMLParser(no_network=True, resolve_entities=False, load_dtd=False)


_schemas: dict[pathlib.Path, "etree.XMLSchema"] = {}


def _schema(caminho: pathlib.Path) -> "etree.XMLSchema":
    if caminho not in _schemas:
        parser = etree.XMLParser(no_network=True)
        _schemas[caminho] = etree.XMLSchema(etree.parse(str(caminho), parser))
    return _schemas[caminho]


def calcular_hash(raiz: "etree._Element") -> tuple[str, "etree._Element | None"]:
    """Devolve (hash calculado, elemento de hash do arquivo ou None)."""
    if raiz.tag == f"{{{NS_ANS}}}mensagemTISS":
        elemento_hash = raiz.find(f"{{{NS_ANS}}}epilogo/{{{NS_ANS}}}hash")
    else:
        elemento_hash = raiz.find(f"{{{NS_ANS}}}hash")

    partes: list[str] = []
    for elemento in raiz.iter():
        if not isinstance(elemento.tag, str):  # comentário ou instrução de processamento
            continue
        if elemento is elemento_hash:
            continue
        if any(ancestral.tag == f"{{{NS_DS}}}Signature" for ancestral in elemento.iterancestors()) \
                or elemento.tag == f"{{{NS_DS}}}Signature":
            continue
        if len([filho for filho in elemento if isinstance(filho.tag, str)]) == 0 and elemento.text:
            partes.append(elemento.text)
    conteudo = "".join(partes)
    try:
        dados = conteudo.encode("iso-8859-1")
    except UnicodeEncodeError as erro:
        raise ValueError(f"há caractere fora do ISO-8859-1 no conteúdo ({erro.object[erro.start:erro.end]!r})") from erro
    return hashlib.md5(dados).hexdigest(), elemento_hash


def validar(caminho: pathlib.Path, conferir_hash: bool, mostrar_hash: bool) -> bool:
    try:
        documento = etree.parse(str(caminho), _sem_rede())
    except (OSError, etree.XMLSyntaxError) as erro:
        print(f"✗ {caminho}: não é XML legível — {erro}")
        return False

    raiz = documento.getroot()
    if etree.QName(raiz).namespace != NS_ANS:
        print(f"✗ {caminho}: a raiz não está no namespace do Padrão TISS ({NS_ANS}).")
        return False

    padrao = raiz.find(f".//{{{NS_ANS}}}cabecalho/{{{NS_ANS}}}Padrao")
    schema_usado = SCHEMA_MENSAGEM if etree.QName(raiz).localname == "mensagemTISS" else SCHEMA_WEBSERVICE
    schema = _schema(schema_usado)
    valido = schema.validate(documento)
    if not valido:
        print(f"✗ {caminho}: inválido no schema {schema_usado.name}")
        for erro in schema.error_log:
            print(f"    linha {erro.line}: {erro.message}")
    if padrao is not None and padrao.text != VERSAO:
        print(f"  aviso: o cabeçalho declara a versão {padrao.text}, e os schemas desta pasta são da {VERSAO}.")

    hash_ok = True
    if conferir_hash or mostrar_hash:
        try:
            calculado, elemento_hash = calcular_hash(raiz)
        except ValueError as erro:
            print(f"✗ {caminho}: não foi possível calcular o hash — {erro}")
            return False
        if mostrar_hash:
            print(f"  hash calculado: {calculado}")
        if conferir_hash:
            informado = (elemento_hash.text or "").strip() if elemento_hash is not None else None
            if informado is None:
                print(f"✗ {caminho}: sem elemento de hash.")
                hash_ok = False
            elif informado.lower() != calculado:
                print(f"✗ {caminho}: hash não confere — no arquivo {informado}, calculado {calculado}.")
                hash_ok = False

    if valido and hash_ok:
        detalhe = "schema e hash" if conferir_hash else "schema"
        print(f"✓ {caminho}: válido ({detalhe}, {schema_usado.name}).")
    return valido and hash_ok


def main(argumentos: list[str]) -> int:
    conferir_hash = "--sem-hash" not in argumentos
    mostrar_hash = "--mostrar-hash" in argumentos
    arquivos = [a for a in argumentos if not a.startswith("--")]
    desconhecidas = [a for a in argumentos if a.startswith("--") and a not in ("--sem-hash", "--mostrar-hash")]
    if not arquivos or desconhecidas:
        print(__doc__.split("\n\n")[1], file=sys.stderr)
        return 2
    if not SCHEMA_MENSAGEM.exists() or not SCHEMA_WEBSERVICE.exists():
        print(f"Schemas não encontrados em {PASTA_XSD}.", file=sys.stderr)
        return 2
    resultados = [validar(pathlib.Path(a), conferir_hash, mostrar_hash) for a in arquivos]
    return 0 if all(resultados) else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
