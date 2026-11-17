#!/usr/bin/env python3
"""O código de 6 números do aplicativo autenticador da gestora FICTÍCIA de uma prévia (para entrar à mão no navegador).

Uso: python3 tools/codigo-do-aplicativo.py TestResults/previa/<porta>/chave.txt
A chave nasce no banco descartável da prévia (tools/previa.sh); nunca é de uma pessoa de verdade.
"""
import base64, hashlib, hmac, struct, sys, time

chave = open(sys.argv[1]).read().strip().replace(" ", "").upper()
h = hmac.new(base64.b32decode(chave + "=" * (-len(chave) % 8)), struct.pack(">Q", int(time.time()) // 30), hashlib.sha1).digest()
o = h[-1] & 15
print("%06d" % ((struct.unpack(">I", h[o:o + 4])[0] & 0x7FFFFFFF) % 1000000))
