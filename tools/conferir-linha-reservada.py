#!/usr/bin/env python3
"""Lição 65 do CI (docs/qualidade/licoes-do-ci.md, v112): robôs que dividem a prévia e dependem da hora.

Uso:
  python3 tools/conferir-linha-reservada.py   (roda no CI junto com os outros tools/conferir-*.py)

Reprova, em tests/CDML.Robos/Roteiro, a escolha de uma linha da Recepção do dia pela POSIÇÃO (.First ou .Last sobre a linha
que tem um botão `data-acao-rapida`: Chegou, Faltou, Receber…, ou a linha pela situação, `tr[data-situacao=…]`), em qualquer
ponto do comando (.First; .First.Locator(…), .Last, .Nth(n)), sem dizer de quem é a linha. A ordem dessas linhas muda com a
hora do job, e a prévia é uma só: o robô pega o paciente de outro robô (v111: seis rodadas de CI).
O comando que escolhe a linha precisa de UMA destas duas coisas:
- `Reservados.` no mesmo comando: o paciente reservado do robô (`Reservados.LinhaQuePassouDoHorarioAsync`) ou, em quem só
  procura "o primeiro que serve", os reservados fora da escolha (`HasNotText = Reservados.Marca`);
- o comentário "// linha-pelo-nome: <de quem é>" na mesma linha ou na de cima, quando o filtro já traz o nome de um paciente
  da semente que nenhum outro robô grava.
Sai com código 1 se achar escolha pela posição sem uma das duas.
"""
import re
import sys
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
ROTEIRO = RAIZ / "tests" / "CDML.Robos" / "Roteiro"
LINHA = re.compile(r"data-linha|tbody tr|tr\[data-situacao")
ACAO = re.compile(r"data-acao-rapida|data-situacao")
# v113: a posição em qualquer lugar do comando (.First; .First.Locator(...) .First.ClickAsync() .Last) .Nth(0)), não só no fim.
# O (?!\s*\() deixa de fora o .First(...) e o .Last(...) do LINQ.
POSICAO = re.compile(r"\.(First|Last)\b(?!\s*\()|\.Nth\(")
PELO_NOME = "// linha-pelo-nome"


def achados(arquivo: Path) -> list[int]:
    """As linhas (1…) onde começa um comando que escolhe pela posição uma linha da Recepção do dia sem dono."""
    linhas = arquivo.read_text(encoding="utf-8").splitlines()
    ruins, i = [], 0
    while i < len(linhas):
        inicio, comando = i, linhas[i]
        while ";" not in linhas[i] and i + 1 < len(linhas) and i - inicio < 6:
            i += 1
            comando += "\n" + linhas[i]
        i += 1
        if not (LINHA.search(comando) and ACAO.search(comando) and POSICAO.search(comando)):
            continue
        acima = linhas[inicio - 1] if inicio > 0 else ""
        if "Reservados." in comando or PELO_NOME in comando or PELO_NOME in acima:
            continue
        ruins.append(inicio + 1)
    return ruins


def main() -> int:
    falhas = [(a, n) for a in sorted(ROTEIRO.glob("*.cs")) for n in achados(a)]
    for arquivo, n in falhas:
        print(f"{arquivo.relative_to(RAIZ)}:{n}: linha da Recepção do dia escolhida por .First/.Last sem dono: use o paciente "
              f"reservado (Reservados.LinhaQuePassouDoHorarioAsync), tire os reservados da escolha (HasNotText = Reservados.Marca) "
              f"ou diga de quem é com \"{PELO_NOME}: ...\" (lição 65).")
    if falhas:
        return 1
    print("conferir-linha-reservada: nenhuma linha da Recepção do dia escolhida pela posição sem dono.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
