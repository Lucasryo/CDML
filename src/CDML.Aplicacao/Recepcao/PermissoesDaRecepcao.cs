using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// As permissões da recepção. O catálogo de acessos as acha pelo atributo. Recepção e Gerente nascem com as do balcão; o
/// Profissional, só com a da própria agenda (decisão do dono, 15/11/2026). A exceção do balcão (decisão do dono, 15/11/2026,
/// docs/decisoes/pagamento-no-balcao.md): receber o particular e abrir e fechar o próprio caixa às cegas mostram à recepção
/// o valor DA cobrança dela e os recebimentos que ELA fez hoje; nada mais (nem saldo, nem esperado, nem outros dias).
/// </summary>
public static class PermissoesDaRecepcao
{
    private const PerfilDePartida Balcao = PerfilDePartida.Recepcao | PerfilDePartida.Gerente;

    /// <summary>Ver a recepção do dia, a agenda e os pacientes.</summary>
    [Permissao("Recepção", "ver", PerfisDePartida = Balcao, Descricao = "Ver a fila do dia, a agenda de todos os profissionais e a ficha dos pacientes.")]
    public const string Ver = "Recepcao.Ver";

    /// <summary>Cadastrar e alterar paciente e carteirinha.</summary>
    [Permissao("Pacientes", "cadastrar e alterar", PerfisDePartida = Balcao, Descricao = "Cadastrar paciente, alterar a ficha e as carteirinhas do convênio.")]
    public const string CadastrarPaciente = "Recepcao.CadastrarPaciente";

    /// <summary>Imprimir a ficha cadastral do paciente (sem nada clínico) para levar a outra clínica (dono, 17/12/2026, issue #10).</summary>
    [Permissao("Pacientes", "imprimir a ficha", PerfisDePartida = Balcao,
        Descricao = "Imprimir a ficha cadastral do paciente (identificação, endereço, contato e convênio; nada clínico) para levar a outra clínica. Fica na trilha.")]
    public const string ImprimirFicha = "Recepcao.ImprimirFicha";

