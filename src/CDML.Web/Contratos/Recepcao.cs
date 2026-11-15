using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Contratos;

// A recepção na tela. As formas de leitura são as do motor (CDML.Aplicacao.Recepcao): nenhuma traz valor, preço, saldo ou
// guia com valor (decisão do dono, 15/11/2026). As ações devolvem ResultadoDaAcao: recusado = nada gravado, com a frase junto
// do campo. A regra mora no motor (RegrasDaAgenda, Agendamento, ServicoDoAtendimento); a ligação só traduz.

/// <summary>Pacientes: busca, ficha, cadastro e carteirinhas.</summary>
public interface IPacientesNaTela
{
    Task<IReadOnlyList<PacienteNaLista>> BuscarAsync(string? texto, CancellationToken ct = default);

    Task<FichaDoPaciente?> ObterAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ConvenioDaRecepcao>> ConveniosAsync(CancellationToken ct = default);

    /// <summary>
    /// Cadastra (sem Id) ou altera. Campos da tela: Nome, NomeSocial, Nascimento, Cpf, Telefone, TelefoneSecundario, Email,
    /// Endereco, Consentimento, Responsavel, ResponsavelCpf, ResponsavelTelefone, Observacao; "Homonimo" é o aviso de cadastro
    /// repetido (a tela oferece "é outra pessoa"). No cadastro, o Id do paciente volta em <see cref="ResultadoDaAcao.Id"/>.
    /// </summary>
    Task<ResultadoDaAcao> SalvarAsync(Guid? pacienteId, DadosDoPaciente dados, CancellationToken ct = default);

    /// <summary>Campos: Convenio, Numero, Validade.</summary>
    Task<ResultadoDaAcao> IncluirCarteirinhaAsync(Guid pacienteId, Guid? convenioId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<ResultadoDaAcao> AlterarCarteirinhaAsync(Guid carteirinhaId, string? numero, DateOnly? validade, CancellationToken ct = default);

    Task<ResultadoDaAcao> DesativarCarteirinhaAsync(Guid carteirinhaId, CancellationToken ct = default);
}

/// <summary>A declaração emitida (ou a recusa, com nada gravado).</summary>
public sealed record DeclaracaoNaTela(ResultadoDaAcao Resultado, DeclaracaoDeComparecimento? Declaracao);

/// <summary>A agenda, a recepção do dia, a "Minha agenda" e os atendimentos sem guia (para o faturamento).</summary>
public interface IAgendaNaTela
{
    Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default);

    Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default);

    Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default);

    Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default);

    Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default);

    Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default);

    Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default);

    Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default);

    Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default);

    /// <summary>Campos: Duracao, Turnos, Procedimento, Usuario.</summary>
    Task<ResultadoDaAcao> DefinirGradeAsync(DadosDaGrade dados, CancellationToken ct = default);

    /// <summary>Campos: Profissional, De, Ate, HoraAte, Motivo.</summary>
    Task<ResultadoDaAcao> BloquearAsync(DadosDoBloqueio dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemoverBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Campos: Paciente, Profissional, Data, Inicio, Tipo, Convenio, Procedimento, Observacao. A mensagem do feito traz o aviso da carteirinha.</summary>
    Task<ResultadoDaAcao> MarcarAsync(DadosDoAgendamento dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> RemarcarAsync(Guid agendamentoId, DateOnly? data, TimeOnly? inicio, bool encaixe, CancellationToken ct = default);

    Task<ResultadoDaAcao> ConfirmarAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Campos: Telefone, Carteirinha, Validade.</summary>
    Task<ResultadoDaAcao> RegistrarChegadaAsync(Guid agendamentoId, ConferenciaDaChegada conferencia, CancellationToken ct = default);

    Task<ResultadoDaAcao> IniciarAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>A mensagem diz se a guia foi ao faturamento ou ficou pendente. Nunca valor.</summary>
    Task<ResultadoDaAcao> MarcarAtendidoAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarFaltaAsync(Guid agendamentoId, CancellationToken ct = default);

    Task<DeclaracaoNaTela> EmitirDeclaracaoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Faturamento: cria de novo o rascunho da guia pendente.</summary>
    Task<ResultadoDaAcao> CriarGuiaPendenteAsync(Guid agendamentoId, CancellationToken ct = default);
}
