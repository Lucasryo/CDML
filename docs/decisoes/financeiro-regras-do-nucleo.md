# Financeiro · regras do núcleo que tinham mais de um caminho

Data: 12/11/2026 · Frente: motor financeiro · Código: `src/CDML.Dominio/Financeiro`, `src/CDML.Aplicacao/Financeiro/Servicos`
Testes: `tests/CDML.Testes/Financeiro/Dominio` (sem banco) e `tests/CDML.Testes/Financeiro/Banco` (PostgreSQL real).

Cada seção traz as opções nas quatro lentes e a escolhida (✅). A regra de arredondamento está em
[`financeiro-arredondamento.md`](financeiro-arredondamento.md) e o desenho de camadas em
[`financeiro-camadas-e-acesso-a-dados.md`](financeiro-camadas-e-acesso-a-dados.md).

## 1. Situação da parcela: calculada, com o "quanto já foi baixado" guardado junto

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| Somar os movimentos a cada leitura | Listas mais lentas com milhares de títulos | Uma fonte só, mas toda consulta faz subconsulta | — | — |
| **Parcela guarda `ValorBaixado`, atualizado no mesmo salvamento do movimento; situação sempre calculada** ✅ | Lista rápida; situação nunca "esquece" de mudar | `Parcela.CalcularSituacao` é a única regra; `xmin` impede dois pagamentos simultâneos de passarem do saldo | Mesmo rigor: o movimento é a prova, a parcela é o resumo | — |
| Situação gravada como campo | Rápido | Fica velha (vencida não vira vencida sozinha) | Risco de tela mentir | — |

Rótulos (a tela não inventa): a receber "Em aberto / Vence hoje / Vencido / Recebido em parte /
Recebido / Cancelado"; a pagar "Vencida / Paga em parte / Paga / Cancelada", mais "Aguardando
aprovação" e "Recusada pelo gestor".

## 2. Estorno e mês fechado

- Estorno é **outro movimento**, inverso, com `EstornoDeId`, motivo, quem e quando. O original
  ganha `EstornadoPorId` e nunca some. Não se estorna estorno nem movimento conciliado (desfaz a
  conciliação antes). Transferência estorna as duas pernas.
- O guardião do mês (`GuardiaoDoPeriodo`) confere: data do movimento (baixa, estorno, tarifa,
  transferência, diferença de caixa) e **competência** do título (lançar, alterar, cancelar). O
  estorno de um pagamento de outubro entra **com a data de hoje** (mês aberto), apontando o original.
- Fechar: só mês que já terminou; impede se há caixa aberto desde o mês; avisa (sem impedir)
  linhas do extrato sem par e contas em aberto. Reabrir: permissão separada, motivo obrigatório; o
  registro antigo fica, e fechar de novo cria outro.

| Opção para corrigir o passado | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Ajuste no mês aberto apontando o original** ✅ | Um caminho: "estornar" sempre funciona hoje | Uma checagem, num lugar | O mês entregue ao contador não muda | Histórico mostra o par |
| Editar o lançamento do mês fechado | Rápido | Exceção em todo lugar | O contador recebe números diferentes depois | — |

## 3. Alçada: aprovação por parcela, conferida na hora de pagar

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Parcela a pagar acima do limite espera o gestor; conferido no pagamento** ✅ | Igual ao mockup do celular ("Parcela 4 de 12 · Aprovar"); quem paga vê a frase do limite | `Parcela.Aprovacao(natureza, limite)`; o limite é configuração | Mudar o limite vale na hora, sem reprocessar | Selo "Aguardando aprovação" |
| Aprovar o título inteiro no lançamento | Um clique para 12 parcelas | Mais simples | Aprova pagamentos que ainda nem chegaram | — |
| Criar "pedido de pagamento" separado | Uma tela a mais | Entidade nova | — | — |

O gestor (permissão `Financeiro.Aprovar`) que registra o pagamento aprova ao pagar; fica na trilha.
Recusa exige motivo e bloqueia até nova aprovação.

## 4. Caixa por operador: uma conta de caixa por gaveta, uma sessão aberta por vez

- Cada gaveta é uma `ContaFinanceira` do tipo caixa físico. Índice único garante uma sessão aberta
  por gaveta; o serviço garante uma sessão aberta por pessoa.
- Esperado = saldo da conta (saldo inicial + movimentos). Diferença na abertura ou no fechamento
  exige justificativa e vira movimento "Diferença de caixa" (categoria de papel `DiferencaDeCaixa`):
  o saldo do sistema passa a bater com o contado e a diferença aparece no resultado.
- Lançamento em espécie só com o caixa da própria pessoa aberto e com a data de hoje.
- Sangria e suprimento são transferências (o dinheiro muda de lugar, não é receita nem despesa).

