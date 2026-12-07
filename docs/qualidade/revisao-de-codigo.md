# Revisão de código obrigatória

Regra do dono de 30/11/2026, que vale a partir da v98: **nenhum ramo entra na rodada sem a revisão de OUTRO agente.**
O plano está em `Shared/CDML/plano-paginas-grandes.md`, na Etapa 1.

- **Quem revisa:**
  - a Qualidade revisa a Clínica, o Financeiro e o Design;
  - a Clínica revisa a Qualidade.
- **O que o revisor responde:**
  - **"aprovado"**, por escrito, com o SHA revisado;
  - ou **"mudanças"**, com a lista do que voltar a fazer, cada item com arquivo, linha e o número deste documento.
- **O Chefe só junta** ramo com "aprovado" escrito pelo revisor, e com o SHA aprovado igual ao SHA que vai à rodada. Commit novo depois do "aprovado" pede uma revisão nova, só das mudanças.
- **Esta lista cresce:** toda falha nova de CI vira um item aqui, no mesmo commit da lição em `licoes-do-ci.md`.
- **A skill `code-review`** pode rodar como segunda opinião automática. Ela não substitui a revisão do agente.

## Como revisar

1. `git diff origin/main...<SHA> --stat` mostra o tamanho e os arquivos. Ramo grande demais para revisar com cuidado volta com o pedido de dividir.
2. `python3 tools/conferir-padroes.py` e `python3 tools/conferir-esperas-fixas.py` devem ficar limpos, em segundos.
3. Leia o diff inteiro com esta lista ao lado. Cada item tem o **como conferir**.
4. Responda no formato abaixo.

```
Revisão de <ramo> @ <SHA> · <revisor> · <data>
Resultado: aprovado | mudanças
1. <item da lista> · <arquivo:linha> · <o que mudar>
Conferi: <itens 1–7 olhados; o que ficou sem conferir e por quê>
```

## A lista

### 1. Banco: poucas idas e nenhuma ida em paralelo pela tela

Motivo: em 30/11, às 14:09, o pool chegou a 50 conexões com 2 ou 3 pessoas usando o sistema.

- **Nenhuma tela com `Task.WhenAll` de chamadas ao serviço.** Cada chamada abre um escopo com um `DbContext` e uma conexão (`Web/Ligacoes/PorOperacao.cs`). Leia em sequência, ou junte numa leitura só do serviço.
  - Como conferir: `git diff origin/main...SHA -- 'src/CDML.Web/**' | grep -n "WhenAll"`.
- **Nada de `IServiceProvider`, `IServiceScopeFactory` ou `CreateScope` em tela.** A tela fala com o contrato (`I…NaTela`), e o escopo é do `PorOperacao`.
  - Como conferir: `grep -n "IServiceProvider\|ServiceScope\|CreateScope" -- 'src/CDML.Web/Telas/**'` no diff.
- **Leituras agrupadas.**
  - Uma tela que precisa de 3 números do mesmo lugar pede os 3 numa chamada.
  - Nada de ler o banco dentro de um laço (N+1). Isso vale nos serviços também: `foreach` com `await dados.…Async` dentro.
- **Nada do circuito depois de um await em código que pode sobreviver a ele.** Serviço, leitura ou cache que roda fora da tela (Task.Run, leitura compartilhada, cache da moldura) captura ANTES do primeiro await o que precisa do circuito (o Id e o perfil do `IUsuarioAtual`, o `IServiceProvider`) e passa o VALOR adiante. Depois do await, o circuito pode ter fechado (troca de página inteira) e ler o serviço dá ObjectDisposedException, que derruba o circuito ("Unhandled exception in circuit"). Com o circuito fechado, o que já foi pedido roda no escopo da própria operação (fabricante raiz, `PorOperacao`) e termina normal; o que lê o circuito depois do fechamento trata o fechamento como "saiu" (a moldura devolve vazio). Nunca deixe escapar ObjectDisposedException.
  - Como conferir: em cada método `async` novo fora de `.razor`, procure uso de `usuario.`, `circuito.`, `Servicos.` ou `GetService` DEPOIS do primeiro `await`.
- **Contagem de idas ao banco por tela.** O autor diz no pedido de revisão quantas leituras a tela faz ao abrir, e quantas fazia antes.
- **Consulta de lista com limite** (`Take`, página). Consulta só de leitura usa `Ler<T>()` (sem rastreamento).

### 2. Componentes: só os nossos, usados direito

- **Só os componentes padrão** do design system (`src/CDML.Web/Design/`). HTML solto com a mesma função de um componente que já existe volta para o componente.
- **Atributo solto** (lição 42): atributo que o componente não declara nem captura derruba a tela. O `conferir-padroes.py` (regra `atributo-solto`) pega a maioria. Confira à mão o componente novo, que precisa de `CaptureUnmatchedValues` se receber `data-*`.
- **Foco devolvido** (lição 38): pop-out tirado da tela com `@if` devolve o foco a quem abriu.
- **Botão ocupado sem `disabled`** (lição 37): use o estado "ocupado" do `Botao`, que não perde o foco.
- **Corrida** (lição 41): resposta atrasada do serviço não sobrescreve o que a pessoa já escolheu (`??=`, contador de preparo).

### 3. Grade e listas: nada por cima do vizinho

- **Nada que cubra o vizinho.** Livre, bloco ou cartão na grade da Agenda não passa por cima de outro (o defeito da v96.1). Posição absoluta pede o teste da sobreposição.
- **`col-folga`** só na coluna que estica e corta (lição 39).
- **Seletores estáveis para o robô:** cada linha e cada ação tem `data-*` próprio (`data-linha`, `data-acao`). Nada de `Nth` por posição para escolher o que importa.

