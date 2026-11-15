using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// Nenhum contrato da recepção traz valor, preço, saldo ou guia com valor (decisão do dono, 15/11/2026).

// ═════════════ Pacientes ═════════════

/// <summary>
/// O formulário do paciente. Nome, CPF, telefone, e-mail, endereço e consentimento vão para a contraparte (a mesma pessoa do
/// faturamento e do financeiro); o resto, para a ficha da recepção. <paramref name="ConfirmarHomonimo"/>: a recepção viu o aviso
/// de possível cadastro repetido (mesmo nome e nascimento) e confirma que é outra pessoa.
/// </summary>
public sealed record DadosDoPaciente(
    string Nome,
    string? NomeSocial,
    DateOnly? DataDeNascimento,
    string? Cpf,
    SexoDoPaciente Sexo,
    string? Telefone,
    string? TelefoneSecundario,
    string? Email,
    string? Endereco,
    bool ConsenteWhatsApp,
    bool ConsenteSms,
    bool ConsenteEmail,
    string? OrigemDoConsentimento,
    string? ResponsavelNome,
    string? ResponsavelParentesco,
    string? ResponsavelTelefone,
    string? ResponsavelCpf,
    string? ObservacaoAdministrativa,
    bool ConfirmarHomonimo = false);

/// <summary>Uma linha da busca de pacientes. <paramref name="Nome"/> é o nome para chamar (o social, quando há).</summary>
public sealed record PacienteNaLista(Guid PacienteId, string Nome, string NomeCivil, DateOnly? DataDeNascimento, string? Cpf, string? Telefone,
    string? Convenios, DateOnly? ProximoAgendamento, bool FichaIncompleta);

public sealed record CarteirinhaNaFicha(Guid CarteirinhaId, Guid ConvenioId, string Convenio, string Numero, DateOnly? Validade, bool Vencida, bool Ativa);

public sealed record AgendamentoNaFicha(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, TipoDeAgendamento Tipo, SituacaoDoAgendamento Situacao);

/// <summary>A ficha inteira, para a tela preencher o formulário (regra de UX 3) e mostrar as carteirinhas e os próximos horários.</summary>
public sealed record FichaDoPaciente(
    Guid PacienteId,
    DadosDoPaciente Dados,
    string? CpfFormatado,
    int? Idade,
    bool MenorDeIdade,
    DateTimeOffset? ConsentimentoRegistradoEm,
    string? ConsentimentoRegistradoPor,
    IReadOnlyList<CarteirinhaNaFicha> Carteirinhas,
    IReadOnlyList<AgendamentoNaFicha> Agendamentos,
    string CadastradoPor,
    DateTimeOffset CadastradoEm);

/// <summary>Um paciente que pode ser o mesmo (mesmo nome e nascimento, ou mesmo CPF).</summary>
public sealed record PossivelRepeticao(Guid PacienteId, string Nome, DateOnly? DataDeNascimento);

/// <summary>Um convênio que atende pela clínica (só o nome: a recepção não vê preço nem tabela).</summary>
public sealed record ConvenioDaRecepcao(Guid ConvenioId, string Nome);

public interface IServicoDePacientes
{
    /// <summary>
    /// Busca rápida (Recepcao.Ver): nome ou nome social (parte), CPF, data de nascimento (dd/mm/aaaa), telefone (os números)
    /// ou carteirinha. Sem texto: os últimos cadastrados.
    /// </summary>
    Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, int limite = 50, CancellationToken ct = default);

    Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Quem já está cadastrado com o mesmo nome e nascimento (para avisar antes de gravar).</summary>
    Task<IReadOnlyList<PossivelRepeticao>> PossiveisRepeticoesAsync(string? nome, DateOnly? nascimento, Guid? ignorar = null, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.CadastrarPaciente. CPF repetido recusa (campo cpf). Mesmo nome e nascimento recusa com campo "homonimo" até a
    /// recepção confirmar (<see cref="DadosDoPaciente.ConfirmarHomonimo"/>): avisa, não impede.
    /// </summary>
    Task<Resultado<Guid>> CadastrarAsync(DadosDoPaciente dados, CancellationToken ct = default);

    Task<Resultado> AlterarAsync(Guid pacienteId, DadosDoPaciente dados, CancellationToken ct = default);

    /// <summary>Recepcao.CadastrarPaciente. A carteirinha é a mesma do faturamento (CarteirinhasDosPacientes).</summary>
    Task<Resultado<Guid>> IncluirCarteirinhaAsync(Guid pacienteId, Guid convenioId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<Resultado> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default);

    /// <summary>Carteirinha trocada se desativa; não se apaga.</summary>
    Task<Resultado> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default);

    /// <summary>Os convênios ativos (nome), para o cadastro e a agenda.</summary>
    Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default);
}