| Opção | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **Conta por gaveta + sessão** ✅ | Cada pessoa responde pela sua gaveta | Saldo é o de sempre: soma de movimentos | Quebra de caixa tem dono e motivo | — |
| Uma conta "caixa" dividida por sessões | Gaveta compartilhada | Saldo por sessão vira cálculo especial | Quem respondeu pela falta? | — |

## 5. Recorrência: chave única por competência; alteração vale daqui para a frente

- Cada competência gerada tem a chave `recorrencia:{id}:{aaaa-mm}`, única no banco: rodar a geração
  duas vezes (ou ao mesmo tempo) não duplica. Gera até hoje + horizonte (padrão 3 meses).
- Alterar pede "a partir de" (mês atual ou futuro). Títulos gerados dessa competência em diante e
  **ainda sem pagamento** passam a ter o novo valor, dia e categoria; pagos e anteriores ficam.
- Encerrar cancela (com motivo "Recorrência encerrada") os títulos futuros sem pagamento.
- Competência em mês fechado não é gerada.
- Previsão de caixa projeta as competências ainda não geradas, sem gravar nada.

## 6. Previsão de caixa conservadora

| Opção para o atrasado | 🧑‍💻 UX | 🛠️ DX | 🤝 CX | 🎨 UI |
|---|---|---|---|---|
| **A pagar vencido entra hoje; a receber vencido fica de fora e aparece à parte** ✅ | A dona vê um número em que pode confiar e, ao lado, quanto está atrasado | Uma regra, um teste | Evita decidir gasto contando com dinheiro que talvez não venha | Dois números, rótulos claros |
| Tudo vencido entra hoje | Saldo otimista | — | Risco real numa clínica que nunca cobrou o atrasado | — |

## 7. Conciliação

- O extrato é guardado como veio: o arquivo original no armazenamento e cada linha como registro,
  com chave de duplicidade única por conta (identificador do banco, ou impressão de data + valor +
  descrição + documento com a ordem da repetição no arquivo).
- Regra combinada com as integrações (b6b14d7): o sinal do valor manda (positivo entra, negativo
  sai); com identificador do banco, a chave é (conta, identificador), e FITID repetido chega como
  `X`, `X#2`… e são linhas distintas; sem identificador, a chave é a impressão de (data, valor,
  descrição normalizada, documento) mais a **ordem entre as linhas iguais do mesmo dia**. Contar a
  ordem só entre as iguais (e não entre todas as do dia) mantém a chave estável quando um arquivo
  começa ou termina no meio do dia. A conta financeira é sempre escolhida antes (é parâmetro da
  importação), também para extrato de cartão que chega sem banco/agência/conta. Teste: reimportar e
  período sobreposto não duplicam nenhuma linha.
- Sugestão de par: **mesmo valor ao centavo**, data dentro da folga configurada (padrão 3 dias),
  nome parecido desempata; cada lançamento é sugerido a uma linha só (maior pontuação primeiro).
  "Confirmar as sugeridas" só confirma as fortes (≥ 70 pontos e sem concorrente).
- Par manual aceita vários lançamentos (as vendas do cartão) se a soma bater com a linha.
- Regras aprendidas: ao "lançar a partir da linha", o texto da linha sem números vira padrão da
  conta e do sentido; linha parecida recebe a categoria e a contraparte como **sugestão** (nunca
  lança sozinha).
- Diferença a explicar = saldo do banco no fim do extrato − saldo do sistema na mesma data; a tela
  mostra os lançamentos "só no sistema" que a explicam.

## 8. Leitura de boleto

Fator de vencimento: o mesmo número vale para datas de ciclos diferentes (o fator recomeçou em
1000 em 22/02/2025). Escolhe-se **a data mais próxima de hoje**. Conta de consumo (48 dígitos) não
traz vencimento padronizado: o leitor devolve vencimento vazio e a frase "confira a data no
documento", em vez de adivinhar.

## 9. Recibo

Número sequencial único (o maior + 1, com nova tentativa se dois saírem no mesmo instante). O mesmo
recebimento devolve sempre o mesmo recibo. Estornado o recebimento, o recibo continua existindo e
aparece "sem efeito". Se ainda há saldo e a chave PIX está configurada, o recibo traz o PIX copia e
cola do saldo, com identificador de 25 caracteres que aparece no extrato.

## O que fica para depois (registrado, não feito)

- Busca sem acento ("jose" achar "José"): depende da extensão `unaccent` do PostgreSQL; hoje a busca
  ignora maiúscula/minúscula, mas não o acento.
- Conciliação de cartão (adquirente) e do demonstrativo do convênio: o desenho de linhas guardadas
  serve para as duas; não implementadas nesta etapa.
- Geração automática das recorrências em segundo plano: o caso de uso existe
  (`GerarPendentesAsync`); falta quem integra agendar a chamada com um usuário de sistema que tenha
  `Financeiro.Lancar`.
