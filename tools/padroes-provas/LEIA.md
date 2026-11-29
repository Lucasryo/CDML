# Provas negativas do tools/conferir-padroes.py (lição 40)

Cada pasta planta UM erro de uma regra, numa árvore src/ de mentira; `python3 tools/conferir-padroes.py --provar` confere que o
script reprova com aquela regra e só com ela. A pasta `limpo` tem o jeito certo de cada regra (e as exceções com motivo) e não
pode reprovar: é a prova de que a regra não dá falso alarme. Regra nova no script = pasta nova aqui.
Nada aqui é compilado nem publicado (fica fora de src/).