// ═════════════ Agenda ═════════════

public sealed record TurnoInformado(DayOfWeek Dia, TimeOnly Inicio, TimeOnly Fim, TimeOnly? PausaDe = null, TimeOnly? PausaAte = null);

/// <summary>A grade de um profissional. <paramref name="UsuarioId"/>: o usuário do sistema que é este profissional (opcional).</summary>
public sealed record DadosDaGrade(Guid ProfissionalId, int DuracaoEmMinutos, IReadOnlyList<TurnoInformado> Turnos, string? ProcedimentoDaConsulta, Guid? UsuarioId);

/// <summary>O profissional como a agenda o mostra. <paramref name="Configurada"/>: já tem grade.</summary>
public sealed record ProfissionalNaAgenda(Guid ProfissionalId, string Nome, string? Especialidade, bool Configurada, int DuracaoEmMinutos,
    IReadOnlyList<TurnoInformado> Turnos, string? ProcedimentoDaConsulta, Guid? UsuarioId, string? Usuario);

/// <summary>Um usuário ativo do sistema, para ligar ao profissional.</summary>
public sealed record UsuarioParaLigar(Guid UsuarioId, string Nome, string? Profissional);

public sealed record DadosDoBloqueio(Guid? ProfissionalId, DateOnly? De, DateOnly? Ate, TimeOnly? HoraDe, TimeOnly? HoraAte, string? Motivo);

/// <param name="Feriado">Vem do calendário da clínica (não se remove aqui).</param>
public sealed record BloqueioNaAgenda(Guid? BloqueioId, Guid? ProfissionalId, string Alcance, DateOnly De, DateOnly Ate, TimeOnly? HoraDe, TimeOnly? HoraAte,
    string Motivo, bool Feriado, string? CriadoPor);

/// <summary>
/// Marcar um horário. <paramref name="DuracaoEmMinutos"/> nula: a do tipo de atendimento ou, sem tipo, a da agenda do
/// profissional. <paramref name="TipoDeAtendimentoId"/>: o tipo do cadastro (a natureza, a duração e o código vêm dele).
/// </summary>
public sealed record DadosDoAgendamento(Guid PacienteId, Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, TipoDeAgendamento Tipo, Guid? ConvenioId,
    bool Encaixe = false, int? DuracaoEmMinutos = null, string? CodigoDoProcedimento = null, string? Observacao = null, Guid? TipoDeAtendimentoId = null);

/// <summary>O que a marcação devolve: o Id e os avisos que não impedem (carteirinha vencida ou ausente).</summary>
public sealed record AgendamentoMarcado(Guid AgendamentoId, IReadOnlyList<string> Avisos);

/// <summary>
/// Um agendamento como as telas da recepção o mostram: quem, com quem, quando, o caminho no dia e o que a recepção vê do
/// faturamento ("guia enviada" ou "guia pendente"): nunca valor.
/// </summary>
public sealed record AgendamentoNaTela(
    Guid AgendamentoId,
    Guid PacienteId,
    string Paciente,
    string? Telefone,
    Guid ProfissionalId,
    string Profissional,
    DateOnly Data,
    TimeOnly Inicio,
    TimeOnly Fim,
    TipoDeAgendamento Tipo,
    Guid? ConvenioId,
    string? Convenio,
    bool Encaixe,
    SituacaoDoAgendamento Situacao,
    DateTimeOffset? ConfirmadoEm,
    DateTimeOffset? ChegouEm,
    DateTimeOffset? AtendimentoIniciadoEm,
    DateTimeOffset? AtendidoEm,
    GuiaDoAtendimento Guia,
    string? MotivoDaGuiaPendente,
    string? MotivoDoCancelamento,
    string? CanceladoPor,
    string? AvisoDeCarteirinha,
    string? Observacao,
    int Remarcacoes)
{
    public int Passos => Agendamento.Passos(Situacao);

    /// <summary>Ainda não chegou (agendado ou confirmado): é o que se confirma, remarca ou cancela.</summary>
    public bool Aberto => Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;
}

