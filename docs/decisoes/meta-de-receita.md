# Análise · meta de receita

Data: 15/11/2026 · Decisão do dono · Frente: análise (domínio, aplicação, persistência e tela)

Onde mora: `src/CDML.Dominio/Analise/MetaDeReceita.cs` (entidade, período e regra), `src/CDML.Aplicacao/Analise/`
(`ServicoDeMetas`, `CalculoDaMeta`, `RegraDoAvisoDeMeta`, `FatiasDaMeta`, `PermissoesDaAnalise`),
`src/CDML.Infraestrutura/Persistencia/Analise/MapeamentoDaAnalise.cs`, `src/CDML.Web/Telas/Analise/Indicadores.razor`,
`src/CDML.Web/Ligacoes/AnaliseSobreOMotor.cs` e `PainelSobreOMotor.cs`, prévia em `src/CDML.Web/Previa/MetasDaPrevia.cs`.

Testes: `tests/CDML.Testes/Analise/MetaDeReceitaTests.cs`, `tests/CDML.Testes/Analise/MetaDeReceitaNoBancoTests.cs`,
`tests/CDML.Testes/Telas/MetaNaTelaTests.cs`.

## O que foi decidido pelo dono

"Meta de receita: quem informa é a gerente, semanalmente ou mensalmente."

## As regras, como ficaram

1. **Semana é de segunda a domingo; mês, do dia 1 ao último.** Feriado não encurta a semana: só deixa de contar como
   dia útil. É a semana que o seletor "Semana" dos Indicadores também usa.
2. **Semanal e mensal podem existir juntas e são independentes.** Uma não é somada nem dividida para dar a outra: a
   gerente informa cada uma quando quer usá-la. Uma meta por tipo e período (índice único `Tipo + Inicio`).
3. **Só a gerência informa** (`Analise.DefinirMeta`, sem perfil de partida: o Gestor tem todas, e o gestor pode dar a
   outra pessoa). Quem vê os Indicadores com o financeiro vê a meta; a receita é do financeiro, então quem só vê o
   faturamento não vê o cartão nem a aba.
4. **Valor:** em reais, maior que zero, até duas casas, até R$ 99.999.999,99 (teto para o zero digitado a mais).
5. **Alterar não apaga.** Cada definição e cada alteração viram uma linha de histórico (de quanto, para quanto, por quê,
   quem, quando) e uma linha na trilha de auditoria, no mesmo salvamento da meta. **Alterar pede motivo**; o mesmo valor
   é recusado ("nada mudou").
6. **Período encerrado não muda.** A meta de uma semana ou mês que já terminou fica como estava.
7. **O sistema preenche o que sabe:** o formulário traz a meta atual; sem ela, a meta anterior do mesmo tipo, dita como
   sugestão ("Sugestão: a meta de outubro, R$ …"). Nunca um número inventado.
8. **Cálculo** (na aplicação, `CalculoDaMeta`):
   - realizado = o que entrou nas contas no período (o mesmo "Entrou" dos Indicadores: `ILeiturasDoPainel.SerieAsync`);
   - percentual = realizado ÷ meta, em % **inteiro arredondado para baixo** (100 % só quando chegou de fato; pode
     passar de 100);
   - falta = meta − realizado, nunca negativa;
   - dias úteis que faltam = do dia de hoje (contando hoje) ao fim do período, pelo `ICalendarioDeDiasUteis` da
     clínica; período futuro conta todos; encerrado, zero;
   - ritmo por dia útil = falta ÷ dias úteis, **arredondado para cima no centavo** (seguir o ritmo chega à meta).
     Sem dia útil ou com a meta alcançada, não há ritmo.
9. **Sem meta, nenhum percentual:** o cartão diz "Sem meta" e "para este mês · entrou R$ …".
10. **Aviso no Início** (fila "Precisa de você", o lugar que já existe para o que pede ação), só para quem pode definir:
    mês corrente sem meta mensal sempre avisa; semana corrente sem meta semanal só avisa se a clínica já usou meta
    semanal antes (quem trabalha só com a mensal não recebe um aviso por semana que não pediu). O botão "Definir meta"
    abre os Indicadores com o formulário já aberto.

## Opções da tela, nas quatro lentes

Onde mostrar a meta, com o seletor Mês · Trimestre · Ano que já existia:

| Lente | A. "Semana" no seletor; o cartão segue o período (escolhida) | B. Seletor próprio Semanal/Mensal no cartão | C. Quinto número na faixa |
|---|---|---|---|
| UX | Uma escolha só muda tudo junto; a semana passa a valer para glosa e prazo também | Duas escolhas na mesma tela, que podem divergir do período | Mais um número para ler; nada some |
| DX | `PeriodoDaAnalise.Semana` e `IntervaloDaAnalise` aprendem a semana; o resto é genérico | Estado a mais na tela, regra de qual meta mostrar duplicada | Componente da faixa só tem 2, 3 ou 4 colunas: pede CSS novo |
| CX | Fica como o protótipo aprovado: "Receita sobre a meta" no primeiro cartão | Diferente do protótipo | Diferente do protótipo |
| UI | Quatro números, como na v6; "Entrou" e a variação vão para o pop-out do cartão | Controle dentro de cartão de número: caixa dentro de caixa | Faixa apertada em 1024 px |

No trimestre e no ano não há meta de um período só: o primeiro cartão volta a ser "Entrou", e a aba mostra os meses
com a meta mensal de cada um.

## As quatro lentes

| Lente | |
|---|---|
| UX | A meta mora onde a pergunta "estamos no caminho?" já é feita (Indicadores), sem tela nova. Definir: cartão → "Definir meta", ou um clique a partir do aviso do Início. Modal com uma ação principal, rótulos, erro junto do campo, valor anterior preenchido. Duplo clique não grava duas metas (índice único). |
| DX | Uma regra, um lugar: período no domínio (`PeriodoDaMeta`), cálculo e aviso na aplicação, tela só desenha. A prévia usa a mesma regra (`MetaDeReceita`, `CalculoDaMeta`, `RegraDoAvisoDeMeta`). Migração: **duas tabelas novas** (`MetasDeReceita` e `AlteracoesDeMetaDeReceita`), geradas por quem integra. |
| CX | A gerente acompanha a receita contra o que combinou, com o ritmo diário necessário; cada mudança de meta tem nome e motivo. Nenhum serviço pago, nenhum dado sai da clínica, nenhum dado pessoal novo (só valores e o nome de quem informou, para a trilha). |
| UI | Esqueleto da v6: cartão de número com pop-out, aba com barras (`GraficoDeBarras`) e tabela com `Medidor`, modal de diálogo. Nenhum token novo, nenhuma cor nova. |

## O que não faz

- Formulário para semana ou mês futuros (o serviço aceita; a tela define o período de hoje).
- Meta por profissional, convênio, origem, trimestre ou ano.
- Meta derivada (semanal a partir da mensal ou o contrário).
- Notificação por e-mail: o aviso é a fila do Início.
