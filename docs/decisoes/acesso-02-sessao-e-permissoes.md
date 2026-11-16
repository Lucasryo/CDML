# Acesso 02: sessão, perfis e permissões declaradas pelos módulos

**Situação:** decidido pela frente de entrada (etapa 1).

## O que ficou decidido

1. **Sessão em cookie** cifrado `__Host-cdml` (HttpOnly, Secure, SameSite=Lax), que cai com
   **60 min sem uso** ou **10 h no máximo**, e com o navegador fechado. Leva um **carimbo de
   segurança**; trocar senha, recadastrar o aplicativo, ser desativado ou "sair de todas as
   sessões" muda o carimbo e derruba toda sessão no pedido seguinte. As telas Blazor, que não
   reenviam o cookie, são conferidas a cada minuto.
2. **Perfis de partida:** (atualizado em 15/11/2026 por [acesso-por-perfil.md](acesso-por-perfil.md): o Gestor passou a
   se chamar **Master**, e chegaram Gerente, Recepção e Profissional; e por [moldura-e-perfis.md](moldura-e-perfis.md):
   Financeiro e Faturamento viraram um perfil só, o Financeiro) Gestor (todas as permissões, inclusive as de módulo futuro; não se
   altera), Financeiro e Faturamento. Cada pessoa tem um perfil **e ajustes próprios** (extras e
   retiradas), definidos pelo gestor na tela **Usuários e acessos**. A clínica nunca fica sem
   alguém que gerencie acessos (o serviço recusa).
3. **Permissão é constante de texto do módulo dono**, marcada com `[Permissao]`:
   ```csharp
   public static class PermissoesDoFinanceiro
   {
       [Permissao("Contas a pagar", "pagar", PerfisDePartida = PerfilDePartida.Financeiro)]
       public const string Pagar = "Financeiro.Pagar";
   }
   ```
   O catálogo acha todas por reflexão nos assemblies `CDML.*`; a tela lista o catálogo sem
   conhecer módulo nenhum. Código repetido ou fora de "Modulo.Acao" impede a partida, com a frase
   do que corrigir. Permissão que aparece pela primeira vez vai aos perfis de partida que a
   declaram, uma vez; depois, quem decide é o gestor.
4. **Duas barreiras:** a página com `[ExigePermissao(...)]` nem abre sem a permissão, e o botão
   nasce apagado (`IUsuarioAtual.Pode`); o serviço confere `Pode` de novo e recusa sozinho.
5. **`IUsuarioAtual`** vem da sessão (cookie na requisição, circuito na tela Blazor); permissão
   não declarada é sempre falsa e deixa aviso no registro.

## Sessão: opções comparadas

| | Cookie próprio + carimbo (escolhido) | ASP.NET Core Identity | Token JWT |
|---|---|---|---|
| 🧑‍💻 UX | igual para quem usa | igual | igual; mas "sair de todas" só vale quando o token vence |
| 🛠️ DX | ~10 classes nossas, em pt-BR, só o que o caso pede; testes de ponta a ponta | pronto, mas traz tabelas, telas e nomes próprios (AspNetUsers...) que brigam com o modelo e com a regra "migração na integração"; customizar 2FA obrigatório e permissão por módulo é quase reescrever | feito para API e celular; no Blazor do servidor não ajuda e complica a revogação |
| 🤝 CX | revogação imediata (desativar e sair de todas valem no próximo pedido) | revogação por carimbo também existe | revogação fraca é risco com dinheiro |
| 🎨 UI | telas do nosso design | telas do modelo pedem reescrita para o design | indiferente |

## Declaração de permissões: opções comparadas

| | Atributo em constante + reflexão (escolhido) | Cada módulo registra uma lista no DI | Lista fixa (enum) no módulo de acesso | Só no banco, criadas na tela |
|---|---|---|---|---|
| 🧑‍💻 UX | o gestor vê área, verbo e descrição escritos por quem fez o módulo | igual | igual | o gestor teria de inventar permissões |
| 🛠️ DX | o módulo declara onde usa; zero registro; o compilador acha a constante; o catálogo recusa repetida | um passo a mais que se esquece; esquecer = permissão invisível na tela | toda frente editaria o mesmo arquivo (briga de merge que o trabalho em paralelo proíbe) | o código não teria constante para conferir |
| 🤝 CX | módulo novo chega com as permissões nos perfis certos, sem o gestor precisar saber | igual, se ninguém esquecer | igual | trabalho manual a cada módulo |
| 🎨 UI | tabela por área, montada do catálogo | igual | igual | igual |

## O que cada frente faz para usar

- Declara as permissões numa classe sua (`PermissoesDoFinanceiro`, `PermissoesDaCobranca`) com `[Permissao]`.
- Na página: `@attribute [ExigePermissao(PermissoesDoFinanceiro.Pagar)]`. No botão: `disabled` com
  `!UsuarioAtual.Pode(...)` e o motivo no `title`.
- No serviço: `if (!usuarioAtual.Pode(PermissoesDoFinanceiro.Pagar)) return recusa;` (segunda barreira).
- Em tela Blazor, cada clique abre um escopo com `EscopoDeOperacao.Abrir()`: ele leva quem está na
  tela para o escopo novo (sem isso, o `IUsuarioAtual` do escopo não sabe quem é).

## As quatro lentes

- 🧑‍💻 **UX:** mudança de acesso vale na próxima tela da pessoa, sem precisar sair; o que difere
  do perfil aparece marcado ("além do perfil", "tirada do perfil"); senha provisória e código
  avulso aparecem uma vez, com a instrução de entregar pessoalmente.
- 🛠️ **DX:** uma regra num lugar (serviço), duas barreiras, catálogo sem registro; o cache das
  permissões é relido na hora quando o gestor muda algo (uma instalação é um processo só).
- 🤝 **CX:** o gestor configura sozinho; desativar alguém vale na hora em todos os aparelhos;
  toda alteração fica na trilha, que o PostgreSQL só deixa acrescentar.
- 🎨 **UI:** tela Usuários e acessos segue `design/v2/usuarios.html` (pessoas, perfis, histórico),
  com as classes do design system.

## Não verificado

- O comportamento com a moldura definitiva da frente de telas (a página usa o leiaute padrão dela).
- A tela de acessos com o circuito Blazor num navegador de verdade: os testes abrem a página
  pré-renderizada por HTTP; o clique interativo não foi exercitado por teste automático.