    /// <summary>
    /// Liberar a trava de consulta do convênio (marcar consulta pelo plano antes do intervalo), com motivo. Só a gerência: não nasce
    /// com nenhum perfil de balcão (o Gerente recebe sozinho). A cobertura do plano não tem liberação: a saída é o particular.
    /// </summary>
    [Permissao("Agenda", "liberar a trava de consulta do convênio", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Liberar a consulta pelo convênio antes do intervalo do cadastro, para um paciente e um dia, com motivo (fica na trilha).")]
    public const string LiberarTravaDeConsulta = "Recepcao.LiberarTravaDeConsulta";

    /// <summary>Marcar, remarcar, confirmar e cancelar (com motivo).</summary>
    [Permissao("Agenda", "marcar", PerfisDePartida = Balcao, Descricao = "Marcar, encaixar, remarcar, confirmar e cancelar horários (o cancelamento guarda o motivo).")]
    public const string Agendar = "Recepcao.Agendar";

    /// <summary>Registrar a chegada, o atendimento, a falta, e emitir a declaração de comparecimento.</summary>
    [Permissao("Recepção do dia", "registrar chegada", PerfisDePartida = Balcao,
        Descricao = "Registrar chegada, início do atendimento, atendido e falta, e emitir a declaração de comparecimento.")]
    public const string RegistrarChegada = "Recepcao.RegistrarChegada";

    /// <summary>
    /// A grade de cada profissional, os bloqueios, as salas, os limites da fila e o usuário de cada profissional. As especialidades
    /// e os tipos de atendimento saíram daqui em 16/11/2026 ("gerência configura"): são de <see cref="Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar"/>.
    /// </summary>
    [Permissao("Agenda", "configurar", PerfisDePartida = Balcao,
        Descricao = "Definir a grade de cada profissional (dias, horários, duração), bloquear horários e ligar o profissional ao usuário dele.")]
    public const string ConfigurarAgenda = "Recepcao.ConfigurarAgenda";

    /// <summary>Incluir na lista de espera, oferecer a vaga que combina e tirar da lista (com motivo).</summary>
    [Permissao("Lista de espera", "incluir e oferecer vaga", PerfisDePartida = Balcao,
        Descricao = "Incluir paciente na lista de espera, oferecer a vaga que combina (aceitou ou recusou) e tirar da lista com o motivo.")]
    public const string ListaDeEspera = "Recepcao.ListaDeEspera";

    /// <summary>
    /// Pedir ao convênio a autorização prévia de um horário marcado e registrar a resposta (senha e validade, ou a negativa). A
    /// mesma senha vai depois para a guia. De partida, Recepção e Gerente; o gestor pode dar ao Financeiro (que fatura): a tela
    /// abre para ele só na aba Autorizações.
    /// </summary>
    [Permissao("Autorizações do convênio", "pedir e registrar a resposta", PerfisDePartida = Balcao,
        Descricao = "Ver os horários de convênio que precisam de autorização, registrar o pedido ao convênio e a resposta (senha e validade, ou o motivo da negativa). A senha segue para a guia.")]
    public const string AutorizacaoPrevia = "Recepcao.AutorizacaoPrevia";

    /// <summary>O profissional vê a própria agenda (só leitura).</summary>
    [Permissao("Minha agenda", "ver a própria agenda", PerfisDePartida = PerfilDePartida.Profissional | PerfilDePartida.Gerente,
        Descricao = "O profissional ligado a este usuário vê a própria agenda do dia e da semana, e quem já chegou. Só leitura.")]
    public const string VerPropriaAgenda = "Recepcao.VerPropriaAgenda";

    /// <summary>Chamar o paciente para a sala (o painel da sala de espera mostra). O profissional chama os próprios pacientes.</summary>
    [Permissao("Recepção do dia", "chamar", PerfisDePartida = Balcao | PerfilDePartida.Profissional,
        Descricao = "Chamar o paciente que chegou para a sala ou consultório; o painel da sala de espera mostra o primeiro nome e a sala. O profissional chama só os próprios pacientes.")]
    public const string Chamar = "Recepcao.Chamar";

    /// <summary>Abrir o painel de chamada da TV da sala de espera (só leitura).</summary>
    [Permissao("Painel de chamada", "ver o painel", PerfisDePartida = Balcao | PerfilDePartida.PainelDeChamada,
        Descricao = "Abrir o painel da TV da sala de espera: só o primeiro nome com a inicial do sobrenome e a sala de cada chamada. Nada mais.")]
    public const string VerPainel = "Recepcao.VerPainel";

    /// <summary>Mesclar dois cadastros da mesma pessoa (passa agendamentos, carteirinhas, títulos e guias para o que fica).</summary>
    [Permissao("Pacientes", "mesclar cadastros duplicados", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Juntar dois cadastros da mesma pessoa: agendamentos, carteirinhas, títulos e guias passam para o que fica, com trilha. O outro fica desativado.")]
    public const string MesclarPacientes = "Recepcao.MesclarPacientes";
    /// <summary>Receber o particular no balcão (o valor da tabela já vem preenchido) e ver os próprios recebimentos de hoje.</summary>
    [Permissao("Caixa do balcão", "receber o particular", PerfisDePartida = Balcao,
        Descricao = "Receber o atendimento particular no balcão (dinheiro, PIX, cartão, dividido), emitir o comprovante e ver só os próprios recebimentos de hoje.")]
    public const string ReceberNoBalcao = "Recepcao.ReceberNoBalcao";

    /// <summary>Abrir o próprio caixa do balcão (troco inicial) e fechá-lo com a contagem cega.</summary>
    [Permissao("Caixa do balcão", "abrir e fechar o caixa", PerfisDePartida = Balcao,
        Descricao = "Abrir o próprio caixa do balcão com o troco e fechá-lo contando às cegas, forma a forma (a diferença vai para o financeiro).")]
    public const string AbrirFecharCaixaDoBalcao = "Recepcao.AbrirFecharCaixaDoBalcao";

    /// <summary>Dar desconto no balcão, com motivo. Sem ela, o campo de desconto nem aparece.</summary>
    [Permissao("Caixa do balcão", "dar desconto", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Dar desconto no recebimento do balcão, com o motivo (fica no comprovante e na trilha).")]
    public const string DarDesconto = "Recepcao.DarDesconto";

    /// <summary>Cobrar um valor diferente da tabela do particular (ou cobrar o que a tabela não tem), com motivo.</summary>
    [Permissao("Caixa do balcão", "cobrar fora da tabela", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Cobrar no balcão um valor diferente da tabela do particular, ou um atendimento que a tabela não tem, com o motivo.")]
    public const string CobrarForaDaTabela = "Recepcao.CobrarForaDaTabela";

    /// <summary>
    /// v111 (dono, 04/12/2026): as correções que antes pediam o servidor. v114 (dono, 05/12/2026; proposta do Design): separada nas
    /// quatro abaixo, que herdam dela (quem a tinha recebe as quatro na partida; quem a tinha retirada fica com as quatro retiradas).
    /// Fica declarada porque é a origem da herança; sozinha não libera mais nada.
    /// </summary>
    [Permissao("Recepção do dia", "corrigir atendimento (antiga)", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Substituída pelas quatro correções separadas (situação, atendido fora do sistema, desfazer o atendido e trocar a forma). Sozinha, não libera nada.")]
    public const string CorrigirAtendimento = "Recepcao.CorrigirAtendimento";

    /// <summary>v114: desfazer a chegada fora do prazo, a falta de outro dia, o cancelamento e a última remarcação, com motivo.</summary>
    [Permissao("Recepção do dia", "corrigir a situação", PerfisDePartida = PerfilDePartida.Gerente, HerdaDe = CorrigirAtendimento,
        Descricao = "Com motivo: desfazer a chegada registrada fora do prazo, a falta de um dia que passou, o cancelamento e a última remarcação. Nada se apaga: fica na trilha.")]
    public const string CorrigirSituacao = "Recepcao.CorrigirSituacao";

    /// <summary>v114: marcar atendido o que foi feito fora do sistema, um horário ou o dia do profissional (cria as guias).</summary>
    [Permissao("Recepção do dia", "marcar atendido fora do sistema", PerfisDePartida = PerfilDePartida.Gerente, HerdaDe = CorrigirAtendimento,
        Descricao = "Com motivo: marcar como atendido o que foi feito no papel ou em outro sistema, um horário ou o dia inteiro do profissional. Gasta a sessão do pacote, abre o retorno e cria a guia do convênio.")]
    public const string MarcarAtendidoForaDoSistema = "Recepcao.MarcarAtendidoForaDoSistema";

    /// <summary>v114: desfazer o atendido marcado por engano (devolve a sessão do pacote e tira o retorno).</summary>
    [Permissao("Recepção do dia", "desfazer o atendido", PerfisDePartida = PerfilDePartida.Gerente, HerdaDe = CorrigirAtendimento,
        Descricao = "Com motivo: desfazer o atendido marcado por engano, enquanto o profissional não finalizou e não há guia criada. A sessão do pacote volta e o retorno sai.")]
    public const string DesfazerAtendido = "Recepcao.DesfazerAtendido";

    /// <summary>
    /// v114: a troca de convênio ou particular pela correção do gerente (o caminho antigo do contrato). A ação do dia a dia, "Trocar
    /// particular ou convênio" na linha, continua com Recepcao.Agendar.
    /// </summary>
    [Permissao("Recepção do dia", "trocar a forma pela correção", PerfisDePartida = PerfilDePartida.Gerente, HerdaDe = CorrigirAtendimento,
        Descricao = "Com motivo: trocar convênio ou particular pela correção do gerente; mexe na conta do atendimento. A troca do dia a dia, na linha, é da recepção que agenda.")]
    public const string TrocarFormaDoAtendimento = "Recepcao.TrocarFormaDoAtendimento";

    /// <summary>
    /// v118 (A1): corrigir no lugar o horário de HOJE lançado com o profissional ou o paciente errado, com motivo. O registro clínico
    /// acompanha o horário; o dinheiro é do Financeiro. Quem marca é quem erra e quem corrige no mesmo dia.
    /// </summary>
    [Permissao("Recepção do dia", "corrigir profissional ou paciente", PerfisDePartida = Balcao, HerdaDe = Agendar,
        Descricao = "Com motivo, no mesmo dia: corrigir o profissional ou o paciente de um horário lançado errado. Evolução, documentos e anexos acompanham o horário; fica na trilha.")]
    public const string CorrigirProfissionalOuPaciente = "Recepcao.CorrigirProfissionalOuPaciente";

    /// <summary>
    /// v100 (cliente, 01/12/2026): mudar só o valor de um atendimento já marcado, com motivo (desconto, cortesia, erro de cadastro).
    /// v117 (dono, 07/12/2026): a recepcionista não muda valor; é do Gerente e do Master, como o desconto e o valor fora da tabela. Quem já
    /// tinha na instalação continua: o dono ajusta na tela de Acessos.
    /// </summary>
    [Permissao("Caixa do balcão", "ajustar o valor do atendimento", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Mudar o valor de um atendimento já marcado (desconto, cortesia, erro de cadastro), com o motivo na trilha.")]
    public const string AjustarValorDoAtendimento = "Recepcao.AjustarValorDoAtendimento";

    // ───────────── A mesa da secretária (docs/decisoes/recepcao-mesa-da-secretaria.md) ─────────────

    /// <summary>Registrar a chegada, a pausa e a saída do profissional no dia.</summary>
    [Permissao("Mesa da secretária", "registrar a presença do profissional", PerfisDePartida = Balcao,
        Descricao = "Registrar quando o profissional chegou, saiu para a pausa, voltou e foi embora. O registro errado se corrige com outro; a trilha guarda os dois.")]
    public const string RegistrarPresencaDoProfissional = "Recepcao.RegistrarPresencaDoProfissional";

    /// <summary>Registrar o imprevisto do profissional (atraso, não vem, sai antes), avisar os pacientes e manter o horário.</summary>
    [Permissao("Mesa da secretária", "registrar imprevisto do profissional", PerfisDePartida = Balcao,
        Descricao = "Registrar que o profissional vai atrasar, não vem ou precisa sair mais cedo; ver os pacientes afetados, registrar o aviso a cada um e manter o horário.")]
    public const string RegistrarImprevisto = "Recepcao.RegistrarImprevisto";

    /// <summary>Remarcar e cancelar em lote os pacientes afetados por um imprevisto (mexe em muitos pacientes de uma vez).</summary>
    [Permissao("Mesa da secretária", "remarcar e cancelar em lote", PerfisDePartida = Balcao,
        Descricao = "Remarcar ou cancelar de uma vez os pacientes afetados por um imprevisto do profissional, depois de conferir a proposta. Grava todos ou nenhum, com a trilha.")]
    public const string ResolverEmLote = "Recepcao.ResolverEmLote";
}

/// <summary>
/// A permissão financeira da tabela do particular (não é da recepção: nasce com o Financeiro e o Gerente; o Master tem todas).
/// </summary>
public static class PermissoesDoParticular
{
    /// <summary>Cadastrar a tabela de preços do particular e as contas do balcão (permissão financeira).</summary>
    [Permissao("Tabela do particular", "cadastrar preços e contas do balcão", PerfisDePartida = PerfilDePartida.Financeiro | PerfilDePartida.Gerente,
        Descricao = "Cadastrar os preços do particular (com vigência) e definir em que conta entram o PIX e o cartão recebidos no balcão.")]
    public const string ConfigurarTabelaDoParticular = "Particular.ConfigurarTabela";
}
