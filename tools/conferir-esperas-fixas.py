#!/usr/bin/env python3
"""Lição 2 do CI (Shared/CDML/LICOES-DO-CI.md, 27/11/2026): "espere o estado, nunca o tempo".

Uso:
  python3 tools/conferir-esperas-fixas.py               (roda no CI junto com os outros tools/conferir-*.py)
  python3 tools/conferir-esperas-fixas.py --atualizar   (regrava a base depois de TIRAR esperas; nunca para aceitar uma nova)

Reprova WaitForTimeoutAsync NOVO em tests/CDML.Robos: a espera fixa passa aqui e falha no CI, que é 2–3× mais lento. O robô
espera o estado (Expect(...) no elemento que prova que a tela assentou) ou usa um ajudante com nova tentativa.
- A exceção é escrita: o comentário "// espera-fixa-justificada: <por quê>" na mesma linha ou na linha de cima (ex.: medir o
  layout depois de uma animação de duração conhecida, sem estado para esperar).
- As esperas que já existiam em 27/11/2026 estão contadas por arquivo em tools/esperas-fixas.json: um arquivo pode ter até
  aquele número sem o comentário. A base só desce: tirou uma espera, rode com --atualizar para o número descer junto.
Sai com código 1 se achar espera nova sem justificativa.
"""
import json
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
ROBOS = RAIZ / "tests" / "CDML.Robos"
BASE = RAIZ / "tools" / "esperas-fixas.json"
ESPERA = re.compile(r"\bWaitForTimeoutAsync\s*\(")
JUSTIFICADA = "// espera-fixa-justificada"


def sem_justificativa(arquivo: Path) -> list[int]:
    """As linhas (1…) com WaitForTimeoutAsync sem o comentário na mesma linha ou na de cima."""
    linhas = arquivo.read_text(encoding="utf-8").splitlines()
    achadas = []
    for i, linha in enumerate(linhas):
        codigo = linha.split("//", 1)[0] if not linha.lstrip().startswith("///") else ""
        if not ESPERA.search(codigo):
            continue
        if JUSTIFICADA in linha or (i > 0 and JUSTIFICADA in linhas[i - 1]):
            continue
        achadas.append(i + 1)
    return achadas


def contar() -> dict[str, list[int]]:
    resultado = {}
    for arquivo in sorted(ROBOS.rglob("*.cs")):
        if any(p in ("bin", "obj") for p in arquivo.relative_to(ROBOS).parts):
            continue
        linhas = sem_justificativa(arquivo)
        if linhas:
            resultado[arquivo.relative_to(RAIZ).as_posix()] = linhas
    return resultado


def main() -> int:
    atual = contar()
    if "--atualizar" in sys.argv:
        antes = json.loads(BASE.read_text(encoding="utf-8")) if BASE.exists() else {}
        novo = {k: len(v) for k, v in atual.items()}
        subiu = {k: (antes.get(k, 0), n) for k, n in novo.items() if n > antes.get(k, 0)} if antes else {}
        if subiu:
            for k, (a, n) in subiu.items():
                print(f"{k}: {a} → {n}. A base só desce: justifique a espera nova ({JUSTIFICADA}: <por quê>) ou troque por Expect.")
            return 1
        BASE.write_text(json.dumps(novo, ensure_ascii=False, indent=2, sort_keys=True) + "\n", encoding="utf-8")
        print(f"Base regravada: {sum(novo.values())} esperas fixas antigas em {len(novo)} arquivos.")
        return 0

    base = json.loads(BASE.read_text(encoding="utf-8")) if BASE.exists() else {}
    erros, desceu = [], []
    for arquivo, linhas in atual.items():
        permitido = base.get(arquivo, 0)
        if len(linhas) > permitido:
            erros.append(f"{arquivo}: {len(linhas)} WaitForTimeoutAsync sem justificativa (a base permite {permitido}); "
                         f"linhas {', '.join(map(str, linhas))}")
    for arquivo, permitido in base.items():
        if len(atual.get(arquivo, [])) < permitido:
            desceu.append(f"{arquivo}: {permitido} → {len(atual.get(arquivo, []))}")

    if desceu:
        print("Menos esperas fixas que a base (bom): rode tools/conferir-esperas-fixas.py --atualizar para a base descer.")
        for d in desceu:
            print(f"  {d}")
    if erros:
        print("Espera fixa NOVA nos robôs (lição 2 do CI: espere o estado, nunca o tempo):")
        for e in erros:
            print(f"  {e}")
        print(f"Troque por Expect(...) no elemento que prova que a tela assentou, ou escreva por quê: {JUSTIFICADA}: <motivo>")
        return 1
    print(f"Esperas fixas: nenhuma nova ({sum(len(v) for v in atual.values())} antigas na base).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
