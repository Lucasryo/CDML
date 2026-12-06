# Arquitetura do CDML

Data: 06/12/2026 · Formato: C4 (contexto, contêineres, componentes) e um arc42 enxuto (qualidade, decisões, riscos).

Este documento descreve o que **existe no código hoje** (`src/`, `Program.cs`, os `Registro*.cs` e as portas em
`CDML.Aplicacao/Portas/`). Quando o código e o texto discordarem, vale o código, e este texto se corrige no mesmo PR.
As regras que um teste já garante estão marcadas com 🧪 e listadas em [Funções de aptidão](#7-funções-de-aptidão-o-que-o-teste-garante).

Plataforma: **.NET 10** (SDK fixado em `global.json`, `net10.0` em todos os projetos, `LangVersion latest`), ASP.NET Core
com Blazor no servidor, PostgreSQL com EF Core 10 (Npgsql). Uma instalação e um banco por clínica.

---

## 1. Contexto (C4, nível 1)

Quem usa o sistema e com quem ele fala.

```mermaid
flowchart LR
    equipe["👥 Equipe da clínica<br/>recepção, faturamento, financeiro,<br/>profissionais, gestão"]
    paciente["🧑 Paciente<br/>portal do paciente"]
    cdml(["CDML<br/>sistema clínico no navegador<br/>uma instalação por clínica"])
    smtp["Servidor SMTP<br/>(e-mail 'não responda')"]
    meta["WhatsApp Cloud API<br/>(Meta)"]
    cnpj["Consulta de CNPJ<br/>(BrasilAPI)"]
    arquivos["Arquivos trocados à mão<br/>extrato OFX/planilha, lote e<br/>demonstrativo TISS, nota em PDF, DICOM"]

    equipe -- "navegador (HTTPS)" --> cdml
    paciente -- "navegador (HTTPS)" --> cdml
    cdml -- "envia e-mail" --> smtp
    cdml -- "envia mensagem / recebe webhook" --> meta
    cdml -- "consulta" --> cnpj
    arquivos -- "importa / exporta" --- cdml
```

- O sistema **não** chama banco, operadora nem prefeitura por API: extrato, TISS e nota entram e saem como **arquivo**
  (`CDML.Integracoes/Extrato`, `Tiss`; `CDML.Aplicacao/Financeiro/Notas`). O PIX é QR Code estático gerado aqui
  (`Integracoes/Pix`), sem provedor.
- Cada serviço de fora fica **desligado** até a configuração da instalação ligá-lo (e-mail: `Email:Modo` = `Desligado`,
  `Arquivo` ou `Smtp`; WhatsApp: desligado, arquivo ou Cloud API). Decisões: [whatsapp-oficial](../decisoes/whatsapp-oficial.md),
  [integracoes-extrato-planilha](../decisoes/integracoes-extrato-planilha.md), [integracoes-qrcode-pix](../decisoes/integracoes-qrcode-pix.md),
  [lote-de-guias](../decisoes/lote-de-guias.md), [nota-so-pdf](../decisoes/nota-so-pdf.md).

## 2. Contêineres (C4, nível 2)

```mermaid
flowchart TB
    navegador["Navegador<br/>telas Blazor (circuito SignalR)<br/>portal do paciente"]
    subgraph servidor["Máquina da clínica (Linux)"]
        nginx["Nginx<br/>TLS, aponta para a cor no ar"]
        subgraph app["CDML.Web (processo .NET 10, cor azul ou verde)"]
            telas["Telas e portal<br/>Blazor no servidor"]
            tarefas["Tarefas em segundo plano<br/>régua, recorrências, fechamento,<br/>WhatsApp, pedidos do portal, DICOM"]
            comandos["Comandos de linha<br/>acesso, semeador, importação,<br/>limpezas de dados"]
        end
        pg[("PostgreSQL<br/>schema cdml<br/>migrações EF")]
        pasta[("Pastas do servidor<br/>comprovantes, vídeos,<br/>relatos, e-mails em arquivo")]
    end
    reserva[("Backup fora da máquina<br/>(repo2)")]

    navegador -- HTTPS --> nginx --> telas
    telas --> pg
    tarefas --> pg
    comandos --> pg
    telas --> pasta
    pg -. "backup (WAL e completas)" .-> reserva
```

- **Um executável** (`CDML.Web`) serve as telas, roda as tarefas (`AddHostedService`) e aceita comandos de linha que rodam
  e saem (`Program.cs`: `acesso ...`, `semear-ficticio`, `importar-amplimed`, `limpar-especialidades`...). O pacote leva junto
  o `migrar-banco` (`tools/empacotar.sh`), que aplica as migrações que faltam.
- **Troca sem queda:** duas cores (`cdml@azul`, `cdml@verde`), só uma no ar; o Nginx aponta para a ativa
  ([implantação, §12](../implantacao.md#12-troca-sem-queda-azul-e-verde)).
- Produção, reserva e homologação: [implantacao-01-producao-e-reserva](../decisoes/implantacao-01-producao-e-reserva.md),
  [implantacao-02-backup-e-restauracao](../decisoes/implantacao-02-backup-e-restauracao.md).

## 3. Componentes (C4, nível 3): as camadas

```mermaid
flowchart TB
    web["CDML.Web<br/>Telas/, Portal/, Entrada/, Moldura/<br/>Contratos/ (forma da tela) · Ligacoes/ (tradução)<br/>Program.cs e RegistroDasTelas: a composição"]
    infra["CDML.Infraestrutura<br/>Persistencia/ (BancoCdml, mapeamentos, migrações)<br/>RelogioDaClinica, Identidade/, Arquivos/<br/>tarefas em segundo plano"]
    integ["CDML.Integracoes<br/>Email/, WhatsApp/, Cnpj/, Pix/,<br/>Extrato/, Tiss/, Dicom/, Calendario/"]
    app["CDML.Aplicacao<br/>casos de uso por módulo · permissões · auditoria<br/>Portas/ (contratos do mundo de fora)"]
    dom["CDML.Dominio<br/>entidades e regras puras"]

    web --> infra
    web --> integ
    infra --> app
    integ --> app
    app --> dom
```

🧪 As setas são as **únicas** referências permitidas (`CamadasTests`). O domínio não usa nada além da plataforma; a
aplicação não usa EF Core, Npgsql nem ASP.NET; infraestrutura e integrações não se conhecem e não conhecem a Web.

**Como a aplicação fala com o mundo de fora:** pelas portas de `CDML.Aplicacao/Portas/`, implementadas embaixo e ligadas
na composição:

| Porta | Implementação | Registro |
|---|---|---|
| `IRelogio` | `Infraestrutura/RelogioDaClinica` (na prévia, `RelogioDaPrevia`) | `AddInfraestrutura` |
| `ITransacaoDoBanco` | `Infraestrutura/Persistencia/TransacaoDoBancoEf` | `AddInfraestrutura` |
| `IUsuarioAtual` | a pessoa da sessão (`Web/Entrada`) | `AddAcesso` |
| `IArmazenamentoDeArquivos` | `Infraestrutura/Arquivos` | `AddPersistenciaDoFinanceiro` |
| `IEnvioDeEmail`, `IVerificacaoDoEmail` | `Integracoes/Email` (desligado, arquivo ou SMTP) | `AddIntegracoes` |
| `IEnvioDeWhatsApp`, `IEnvioDeTemplateDoWhatsApp` | `Integracoes/WhatsApp` (desligado, arquivo ou Cloud API) | `AddIntegracoes` |
| `IConsultaDeCnpj` | `Integracoes/Cnpj` | `AddIntegracoes` |
| `IGeradorDePix` | `Integracoes/Pix` | `AddIntegracoes` |
| `IImportadorDeExtrato` | `Integracoes/Extrato` | `AddIntegracoes` |
| `IGeradorDeLoteTiss`, `ILeitorDeDemonstrativoTiss` | `Integracoes/Tiss` (XSD oficiais embutidos) | `AddIntegracoes` |
| `ICalendarioDeDiasUteis` | `Integracoes/Calendario` (feriados locais do cadastro) | `AddIntegracoes` |
| `IAvisoDeVagaAoPaciente`, `IAvisoDeImprevistoAoPaciente` | na própria Aplicação, sobre a porta do WhatsApp (o imprevisto nasce desligado) | `AddRecepcao` |

Resposta de quem fala com o mundo de fora: `DesfechoExterno` (`Portas/Resultados.cs`) com **Sucesso, Recusado, NaoSeSabe,
NaoConfigurado**. Falha de rede nunca vira "recusado"; serviço sem configuração nunca vira "falhou" (CLAUDE.md, DX 8).

**A tela e o banco (Blazor no servidor):** a tela vive o circuito inteiro; o banco não. Cada chamada a um contrato de tela
(`Web/Contratos/`) passa pelo `Ligacoes/PorOperacao`, que abre um **escopo por chamada** com o próprio `BancoCdml`, leva
quem está logado e passa pelo teto de conexões do circuito (`Ligacoes/LimiteDeLeituras`, 3 por circuito). Na prévia
(`Telas__Previa=true`), falsos com dados fictícios atendem os mesmos contratos (`Web/Previa/`).

## 4. Mapa dos módulos

Cada módulo tem a mesma fatia nas camadas. O registro de cada um é um método `Add*` chamado em `Program.cs`.

| Módulo | Domínio | Aplicação | Infraestrutura | Telas (Web) | Registro |
|---|---|---|---|---|---|
| Acesso (entrada, perfis, trilha de acesso) | `Acesso/` | `Acesso/` | `Identidade/`, `Persistencia/Acesso/` | `Entrada/` | `AddAcesso` (Web), `AddAcessoNaAplicacao` |
| Financeiro (títulos, caixa, conciliação, fechamento, notas, estoque, DMED) | `Financeiro/` | `Financeiro/` | `Persistencia/Financeiro/`, `Arquivos/` | `Telas/Financeiro/` | `AddFinanceiro`, `AddPersistenciaDoFinanceiro` |
| Cadastros (pessoas, profissionais, serviços e preços, convênios) | `Cadastros/` | `Cadastros/` | `Persistencia/Cadastros/` | `Telas/Configuracao/`, `Telas/Equipe/` | `AddFinanceiro`, `AddRecepcao` |
| Faturamento (guias, lotes TISS, glosa e recurso, repasses) | `Faturamento/` | `Faturamento/` | `Persistencia/Faturamento/` | `Telas/Faturamento/` | `AddFaturamento` |
| Recepção (agenda, chegada, balcão, recados, retenção) | `Recepcao/` | `Recepcao/` | `Persistencia/Recepcao/`, `Recepcao/` (tarefas) | `Telas/Recepcao/` | `AddRecepcao`, `AddWhatsAppNaInfraestrutura` |
| Consultório (atendimento, prontuário, documentos, DICOM) | `Consultorio/` | `Consultorio/` | `Persistencia/Consultorio/` | `Telas/Consultorio/` | `AddConsultorio`, `AddDicom` (Web) |
| Cobrança (régua de cobrança) | `Cobranca/` | `Cobranca/` | `Persistencia/Cobranca/`, `Cobranca/` (tarefa) | dentro do Financeiro | `AddCobranca`, `AddCobrancaNaInfraestrutura` |
| Portal do paciente | `Portal/` | `Portal/` | `Persistencia/Portal/`, `Recepcao/TarefaDosPedidosDoPortal` | `Portal/` | `AddPedidosDoPortalNaInfraestrutura` |
| CRM (chat e WhatsApp) | `Crm/` | `Crm/` | `Persistencia/Crm/` | `Telas/Recepcao/Crm/` | registros da Recepção |
| Análise (relatórios, metas, radar, perguntas) | `Analise/` | `Analise/`, `Perguntas/` | `Persistencia/Analise/` | `Telas/Analise/` | `AddAnalise` |
| Gestão (auditoria: ações, leituras do prontuário, acesso) | — | `Gestao/` | (as três trilhas) | `Telas/Gestao/` | `AddTelas` |
| Recursos (liga/desliga funções por instalação) | `Recursos/` | `Recursos/` | `Persistencia/Recursos/` | `Telas/Configuracao/` | `AddRecursos` |
| Situação do sistema (medidores, caixa de erros, recusas) | `Situacao/` | `Situacao/` | `Persistencia/Situacao/` | `Situacao/` | `AddSituacaoDoSistema` |
| Implantação (semeador fictício, importação, exportação completa) | `Implantacao/` | `Implantacao/` | `Persistencia/Implantacao/` | `Implantacao/` (comandos) | `Program.cs` |
| Treinamento (vídeos por perfil) | — | `Treinamento/` | `Treinamento/` | `Telas/Equipe/` (aba Treinamento) | `AddTreinamento`, `AddTreinamentoNaInfraestrutura` |

Pastas de apoio sem módulo próprio: `Aplicacao/Filtros` (filtro e paginação das listas), `Aplicacao/Email` (moldura dos
e-mails), `Aplicacao/Integracoes` (permissões da tela de integrações), `Dominio/Equipe`. Dono de cada pasta:
[trabalho-em-paralelo](../trabalho-em-paralelo.md). Detalhe por módulo: [`docs/modulos/`](../modulos/).

## 5. Fluxo de uma ação de dinheiro

Exemplo real: **lançar uma conta a pagar** (Financeiro › Contas a pagar › Lançar).

```mermaid
sequenceDiagram
    actor P as Pessoa
    participant T as Tela (Telas/Financeiro)
    participant C as IContasAPagar<br/>(PorOperacao: escopo + vaga)
    participant L as ContasAPagarSobreOMotor<br/>(Ligacoes/TitulosSobreOMotor.cs)
    participant S as ServicoDeTitulos.LancarAsync<br/>(Aplicacao/Financeiro)
    participant D as Titulo.Criar<br/>(Dominio/Financeiro)
    participant B as DadosDoFinanceiroEf<br/>(BancoCdml, PostgreSQL)

    P->>T: confere o formulário e clica "Lançar"
    Note over T: a chave de idempotência nasceu<br/>quando o formulário abriu
    T->>C: LancarAsync(comando)
    C->>L: abre escopo próprio (quem está logado)
    L->>S: NovoTitulo(..., ChaveDeIdempotencia)
    S->>S: ExecutarAsync: confere a permissão
    S->>B: já existe título com essa chave?
    alt já existe (duplo clique, F5)
        B-->>S: id do existente
    else novo
        S->>S: valida cadastros e período (mês fechado recusa)
        S->>D: cria título e parcelas (decimal, regras do domínio)
        S->>B: Adicionar(título) + Auditar("titulo.lancado")
        S->>B: SalvarAsync: ato e auditoria no MESMO salvamento
        alt corrida: índice único da chave recusa
            B-->>S: RegistroRepetidoException → devolve o existente
        end
    end
    S-->>L: Resultado<Guid> (ou a frase do erro, com o campo)
    L-->>T: ResultadoDaAcao
    T-->>P: "Lançado" ou a frase junto do campo
```

O que cada passo garante:

- **Nada pela metade:** um caso de uso termina num único `SalvarAsync`; o que junta vários casos de uso usa
  `ITransacaoDoBanco` (ou tudo fica, ou nada fica).
- **Duplo clique não lança duas vezes:** a chave vem da tela; o índice único filtrado na chave
  (`Persistencia/Financeiro/MapeamentoDoFinanceiro.cs`) segura a corrida.
- **Auditoria no mesmo salvamento:** `Auditar(...)` acrescenta um `RegistroDeAuditoria` com o autor da sessão
  (`IUsuarioAtual`) e a hora do `IRelogio` 🧪.
- **Lançamento não se apaga:** corrige-se com estorno (quem, quando, por quê). A trilha de acesso recusa `UPDATE`/`DELETE`
  no próprio banco (`Persistencia/Acesso/TrilhaSoAcrescenta.cs`, gatilho aplicado pela migração).
- **Dinheiro é `decimal`** 🧪; arredondamento com regra escrita ([financeiro-arredondamento](../decisoes/financeiro-arredondamento.md)).
- **Erro diz o que fazer:** `ExecutarAsync` traduz permissão, mês fechado, não encontrado, regra violada, gravação
  concorrente e registro repetido em `Resultado` com a frase e o campo; a tela mostra junto do campo.

Decisão que fixou o desenho: [financeiro-camadas-e-acesso-a-dados](../decisoes/financeiro-camadas-e-acesso-a-dados.md)
(porta `IDadosDoFinanceiro` com `IQueryable`, sem repositório por entidade).

## 6. Atributos de qualidade e onde cada um é garantido

| Atributo | Meta ou regra | Onde se garante |
|---|---|---|
| **Desempenho** | Telas abrem sem esperar o banco em fila; listas grandes paginam no banco | Escopo e vaga por chamada (`Ligacoes/PorOperacao`, `LimiteDeLeituras`); leituras uma por vez na tela 🧪; paginação e filtro no banco ([listas-e-paginacao](../decisoes/listas-e-paginacao.md)); índices nas leituras (migração Etapa31); arquivos estáticos com versão e compressão (`Estaticos/`); prova de carga (`.github/workflows/prova-de-carga.yml`) |
| **Disponibilidade** | 99,5% no horário da clínica; erro de pessoa RPO 0 / RTO 2 h; perda da máquina RPO ≈ 2 min / RTO 4 h, só com o `repo2` ([SLO](../decisoes/slo-e-metas-de-desempenho.md)) | Troca sem queda azul/verde; uma VPS só (a reserva foi cortada em 19/11/2026) e backup fora da máquina (`repo2`); ensaio de restauração a cada 3 meses ([implantacao.md](../implantacao.md)); migração só acrescenta 🧪, então a versão anterior roda sobre o banco novo |
| **Segurança e LGPD** | Dado de saúde é sensível; segredo nunca no repositório | Senha, segundo fator, sessão e permissões por perfil ([acesso-01](../decisoes/acesso-01-senha-e-segundo-fator.md), [acesso-02](../decisoes/acesso-02-sessao-e-permissoes.md)); permissão conferida no caso de uso (`ExecutarAsync`, `Exigir*`); leitura do prontuário registrada; configuração sensível só por variável de ambiente; `tools/conferir-segredos.py` no CI; envio a terceiro só com decisão registrada |
| **Auditabilidade** | Quem, quando e o quê de todo ato; trilha não se altera | Auditoria no mesmo salvamento do ato; três trilhas (ações, leituras do prontuário, acesso) na Gestão › Auditoria (`Aplicacao/Gestao`); trilha de acesso só-acréscimo no banco; estorno no lugar de apagar |
| **Manutenibilidade** | Uma regra, um lugar, um teste | Camadas 🧪; regra fora da tela; convênio é dado 🧪; relógio injetado 🧪; registro por módulo (`Add*`); contratos de tela separados das ligações; build com aviso = erro; testes contra PostgreSQL real; robôs no navegador ([robos-de-teste](../decisoes/robos-de-teste.md)) |
| **Correção do dinheiro** | Centavo certo, nada lançado duas vezes | `decimal` 🧪; idempotência por chave com índice único; mês fechado recusa lançamento; integração externa com três respostas (deu certo, recusou, não sei: DX 8) |

## 7. Funções de aptidão: o que o teste garante

Regras de arquitetura do [CLAUDE.md](../../CLAUDE.md) que deixaram de depender de alguém lembrar. Rodam na suíte comum
(`dotnet test`), sem banco, em segundos, em `tests/CDML.Testes/Arquitetura/`. Cada uma tem uma prova do contrário (o teste
pega o caso ruim) e, quando há legado, uma lista de exceções com o motivo, que só diminui.

| Regra | Teste | O que reprova |
|---|---|---|
| Camadas (Tecnologia; DX 1) | `CamadasTests` | `ProjectReference` fora do desenho; Domínio usando algo além da plataforma; Aplicação usando EF Core, Npgsql, ASP.NET ou camada de cima; Infraestrutura e Integrações se conhecendo ou conhecendo a Web |
| Dinheiro é `decimal` (DX 3) | `DinheiroEmDecimalTests` | propriedade, campo, parâmetro ou retorno `double`/`float`/`Half` com nome de dinheiro (Valor, Preço, Total, Saldo, Juros, Multa, Desconto, Repasse...) no Domínio e na Aplicação |
| Hora pelo relógio da clínica | `RelogioDaClinicaTests` | `DateTime.Now/UtcNow/Today` ou `DateTimeOffset.Now/UtcNow` no Domínio e na Aplicação |
| Nada de leituras em paralelo na tela (lição do DbContext) | `LeiturasEmParaleloNaTelaTests` | `Task.WhenAll`, `Parallel.*` ou `AsParallel` em `src/CDML.Web` |
| Migração só acrescenta (DX 6) | `MigracoesSoAcrescentamTests` (arquivos gerados) e `Fundacao/MigracaoTests` (modelo ainda sem migração) | `DropTable`, `DropColumn`, `RenameColumn`, `RenameTable`, `AlterColumn`, `DropSchema` ou SQL equivalente no `Up` |
| Convênio é dado, não código (DX 2) | `ConvenioEDadoTests` | nome de operadora de plano de saúde fora de comentário em `src/` |
| Especialidade fora das regras (v95) | `SemEspecialidadeNasRegrasTests` | serviço de Aplicação novo lendo o cadastro de especialidades |

Outras redes que já existiam: `tools/conferir-*.py` (segredos, grade de 8, padrões, pastas, tamanho, esperas fixas) e
`GravacoesDosContratosTests` (todo método que grava passa pelo `PorOperacao` como gravação).

## 8. Decisões arquiteturais

| Tema | Decisão |
|---|---|
| Plataforma e forma do sistema | [tecnologia-do-backend](../decisoes/tecnologia-do-backend.md) (C#/.NET, um sistema por clínica; hoje .NET 10) |
| Camadas e acesso a dados | [financeiro-camadas-e-acesso-a-dados](../decisoes/financeiro-camadas-e-acesso-a-dados.md) |
| Regras do núcleo financeiro | [financeiro-regras-do-nucleo](../decisoes/financeiro-regras-do-nucleo.md), [financeiro-arredondamento](../decisoes/financeiro-arredondamento.md) |
| Acesso | [acesso-01-senha-e-segundo-fator](../decisoes/acesso-01-senha-e-segundo-fator.md), [acesso-02-sessao-e-permissoes](../decisoes/acesso-02-sessao-e-permissoes.md), [acesso-por-perfil](../decisoes/acesso-por-perfil.md) |
| Implantação | [implantacao-01-producao-e-reserva](../decisoes/implantacao-01-producao-e-reserva.md), [implantacao-02-backup-e-restauracao](../decisoes/implantacao-02-backup-e-restauracao.md) |
| Recursos por instalação | [recursos-feature-flags](../decisoes/recursos-feature-flags.md) |
| Integrações | [whatsapp-oficial](../decisoes/whatsapp-oficial.md), [integracoes-extrato-planilha](../decisoes/integracoes-extrato-planilha.md), [integracoes-qrcode-pix](../decisoes/integracoes-qrcode-pix.md), [lote-de-guias](../decisoes/lote-de-guias.md) |
| Listas | [listas-e-paginacao](../decisoes/listas-e-paginacao.md), [filtros](../decisoes/filtros.md) |
| Testes e CI | [robos-de-teste](../decisoes/robos-de-teste.md), [custo-do-ci](../decisoes/custo-do-ci.md) |
| Telas | [design-system-v6](../decisoes/design-system-v6.md), [telas-grandes](../decisoes/telas-grandes.md) |

Mudar uma seta da seção 3, uma porta ou o fluxo da seção 5 pede decisão nova em `docs/decisoes/` (nas quatro lentes) e a
atualização deste documento e de `CamadasTests` no mesmo PR.

## 9. Riscos e dívidas conhecidas

- **Legado de especialidades:** a lista de `SemEspecialidadeNasRegrasTests` ainda tem serviços que leem o cadastro antigo;
  saem com a limpeza da v95 na produção.
- **Composição grande na Web:** `RegistroDasTelas.cs` e `Entrada/RegistroDoAcesso.cs` registram muita coisa; módulo novo
  registra no próprio `Add*`, não nesses arquivos.
- **Dependências nativas:** o DICOM usa codecs nativos (`fo-dicom.Codecs`) e o runtime do .NET 10 pede chamadas de sistema
  que o filtro do serviço precisa permitir (`deploy/systemd/cdml@.service`).

## As quatro lentes deste documento

- 🧑‍💻 **UX:** nada muda na tela; as regras que protegem quem usa (nada pela metade, duplo clique, leitura sem travar)
  passam a ter dono e teste.
- 🛠️ **DX:** um mapa de onde mora cada coisa e testes que dizem, em português, o que fazer quando uma regra quebra.
- 🤝 **CX:** custo zero (testes sem banco, segundos na suíte comum); menos risco de defeito de dinheiro chegar à clínica.
- 🎨 **UI:** sem efeito.
