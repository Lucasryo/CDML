# Pop-out de ação

Pedido do dono (SKILLS-DO-CDML.md, item 2): a janela de ação sobre a tela escurecida, no estilo da referência dele, com os
tokens do CDML. É o padrão para todo ato curto que grava: receber, emitir, agendar, lançar.

## Anatomia

```
┌────────────────────────────────────────────────┐  .modal.modal--acao (560 px, raio 24, --sombra-flutua, véu)
│ [DP]  Receber · Davi Nogueira Paz        [ × ] │  Miniatura (48, raio 16, lagoa clara) · título · contexto · fechar de contorno
│       Exame com Dr. Caio · 18/11/2026          │
│                                                │
│  Valor              Desconto                   │  .acao-campos: duas colunas (o largo ocupa as duas)
│  [ R$ 120,00 ]      [ R$ 0,00 ]                │
│                                                │
│ ┌────────────────────────────────────────────┐ │  ResumoDaAcao + LinhaDoResumo: calculado ao vivo
│ │ Valor               [Fora da tabela] 150,00│ │  selo só onde há regra real
│ │ Total a receber                     150,00 │ │  a linha que decide: Forte
│ └────────────────────────────────────────────┘ │
│                         [Cancelar] [✓ Receber] │  rodapé sem fio: Cancelar (contorno) + UMA ação cheia em --cor-acao
└────────────────────────────────────────────────┘
```

## Como usar

```razor
<Flutuante Aberto="..." OnFechar="..." Id="receber" Tipo="modal modal--acao" Titulo="Receber · Paciente" Subtitulo="Consulta · hoje">
    <Miniatura>@TitulosDoPopout.Iniciais(paciente)</Miniatura>      @* ou <Icone Nome="arquivo" /> *@
    <ChildContent>
        <div class="acao-campos"> <CampoDinheiro ... data-foco /> <CampoDinheiro ... /> </div>
        <ResumoDaAcao>
            <LinhaDoResumo Rotulo="Valor" Selo="@(foraDaTabela ? "Fora da tabela" : null)">R$ 150,00</LinhaDoResumo>
            <LinhaDoResumo Rotulo="Total a receber" Forte="true">R$ 150,00</LinhaDoResumo>
        </ResumoDaAcao>
    </ChildContent>
    <Rodape>
        <Botao OnClick="...">Cancelar</Botao>
        <Botao Tipo="principal" Icone="check" OnClick="...">Receber R$ 150,00</Botao>
    </Rodape>
</Flutuante>
```

## Regras

- **Não soma passo.** O pop-out abre do gesto que já existia: "Receber" na linha do paciente; o chip do tipo de documento.
  Receber continua em 3 passos (abrir, forma, receber); Emitir documento continua em 4 (paciente, tipo, campo, emitir).
- **Uma ação cheia,** em `--cor-acao`, com o texto real do ato ("Receber R$ 150,00", "Emitir atestado"). Nunca preto, nunca
  marinho. O ícone entra só onde ajuda a ler (check no receber, arquivo no emitir).
- **Miniatura só com dado:** as iniciais do paciente ou o ícone do tipo de documento. Nada de enfeite.
- **O resumo diz a verdade:** os mesmos números do comprovante e da tela de trás (total, desconto, troco, falta no dividir;
  quantos medicamentos, quantos dias, CID sim ou não). Selo de "fora da meta" só onde há regra: valor fora da tabela, o
  dividir que não fecha. No documento, nenhum selo de meta.
- **Teclado:** o foco entra no primeiro campo (ou no `data-foco`), nunca no X; o Tab fica preso dentro da janela
  (`cdml.abrirFlutuante`); Esc fecha e devolve o foco a quem abriu.
- **Três estados:** carregando (esqueleto), falha (FalhaAoCarregar com "Tentar de novo") e vazio/impedido (Aviso), dentro
  da mesma janela, com o rodapé reduzido a "Fechar".
- **Ação sem volta não fica aqui:** cancelar documento, estornar e excluir seguem na confirmação (`modal--dialogo`).
- **Movimento:** o mesmo do modal (O8, 320 ms entrando, 160 ms saindo); a zero com "reduzir movimento".

## Onde está provado

- Recepção › Recepção do dia › Receber (`Telas/Recepcao/ReceberNoBalcao.razor`).
- Consultório › Documentos: receita, atestado e pedido de exame (`Telas/Consultorio/Documentos/EmissaoDeDocumentos.razor`).
  Laudo, encaminhamento, termo e controle especial continuam no lugar (têm o formulário próprio de `DocumentosDoAtendimento`).

## O detalhe grande (telas-grandes.md, 19/11)

O mesmo pop-out, em `modal--acao modal--detalhe` (960 px), é o detalhe de toda lista: `TabelaExtrato DetalheGrande="true"`
com `MiniaturaDoDetalhe`, `ApoioDoDetalhe`, `Detalhe` (o miolo em `.detalhe-grande__colunas`) e `RodapeDoDetalhe`. Ver
[`docs/decisoes/telas-grandes.md`](../decisoes/telas-grandes.md).

## O fluxo guiado (26/11)

Tarefa de vários passos (Agendar, Chegada, Pacote, Primeira configuração) usa o mesmo pop-out com "Passo N de M", a barra
ou a lista dos passos, o resumo ao vivo e o fim com a próxima ação e Desfazer: [`fluxo-guiado.md`](fluxo-guiado.md).