/// <summary>Um horário da coluna do profissional no dia: livre, bloqueado ou com um (ou mais, no encaixe) agendamento.</summary>
public sealed record HorarioDoDia(TimeOnly Inicio, TimeOnly Fim, bool Livre, string? Bloqueio, IReadOnlyList<AgendamentoNaTela> Agendamentos);

/// <param name="Bloqueio">O motivo, quando o dia inteiro está bloqueado (ou é feriado).</param>
public sealed record ColunaDoProfissional(Guid ProfissionalId, string Nome, string? Especialidade, bool TemGrade, bool AtendeNoDia, string? Bloqueio,
    int Livres, IReadOnlyList<HorarioDoDia> Horarios);

public sealed record DiaDaAgenda(DateOnly Data, string? Feriado, IReadOnlyList<ColunaDoProfissional> Profissionais);

public sealed record DiaNaSemana(DateOnly Data, bool Atende, string? Bloqueio, int Livres, IReadOnlyList<AgendamentoNaTela> Agendamentos);

public sealed record SemanaDaAgenda(DateOnly Inicio, Guid ProfissionalId, string Profissional, IReadOnlyList<DiaNaSemana> Dias);

/// <summary>Os números do topo da recepção do dia.</summary>
/// <param name="Agendados">Os do dia que não foram cancelados.</param>
/// <param name="Chegaram">Chegou, em atendimento ou atendido.</param>
/// <param name="Aguardando">Chegaram e ainda não entraram.</param>
public sealed record ResumoDoDia(int Agendados, int Chegaram, int Aguardando, int EmAtendimento, int Atendidos, int Faltas, int Cancelados, int AChegar);

public sealed record FilaDoDia(DateOnly Data, ResumoDoDia Resumo, IReadOnlyList<AgendamentoNaTela> Itens);

/// <summary>O que o sistema sabe na chegada, para a recepção conferir (regra de UX 3): telefone e a carteirinha do convênio no dia.</summary>
public sealed record DadosDaChegada(Guid AgendamentoId, string Paciente, string? Telefone, Guid? ConvenioId, string? Convenio, Guid? CarteirinhaId,
    string? NumeroDaCarteirinha, DateOnly? ValidadeDaCarteirinha, string? Aviso);

/// <summary>O que a recepção conferiu. Telefone e carteirinha mudados entram no mesmo salvamento da chegada.</summary>
public sealed record ConferenciaDaChegada(string? Telefone, string? NumeroDaCarteirinha, DateOnly? ValidadeDaCarteirinha);

/// <summary>O que a marcação de atendido devolve: se a guia foi ao faturamento ou ficou pendente (com o motivo). Nunca valor.</summary>
public sealed record AtendimentoConcluido(GuiaDoAtendimento Guia, string? MotivoDaGuiaPendente);

/// <summary>A declaração de comparecimento: sem nenhum dado clínico (nem tipo, nem profissional, nem convênio).</summary>
public sealed record DeclaracaoDeComparecimento(
    string Codigo,
    string Paciente,
    DateOnly? DataDeNascimento,
    DateOnly Data,
    TimeOnly Chegada,
    TimeOnly Saida,
    string Clinica,
    string? Endereco,
    string? Telefone,
    string? Cnpj,
    string EmitidaPor,
    DateTimeOffset EmitidaEm);

/// <summary>A "Minha agenda" do profissional logado. <paramref name="Ligado"/> falso: o usuário não está ligado a nenhum profissional.</summary>
public sealed record MinhaAgenda(bool Ligado, string? Profissional, DateOnly Hoje, DateOnly Inicio, IReadOnlyList<DiaNaSemana> Dias);

