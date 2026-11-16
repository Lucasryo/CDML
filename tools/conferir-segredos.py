#!/usr/bin/env python3
"""Reprova o build se algum arquivo versionado tiver cara de segredo ou de infraestrutura real.

Procura: chave de API (Resend começa com "re_"), cadeia de conexão com senha, chave privada, IP
público. Valores de exemplo e de CI ficam numa lista explícita. Não substitui a revisão: pega o
erro comum, que é colar uma chave de verdade num arquivo de configuração.
"""
import pathlib, re, subprocess, sys

RAIZ = pathlib.Path(__file__).resolve().parent.parent
PADROES = [
    (re.compile(r"\bre_[A-Za-z0-9]{20,}\b"), "chave do Resend"),
    (re.compile(r"-----BEGIN (RSA |EC |OPENSSH )?PRIVATE KEY-----"), "chave privada"),
    (re.compile(r"Password=(?!cdml-ci\b|\.\.\.|<)[^;\"'\s]{4,}", re.I), "senha em cadeia de conexão"),
    # Cada parte do IP vai de 0 a 255: "191.516.471.898" (número de um desenho SVG) não é endereço.
    (re.compile(r"(?<![\d.])(?!10\.|127\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|0\.)((25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?![\d.]*\d)"), "endereço IP"),
]
IGNORAR = {"tools/conferir-segredos.py"}
EXTENSOES = {".cs", ".razor", ".json", ".yml", ".yaml", ".md", ".css", ".js", ".html", ".py", ".sh", ".service", ".example", ".props", ".csproj"}

arquivos = subprocess.run(["git", "ls-files"], cwd=RAIZ, capture_output=True, text=True, check=True).stdout.split()
achados = []
for nome in arquivos:
    if nome in IGNORAR or pathlib.Path(nome).suffix not in EXTENSOES:
        continue
    texto = (RAIZ / nome).read_text(encoding="utf-8", errors="ignore")
    for numero, linha in enumerate(texto.splitlines(), 1):
        for padrao, oque in PADROES:
            if padrao.search(linha) and "Version=" not in linha:
                achados.append(f"{nome}:{numero}: {oque}")
if achados:
    print("Possível segredo ou infraestrutura real no repositório:")
    print("\n".join(achados))
    sys.exit(1)
print("OK — nenhum segredo nem IP público nos arquivos versionados.")
