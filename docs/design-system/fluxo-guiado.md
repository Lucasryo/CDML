# Fluxo guiado

O caminho principal de uma tarefa de vários passos (catálogo de fluxos aprovado pelo dono em 26/11/2026, em ondas;
`Shared/CDML/fluxos/catalogo-de-fluxos-proposta.pdf`). É um pop-out grande de ação (`modal modal--acao modal--detalhe`,
[`popout-de-acao.md`](popout-de-acao.md)) com passos. A tela decide e o componente só desenha. Nenhuma função antiga sai: o
fluxo é a porta da frente, e as telas de antes continuam abrindo.

Código: `src/CDML.Web/Design/FluxoGuiado.razor`, as peças `SugestaoDoFluxo`, `PilulasDoFluxo`, `ConferidosDoFluxo` e os
tipos em `PassoDoFluxo.cs`. Estilo: `componentes.css` (`.fluxo*`). Testes: `tests/CDML.Testes/Telas/FluxoGuiadoTests.cs`.

## Anatomia

| Parte | O que é | Parâmetro |
|---|---|---|
| Cabeçalho | Miniatura com dado (iniciais, "7/9"), título, "**Passo N de M** · contexto" (anunciado ao trocar) | `Miniatura`, `Titulo`, `Passo`, `Contexto` |
| Progresso | Barra na largura toda (`Passos Largo`), com o passo de agora aceso; ou a **lista dos passos** à esquerda | `Total` ou `Passos` |
| Miolo | O que se faz no passo: sugestão, pílulas, campos | `ChildContent` |
| Lado | O **resumo ao vivo** (`ResumoDaAcao`) e o que o sistema conferiu (`ConferidosDoFluxo`) | `Lado` |
| Pé | Quem lança ou o que vem depois, Voltar, Pular, a **ação do passo** (a única cheia) | `Rodape`, `OnVoltar`, `OnPular`, `RotuloPrincipal`, `OnPrincipal` |
| Fim | A barra cheia; o miolo com o que foi feito; Fechar e a **próxima ação**; Desfazer no prazo | `Concluido`, `OnDesfazer`, `RotuloDesfazer` |

- **Voltar** só a partir do passo 2. **Pular** só existe quando a tela passa `OnPular`, e só adia: o passo continua faltando
  e a lista mostra "pulado, ainda falta" (riscado). Depois de concluído não há Voltar: o que se desfaz é pelo **Desfazer**,
  que a tela tira quando passa o prazo escrito no rótulo ("Desfazer a chegada (até 5 min)").
- A ação desligada diz por quê, à vista (`MotivoDesabilitado` → o motivo do `Botao`).
- Com `OnIrPara`, os passos da lista viram botões que abrem aquele passo. O passo de agora nunca é botão.
- Esc, véu e X fecham (`OnFechar`). Fechar no meio não grava o que o passo ainda não gravou.

## As peças do miolo

