# Recursos (feature flags no banco)

Pedido do dono (19/11 e 20/11/2026): ligar e desligar partes do sistema sem publicar de novo. Tela: Configuração › Recursos,
só do Master.

## Decisão

- **Catálogo em código, estado no banco.** `CatalogoDeRecursos` (domínio) lista chave estável, nome, descrição, área e o
  padrão (todos ligados: o comportamento de hoje não muda). O banco guarda só o que alguém mudou: `RegrasDeRecurso` (uma
  linha por recurso, escopo e alvo; índice único) e `MudancasDeRecurso` (trilha só-acrescenta: quem, quando, de/para,
  motivo). Recurso desconhecido vale ligado.
- **Uma decisão, um lugar.** `DecisaoDoRecurso`: usuário > perfil > ambiente > padrão do catálogo. Paciente no portal não é
  usuário da equipe: vale o ambiente e o padrão.
- **Uma pergunta.** `IServicoDeRecursos.EstaLigadoAsync(chave)` (e `DesligadosAsync()` para o menu), com retrato em memória
  de até 30 s, descartado a cada mudança: a mudança vale na hora.
- **Rota e menu num lugar.** `RotasDosRecursos` liga rota a recurso: a moldura tira o item do menu, da barra de baixo e do
  Ctrl K e mostra "Recurso desligado pela clínica" no lugar da tela; o layout do portal faz o mesmo.
- **Só o Master.** Permissão `Acessos.Recursos`: pela classificação existente, permissão do módulo Acessos não se dá a outro
  perfil nem a pessoa.

## Opções consideradas

| Opção | UX | DX | CX | UI |
|---|---|---|---|---|
| **Catálogo em código + regras no banco (escolhida)** | muda na hora, com trilha | chave nova é uma linha de código e um uso; sem semente | nada some sem querer (padrão ligado) | uma tela, abas por área |
| Tabela com todos os recursos semeada no banco | igual | semente idempotente a manter em cada instalação; chave órfã | risco de recurso sem linha ficar desligado | igual |
| Configuração no `appsettings` | pede publicar | simples | contradiz o pedido (sem deploy) | sem tela |

## As quatro lentes

- **UX:** o Master liga e desliga num interruptor; desligar pede confirmação simples; quem perde o recurso vê o aviso, nunca
  um erro.
- **DX:** regra num lugar (`DecisaoDoRecurso`), teste de domínio, de banco (padrão, perfil, usuário, cache, auditoria) e de
  tela (rota desligada, menu sem o item).
- **CX:** sem custo nem serviço externo; o padrão é ligado, então publicar não muda o dia de ninguém.
- **UI:** design system v6, componente novo `Interruptor` (tokens, 48 px no celular), detalhe em pop-out grande.

## Migração

Tabelas novas `RegrasDeRecurso` e `MudancasDeRecurso` (aditiva). O `BancoCdml` está mapeado; a migração é gerada na rodada.