### 4. Robô e teste: espera estado, não tempo

- **O robô espera o marcador de pronto** (`data-…-lido`, ou nenhum `[data-estado=carregando]`), nunca um tempo fixo (lição 30).
  - Como conferir: `tools/conferir-esperas-fixas.py`.
- **Escolhe por atributo estável** (`data-acao`, `data-linha`, nome EXATO do botão), não por texto parcial: "Cancelar" casa com "Cancelar a guia".
- **bUnit espera com o prazo do `Esperar`** (`ContextoDasTelas.Prazo`, lição 41), não com o 1 s padrão.
- **Hora e dia:** o que muda com a hora roda também com `CDML_RELOGIO=sexta-17h|domingo-10h|util-23h` (lição 1).
- **Dado que outro robô não toca** (lição 91): nada de "1ª linha" de lista que outros robôs mexem (recebimentos, horários de hoje); e atributo que muda com um clique (`href`, `data-*`) se lê depois de `ToHaveAttributeAsync` com o valor novo.
- **A prévia é uma só para todos os robôs:** robô que muda o "ver como" (ou outro estado global da prévia) o devolve ao Master num `finally`. Senão o robô seguinte cai (o `#rb-valor` do RoteiroDaRecepcao sumiu com o "ver como" deixado em Recepção, 01/12).
  - Como conferir: `grep -n "ver-como" ` no robô novo; cada um tem o `finally` com `perfil=master`.
- **Prova de robô traz a duração em segundos:** "Passed … < 1 ms" é teste pulado, não prova. O pedido mostra a linha `Passed … [N s]`.
- **Seletor ou texto mudado na tela:** o autor fez `grep` em `tests/` e ajustou tudo o que usava o antigo.

### 5. Tamanho

**Regra do dono (30/11/2026, ~19:00): "tela nova nasce pequena; tela grande existente não é dividida nem cresce, salvo pedido".** O sistema está funcionando: não se dividem as telas grandes de hoje.

- **Arquivo novo com até 400 linhas.** A tela nova nasce em partes pequenas (componentes e classe de estado), nunca num arquivo só.
- **Arquivo que já existe pode crescer até 800 linhas.**
- **O que já passava de 800 linhas em 30/11 não é dividido e não cresce nem uma linha, salvo pedido escrito do dono ou do Chefe.** Hoje são `Agenda.razor`, `RecepcaoDoDia.razor`, `Guias.razor`, `FluxoPacienteNovoEAgendar.razor`, `Atendimento.razor`, `ServicosEPrecos.razor`, `Pacientes.razor`, `Retencao.razor` e os outros da base. O que for preciso acrescentar nelas sai num componente ou numa classe nova (até 400 linhas).
  - Como conferir: `python3 tools/conferir-tamanho.py`, que roda no CI com as outras conferências e reprova sozinho. A base dos tamanhos de 30/11 fica em `tools/tamanhos.json`, PRESA: não sobe, e só desce quando um arquivo encolhe por conta própria (`--atualizar`).
- **Tempo por tela:** p95 abaixo de 1,5 s, com zero queda e zero erro, medido pela prova de carga (`tests/CDML.Robos/Carga`, workflow manual `prova-de-carga.yml`, só na homologação). Uma tela que reprova volta para a área dona.

### 6. Textos simples

- Frase curta, em português simples, que diz o que fazer.
- Sem "especialidade" nas regras e telas (decisão de 25/11; o teste `SemEspecialidadeNasRegrasTests` pega parte).
- Sem chave solta `{0}` ou `{}` e sem nome de configuração cru (`WhatsApp__Modo`) na tela.

### 7. Prova negativa

- **Toda correção vem com um teste que FALHA sem ela.** O autor diz no pedido como provou: reverteu a correção e viu o teste ficar vermelho.
- **Regra nova do `conferir-padroes.py`** traz a pasta de prova em `tools/padroes-provas/<regra>` e passa no `--provar`.

### 8. Segredos, dados e migração

- Nenhum segredo, IP ou dado real no diff. Os dados são só fictícios (`Fictícia`, `@exemplo.invalid`). O `conferir-segredos.py` e o `conferir-padroes.py` (dado fictício) pegam parte.
- Nenhuma migração gerada no ramo. As tabelas e colunas novas vão listadas no pedido; a migração é do Chefe.
- A regra de negócio fica na Aplicação ou no Domínio, com a permissão conferida ali, não só na tela.

## Itens vindos de falhas do CI

Cada falha nova de CI entra aqui, com a data, a lição e o item que a teria pegado na revisão.

| Data | Lição | Falha | Item |
|---|---|---|---|
| 30/11 | — | pool em 50 conexões com 2 ou 3 pessoas (produção) | 1 |
| 30/11 | — | rodada/v98: LeituraDaMoldura lia `usuario.Id` depois do await, com o circuito já descartado (ObjectDisposedException em UsuarioDaPrevia.QuemEntrou; RoteiroDaRecepcaoTests) | 1 |
| — | 42 | atributo solto derruba a tela | 2 |
| — | 41 | escolha sobrescrita pela resposta atrasada; bUnit com 1 s | 2, 4 |
| — | 37, 38 | botão ocupado perdia o foco; pop-out sem devolver o foco | 2 |
| — | — | livre da grade da Agenda por cima do vizinho (v96.1) | 3 |
| 01/12 | — | robô novo deixou o "ver como" da prévia em Recepção e derrubou o RoteiroDaRecepcao; "Passed < 1 ms" tomado por prova | 4 |