/// <summary>Um atendimento de convênio já atendido cuja guia não foi criada: o faturamento resolve.</summary>
public sealed record AtendimentoSemGuia(Guid AgendamentoId, string Paciente, string Profissional, string Convenio, DateOnly Data, TimeOnly Inicio,
    TipoDeAgendamento Tipo, string Motivo, DateTimeOffset? AtendidoEm);

/// <summary>O que pede ação da recepção e do faturamento (regra de UX 6). Cada número só vem para quem tem a permissão.</summary>
/// <param name="Amanha">O próximo dia útil da clínica.</param>
public sealed record AvisosDaRecepcao(DateOnly Amanha, int AmanhaSemConfirmar, int CarteirinhasComProblema, int AtendimentosSemGuia);

public interface IServicoDaAgenda
{
    /// <summary>Recepcao.ConfigurarAgenda. Mudar a grade não mexe no que já foi marcado.</summary>
    Task<Resultado> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default);

    Task<Resultado<Guid>> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default);

    /// <summary>O bloqueio removido fica guardado (quem e quando).</summary>
    Task<Resultado> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Recepcao.Agendar. Recusa no passado, em bloqueio ou feriado, fora da grade e em horário ocupado (exceto encaixe). Carteirinha só avisa.</summary>
    Task<Resultado<AgendamentoMarcado>> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default);

    Task<Resultado<AgendamentoMarcado>> RemarcarAsync(Guid agendamentoId, DateOnly data, TimeOnly inicio, bool encaixe, CancellationToken ct = default);

    Task<Resultado> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Cancela com motivo. Não apaga: guarda quem, quando e por quê.</summary>
    Task<Resultado> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);
}

public interface IServicoDoAtendimento
{
    /// <summary>Recepcao.RegistrarChegada. A chegada e o que a recepção conferiu (telefone, carteirinha) num salvamento só.</summary>
    Task<Resultado> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default);

    Task<Resultado> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Atendido. No convênio, o rascunho da guia nasce no faturamento no MESMO salvamento; se o rascunho não puder ser criado,
    /// o atendimento fica atendido com "guia pendente" e o motivo (nunca some).
    /// </summary>
    Task<Resultado<AtendimentoConcluido>> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<Resultado> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.RegistrarChegada. Só de quem chegou. Registra a emissão na trilha.</summary>
    Task<Resultado<DeclaracaoDeComparecimento>> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Faturamento.Lancar: tenta de novo criar o rascunho da guia do atendimento pendente (depois de o cadastro ser corrigido).</summary>
    Task<Resultado<AtendimentoConcluido>> CriarGuiaPendenteAsync(Guid agendamentoId, CancellationToken ct = default);
}

public interface IConsultasDaRecepcao
{
    /// <summary>Recepcao.Ver. Os profissionais ativos com a grade.</summary>
    Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default);

    /// <summary>Recepcao.ConfigurarAgenda. Os usuários ativos, com o profissional a que já estão ligados.</summary>
    Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O dia de todos os profissionais (ou de um), com os horários livres da grade.</summary>
    Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Sete dias de um profissional, a partir de <paramref name="inicio"/>.</summary>
    Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Os bloqueios ativos e os feriados de um período.</summary>
    Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. Os horários livres da grade de um profissional num dia.</summary>
    Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. A fila do dia, na ordem do horário.</summary>
    Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default);

    Task<AgendamentoNaTela?> AgendamentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.Ver. O que o sistema sabe para a chegada (o telefone e a carteirinha do dia).</summary>
    Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.VerPropriaAgenda. A semana do profissional ligado ao usuário logado; nada de outro profissional.</summary>
    Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default);

    /// <summary>Faturamento.Ver. Os atendimentos de convênio com a guia pendente.</summary>
    Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default);

    /// <summary>O que pede ação, cada parte só para quem tem a permissão (as outras vêm zeradas).</summary>
    Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default);

    /// <summary>
    /// Recepcao.Ver. Os horários que pedem ação da recepção (a porta dos avisos): os do próximo dia útil ainda sem confirmação e,
    /// nos próximos dias, os de convênio com a carteirinha vencida ou ausente na data.
    /// </summary>
    Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default);
}
