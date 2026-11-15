# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

Quem decide os conflitos de design é o **dono do projeto**, que aprova pelo celular; a cliente (a dona da
clínica) aprova as entregas que ele leva a ela. Quem usa o sistema:

- **Financeiro e faturamento** — duas pessoas que passam o dia com números: dar baixa em recebimento,
  pagar contas, conciliar extrato, fechar caixa, cobrar particular, acompanhar convênio. Muitas ações
  repetidas por dia; a vista não pode cansar.
- **Gestora** — a nova dona da clínica (acabou de comprá-la): configura convênios, regras, acessos e
  repasses; acompanha painel, previsão, inadimplência e fechamento do mês.

## Product Purpose

CDML: sistema web de financeiro e faturamento do **Centro Médico Lagomar** (convênios e particular). A
etapa 1 (financeiro: contas a receber e a pagar, caixa, conciliação, previsão, fechamento, régua de
cobrança) já está na `main`; depois vêm faturamento de guias, recepção, gerência e consultório. Sucesso é a
clínica saber quanto tem, quanto vai entrar e quem deve, sem planilha, com o recebimento de convênio
conciliado e as glosas recorridas.

## Positioning

Feito para a operação real de uma clínica que acabou de trocar de dona e fatura em planilha: o que é de
uma clínica (convênios, regras, preços, repasses, dados) é configuração, não código. A tela diz a verdade
("na fila" não é "enviado", "só em arquivo" não é "ligado") e lançamento financeiro não se apaga — estorna
com motivo.

## Operating Context

- Navegador, de 1024 px de largura para cima; o dono revisa pelo celular.
- Hospedado em VPS (produção e reserva), PostgreSQL, segundo fator obrigatório para todos.
- Extrato bancário entra por arquivo (OFX ou planilha); e-mail pelo Resend ainda não contratado.

## Capabilities and Constraints

- **Stack de telas:** Blazor no servidor (`src/CDML.Web`), HTML/CSS em Razor com componentes próprios
  (`Design/`). Regra de negócio fica na camada de aplicação, com teste; a tela só traduz.
- **Movimento:** protótipos em React + TypeScript + Motion; no sistema real, uma camada TypeScript com a
  mesma biblioteca, chamada pelo Blazor (sem reescrever telas em React).
- **Regra de 8** em UI e em UX: espaço 4·8·16·24·32·40·48·64; controle 24/32/40/48; raio 4/8/16/24/pílula;
  tipografia 12·14·16·20·24·32·40/48; movimento 120·160·200·320 ms e 800 ms para dado entrando, uma vez.
  Número solto no CSS é defeito (`tools/conferir-grade.py`).
- Tudo em português do Brasil; dinheiro e data em pt-BR fixo, horas em America/Sao_Paulo.
- Só dados fictícios em código, protótipo e captura.

## Brand Commitments

- Marca: **Centro Médico Lagomar**, logo provisório recriado da foto da fachada (`wwwroot/marca`), no **marinho
  Lagomar `#162D4A`** (claro no tema escuro). O arquivo original da cliente substitui o provisório.
- **PROIBIDO: azul-marinho** (e toda a família: navy, azul-petróleo escuro, azul quase preto) em qualquer
  lugar — menu, fundo, botão, gráfico, texto. Decisão do dono (13/11/2026): "o pior de todos é o azul-marinho".
- **Única exceção: a cor do logo.** O marinho do logo (`#162D4A`, `--cor-marca`) é o único azul-marinho permitido no
  projeto, e só no próprio logo. Decisão do dono (15/11/2026).
- Também proibidas as **cores genéricas de IA**: azul-padrão de template, gradiente roxo-azul, índigo/violeta de
  SaaS genérico, neon. O dono quer **branco, clean, com cores vivas e próprias** (hex escolhidos, não os de
  biblioteca), casando com o design system atual.
- **Design system oficial: v6** (13/11/2026), em `docs/decisoes/design-system-v6.md` e
  `docs/design-system/briefing-v6.html`: tela branca com fio fino, azul-lagoa como única cor de ação, Plus Jakarta
  Sans nos títulos e números, menu em trilho de módulos, lista com detalhe (sem quadro de colunas) e pop-outs.
  Referências do dono: **Salte, Dinzo, Visor Finance e AbacatePay**. Pouco texto: não pode parecer formulário.
- **Padrão de animação: Trilha viva** (`docs/design-system/animacao/trilha-viva.md`), escolhido pelo dono:
  etapas ligadas por uma linha que se desenha, check com mola, selo de situação vivo, subetapas que se
  abrem no lugar, "Precisa de você" quando é a vez da pessoa.
- O dono reprovou: design **genérico**, cara de template e **sinais de IA** (molduras coloridas, ícone
  decorativo, pastilha de ícone colorida em todo indicador, cartões aninhados, numeração, texto de efeito,
  dados redondos, gradiente roxo-azul, neon, vidro em tudo, animação em laço). Também não quer vídeo como
  entrega de proposta.
- Ele quer: moderno, inovador, minimalista, cor que dá "pop" com função, movimento profissional.
- Voz: direta e honesta, nas palavras da clínica; falha nunca aparece como sucesso; ausência de dado nunca
  aparece como zero.

## Evidence on Hand

- Telas reais com dados fictícios: `Shared/CDML/capturas-etapa1/` (fora do repositório).
- Decisões e contexto: `docs/contexto-da-cliente.md`, `docs/decisoes/`, `CLAUDE.md`.
- Não há métricas de uso, depoimentos nem preços — não inventar.

## Product Principles

- Uma porta por pergunta; uma ação principal por tela; três estados (carregando, vazio, falha).
- O sistema preenche o que sabe; a pessoa digita só a exceção.
- O que pede ação vira aviso, com a porta para resolver.
- Operação com dinheiro grava inteira ou não grava; duplo clique não lança duas vezes.
- Movimento só com função; ação repetida até 160 ms; tudo a zero com "reduzir movimento".

## Accessibility & Inclusion

- Contraste AA nos temas claro e escuro; foco visível; ordem de Tab na ordem de leitura.
- Números tabulares, alinhados à direita em tabela; nada de cor de fundo em tabela.
- `prefers-reduced-motion` respeitado em todo movimento.