- **`SugestaoDoFluxo`**: o sistema propõe o que já sabe ("Próximo horário livre … amanhã, 27/11, 08:20", "é a 3ª sessão no
  mês"), e a pessoa usa com um clique. A sugestão só aparece com dado de verdade, nunca com um palpite. O fundo é lagoa suave,
  e o botão é cheio, como no desenho aprovado. Use `TipoDaAcao="secundario"` quando a ação do passo já é a cheia da vista
  (no fim, "Vender pacote" ao lado de "Próximo paciente").
- **`PilulasDoFluxo`**: recentes e escolhas curtas à vista (o dia, o horário, os profissionais mais marcados). A escolhida
  leva o visto e `aria-pressed`, porque o estado nunca fica só na cor. `SoAplica` serve aos atalhos que só preenchem.
  `Pequenas` serve ao apoio em linha. `Selos` põe o aviso numa pílula, pelo valor ("feriado"). `SoLeitura` só mostra (as datas sugeridas): sem botão, porque pílula que é botão faz algo. No celular, toda pílula tem 48.
- **`ConferidosDoFluxo`**: a validação na hora ("CPF confere", "Sem outro cadastro com esse nome e nascimento") e, no fim, a
  lista do que foi feito ("R$ 280,00 recebido · PIX"). Cada linha leva o visto ou o alerta, mais o texto para o leitor de
  tela, e a lista usa `aria-live`. Item com `Ok: false` diz o que fazer.

## Celular (até 767)

O pop-out ocupa a tela, com o pé preso embaixo (`celular.css`). As colunas viram uma, e o lado desce para baixo do miolo. A
lista dos passos vira uma fila de marcas que rola de lado, e só o passo de agora mostra o nome. A frase do pé fica numa linha
própria. Com 5 ou mais peças no pé, o "Mais ações" do sistema recolhe as secundárias. As ações do "Mais" da linha
(`MenuDaLinha`) entram soltas nessa mesma lista: um nível só, sem "Mais" dentro de "Mais ações" (v115).

## Quatro lentes

- **UX:** um caminho, passo a passo, com o que o sistema sabe já preenchido, o resumo sempre à vista e a próxima ação no fim.
  Conta-se o passo, não a tela.
- **DX:** um componente para todos os fluxos (Agendar, Chegada, Pacote, Configuração). A regra fica no serviço, o desenho
  aqui, e o teste em `FluxoGuiadoTests`.
- **CX:** menos treino. O fluxo novo não tira nenhuma porta de quem já usava as telas.
- **UI:** só tokens, uma ação cheia por vista e nenhum cartão dentro de cartão. O passo de agora fica marcado por fundo, nunca
  por faixa lateral.

## Os fluxos da onda 1

| Fluxo | Começa em | Passos | Fim | Testes · robô |
|---|---|---|---|---|
| Termine a configuração | Cartão do Início (`TermineAConfiguracao`) e anel no pé do trilho (`AnelDaConfiguracao`) | O próximo passo do roteiro (`PassosDaPrimeiraConfiguracao.ProximoDoGuia`); Próximo abre a tela do passo; Pular só adia | Some quando a clínica está pronta | `TermineAConfiguracaoTests` · `FluxosDaOnda1Tests` |
| Chegada + receber + recibo | "Chegou" da linha na Recepção do dia | 1 conferir os dados (a mesma conferência do detalhe) → 2 receber (só o particular a receber; o recebimento embutido do balcão) → pronto | O que foi feito, "Imprimir o recibo", o próximo a chegar, "Próximo paciente" | `FluxoDaChegadaTests` · `FluxosDaOnda1Tests` |
| Novo documento (Documentos profissionais, 26/11/2026) | "Novo documento" em Documentos, na ficha do paciente e no atendimento; "Emitir outro" na folha; "Duplicar" na central | 1 paciente (a ficha conferida, o que falta) → 2 tipo e modelo → 3 texto (campos da ficha para inserir, ditado) → 4 quem assina (só quem emite em nome) → 5 prévia (a folha A4 da impressão, "Página inteira" e "Tamanho real") | "Emitir e imprimir": a folha abre com a impressão aberta (`?imprimir=1`) e "Emitir outro para o mesmo paciente" | `DocumentosDoConsultorioTelaTests` · `DocumentoSemAtendimentoTests` |

- Clicar na linha continua abrindo o detalhe do paciente com tudo (chamar, iniciar, declaração, remarcar, cancelar). O fluxo
  é a porta da frente, e nenhuma função saiu.
- "Desfazer a chegada (até 5 min)": a regra é do motor (`Agendamento.DesfazerChegada`: com horário, sem chamada, no prazo). O recebimento não volta junto; o aviso diz "para devolver, Estornar no Caixa".
- Quem não paga na chegada (convênio, pacote, sem preço para a recepção) faz 2 passos: conferir → pronto.

### A folha ao vivo (Novo documento)

O lado do fluxo é a **mesma** folha da impressão (`FolhaDoDocumento`), reduzida: `[data-folha-viva]` recebe a escala pela largura
da coluna (`cdml.js`) e diz quantas páginas dá (`[data-folha-paginas]`). Com `data-folha-zoom="pagina"`, a página inteira cabe na
altura; com `"real"`, tamanho de verdade. O dado que falta na ficha sai escrito no lugar ("falta CPF na ficha",
`[data-campo-faltando]`), em atenção na tela e como texto comum no papel. A prévia não mostra nada que a folha emitida não traga.
