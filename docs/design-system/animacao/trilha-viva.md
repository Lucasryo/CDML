# Padrão de animação: Trilha viva

**Padrão oficial de animação do CDML**, definido pelo dono em 13/11/2026 a partir de uma referência pública
("Agent Trail", Flo Hoeller, x.com/flohoeller/status/2120905618168983565). É a régua de qualidade do
movimento no sistema: toda animação nova se mede por ela. A referência (vídeo e folha de quadros) fica fora
do repositório, em `Shared/CDML/design/referencias/animacao/`, porque é material de terceiro.

## O que é

Uma lista vertical de etapas de um processo, ligada por uma **linha que se desenha** até onde o processo está.
Cada etapa mostra o próprio estado, e quem olha sabe em um segundo: o que já foi, o que está acontecendo
agora, o que falta e o que **precisa da pessoa**.

## As peças e o movimento de cada uma

| Peça | Estado | Movimento |
|---|---|---|
| **Linha de progresso** | trecho concluído | cor de ação; cresce de cima para baixo até a etapa atual (desenho do traço, 320 ms, saída suave) |
| | trecho pendente | cinza fino, parado |
| **Marcador da etapa** | concluída | círculo cheio com check; ao concluir, o check entra com escala de 0,6 a 1 em mola curta (160 ms) |
| | atual | arco girando enquanto o processo de fato roda (única exceção à regra "nada em laço": ela mostra trabalho real em andamento e para quando ele para) |
| | pendente | círculo vazio, cinza |
| | espera a pessoa | círculo tracejado em cor de atenção |
| **Selo de situação** | atual | troca de texto ("Lendo", "Conferindo", "Enviando") com fade cruzado de 120 ms; a largura acompanha em 160 ms |
| **Tempo** | atual | número tabular atualizando no lugar, sem pular a linha |
| **Subetapas** | dentro da etapa atual | entram uma a uma, numa ramificação da linha (altura e opacidade, 200 ms, intervalo de 40 ms entre elas); cada uma com o detalhe à direita (arquivo, contagem, valor) |
| | concluída | recolhem quando a etapa termina (200 ms); um clique na etapa reabre (seta gira 90°, 160 ms) |
| **Linha da etapa** | ao passar o mouse | fundo de destaque suave (120 ms) e a seta aparece |
| **Ação da pessoa** | última etapa | selo "Aprovação" vira botão "Precisa de você" com menu, quando chega a vez dela |
| **Contador do cabeçalho** | "2/5" → "3/5" | o número troca com deslize vertical curto (160 ms) |

Temas claro e escuro com a mesma estrutura. Com `prefers-reduced-motion`, tudo aparece no estado final, sem
desenho, sem mola e sem giro (o arco vira um ponto cheio).

## Onde usar no CDML

O padrão serve a todo processo com etapas, em que a pessoa precisa saber onde está e o que é com ela:

- **Conciliação do extrato:** importar → ler as linhas → sugerir pares → confirmar → explicar a diferença.
- **Fechamento do mês:** caixas fechados → extrato conciliado → pendências → pacote do contador → mês travado.
- **Régua de cobrança, por devedor:** cada etapa (−3, 0, +5…) como item da trilha; "Precisa de você" na
  tarefa de WhatsApp.
- **Envio de guias e lotes ao convênio** (etapa 2): montar → validar → enviar → protocolo → retorno → glosa.
- **Primeira configuração da clínica:** dados da clínica → contas → convênios → acessos → régua.
- **Recebimento e pagamento com etapas** (aprovação por alçada, por exemplo).

Não usar para enfeitar o que não é processo: uma tela estática não vira trilha.

## Regras que não mudam

- Tempos da regra de 8: 120 · 160 · 200 · 320 ms; nada além disso na interface.
- A trilha diz a verdade: "Enviando" só enquanto envia; concluído só com a resposta; o que falhou mostra a
  falha na etapa, com a saída. Um processo parado nunca aparece girando.
- Cor: a de ação para o progresso, a de atenção para "precisa de você", a de erro para a falha. **Nunca
  azul-marinho** (proibido no projeto) nem cores genéricas de IA.
- Acessibilidade: a lista é `ol` com o estado de cada etapa no texto (não só no ícone); a mudança de etapa é
  anunciada uma vez por `aria-live="polite"`; tudo alcançável pelo teclado.

## Implementação

No sistema real (Blazor), o componente é desenhado em Razor e o movimento vem da camada TypeScript com a
biblioteca Motion, chamada pelo Blazor. O estado de cada etapa vem da camada de aplicação, nunca de cálculo
na tela.

## No Blazor: `Design/Trilha.razor`

```razor
<Trilha Estado="_trilha" AoAgir="AgirAsync" AoAbrir="e => _trilha = _trilha with { Aberta = e }" />
```

- **Estado:** `EstadoTrilha` (`Design/EstadoTrilha.cs`): título, contexto, link, etapas (`EtapaDaTrilha`: id, rótulo,
  `EstadoDaEtapa` Feita/Atual/Espera/Pendente/Falha, detalhe, selo, `AcaoDaEtapa`, subetapas, `InicioDaEtapa`), etapa aberta e
  anúncio. Quem usa monta o estado a partir do que o serviço devolveu e passa um **novo** objeto a cada mudança (o componente
  compara por referência e chama `cdmlTrilha.definir`). Nenhuma regra no componente.
- **Callbacks:** `AoAgir(AcaoNaTrilha(acao, etapa))`, `AoAbrir(etapa ou nulo)`, `AoFechar`. Vêm do navegador por `[JSInvokable]`
  ("AoAgir", "AoAbrir", "AoFechar") ou dos botões da versão estática.
- **Ciclo:** 1º render → `cdmlTrilha.criar`; a versão estática sai; render seguinte → `definir`; cada estado novo → `definir`;
  `DisposeAsync` → `destruir`. A camada de movimento é dona do DOM dentro de `[data-trilha-js]`: o Blazor nunca desenha ali.
- **Sem a camada de movimento** (JS não carregou, teste bUnit): a mesma trilha aparece estática, com as mesmas classes, os
  mesmos textos e a mesma acessibilidade; a etapa atual vira um ponto cheio (nada gira).
- **Acessibilidade:** `ol`; estado de cada etapa em texto oculto (", concluída", ", atual", ", precisa de você", ", falhou",
  ", pendente"); contador com `aria-label` "3 de 5 etapas concluídas"; `aria-live="polite"` com o anúncio; `aria-expanded` nas
  etapas com subetapas.
- **CSS:** bloco `.trilha-viva` em `wwwroot/css/componentes.css` (escopado, porque `trilha`, `etapa` e `marca` já tinham outro uso).
