using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

// ───────────────────────────── Consultório v8: atendimento e agenda do médico ─────────────────────────────
//
// Procedimentos com valor, retorno em N dias, sinais vitais ao longo do tempo (com a glicemia), a agenda do próprio médico
// (bloqueios e ausências, que a recepção vê) e o resumo do dia. As regras moram no domínio (ProcedimentoNoAtendimento,
// RegrasDosProcedimentos, RegrasDosSinais, RetornoDevido, BloqueioDaAgenda, ImprevistoDoProfissional) e nos serviços desta
// pasta. LGPD: sinais vitais e glicemia são do prontuário (só o profissional ligado lê); procedimento é cobrança (o balcão vê
// a descrição e o valor, nunca a evolução).

/// <summary>Um procedimento da tabela do particular que o profissional pode marcar hoje.</summary>
public sealed record ProcedimentoDaTabela(Guid PrecoId, string Codigo, string Descricao, decimal Valor);

/// <summary>Um procedimento marcado no atendimento.</summary>
public sealed record ProcedimentoMarcado(Guid Id, string? Codigo, string Descricao, int Quantidade, decimal ValorUnitario, decimal Valor, string MarcadoPor, DateTimeOffset MarcadoEm);

/// <summary>
/// A conta do atendimento como vai ao balcão: a consulta da tabela, os procedimentos e o total. <paramref name="Consulta"/> nulo:
/// a tabela não tem preço para a consulta (o balcão informa). <paramref name="Particular"/> falso: convênio, nada vai ao balcão.
/// </summary>
public sealed record ContaDoAtendimento(bool Particular, decimal? Consulta, string? DescricaoDaConsulta, IReadOnlyList<ProcedimentoMarcado> Procedimentos, decimal? Total, bool Finalizado);

/// <summary>"Retorno em N dias": o pedido do profissional que vira retorno devido para a recepção agendar.</summary>
public sealed record RetornoInformado(int? EmDias, string? Orientacao);

/// <summary>O retorno já pedido neste atendimento (para a tela não pedir duas vezes).</summary>
public sealed record RetornoPedido(Guid Id, int EmDias, DateOnly APartirDe, DateOnly Prazo, string? Orientacao);

/// <summary>Uma medida ao longo do tempo (um ponto do gráfico). <paramref name="Valor2"/>: a diastólica, na pressão.</summary>
public sealed record PontoDeSinal(DateTimeOffset Em, decimal Valor, decimal? Valor2 = null, string? Nota = null);

/// <summary>
/// Os sinais vitais do paciente ao longo do tempo, do mais antigo ao mais novo, dos atendimentos de todos os profissionais
/// (prontuário). Nulo para quem não lê o prontuário.
/// </summary>
public sealed record SinaisNoTempo(
    Guid PacienteId,
    IReadOnlyList<PontoDeSinal> Peso,
    IReadOnlyList<PontoDeSinal> Imc,
    IReadOnlyList<PontoDeSinal> Pressao,
    IReadOnlyList<PontoDeSinal> Glicemia)
{
    public bool Vazio => Peso.Count == 0 && Imc.Count == 0 && Pressao.Count == 0 && Glicemia.Count == 0;
}

/// <summary>Os atos e as leituras do atendimento v8. Toda falha volta em <see cref="Resultado"/>, com a frase e o campo.</summary>
public interface IServicoDoAtendimentoV8
{
    /// <summary>Os procedimentos que o profissional logado pode marcar hoje, pela tabela do atendimento (a do convênio sem ANS do horário; sem atendimento, a do particular).</summary>
    Task<IReadOnlyList<ProcedimentoDaTabela>> ProcedimentosDaTabelaAsync(Guid? atendimentoId = null, CancellationToken ct = default);

    /// <summary>A conta do atendimento (consulta + procedimentos), a mesma que o balcão vai propor. Nulo para quem não atende.</summary>
    Task<ContaDoAtendimento?> ContaAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Marca um procedimento feito (atendimento particular aberto). Campos: procedimento, quantidade.</summary>
    Task<Resultado<Guid>> MarcarProcedimentoAsync(Guid atendimentoId, Guid precoId, int quantidade, CancellationToken ct = default);

    /// <summary>Tira o procedimento marcado errado (atendimento aberto). Fica guardado como removido.</summary>
    Task<Resultado> RemoverProcedimentoAsync(Guid atendimentoId, Guid procedimentoId, CancellationToken ct = default);

    /// <summary>Pede o retorno em N dias: vira retorno devido na lista da recepção. Um por atendimento. Campos: dias, orientacao.</summary>
    Task<Resultado<Guid>> PedirRetornoAsync(Guid atendimentoId, RetornoInformado retorno, CancellationToken ct = default);

    /// <summary>O retorno já pedido neste atendimento; nulo se ainda não.</summary>
    Task<RetornoPedido?> RetornoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Registra a glicemia capilar (mg/dL) no atendimento aberto. Campo: glicemia.</summary>
    Task<Resultado<Guid>> RegistrarGlicemiaAsync(Guid atendimentoId, int? valor, bool jejum, CancellationToken ct = default);

    /// <summary>Peso, IMC, pressão e glicemia ao longo do tempo. Nulo para quem não lê o prontuário.</summary>
    Task<SinaisNoTempo?> SinaisNoTempoAsync(Guid pacienteId, CancellationToken ct = default);
}

// ───────────── A agenda do próprio médico ─────────────

/// <summary>Um bloqueio da agenda do profissional logado (os da clínica toda também aparecem, sem poder tirar).</summary>
public sealed record BloqueioNaMinhaAgenda(Guid Id, DateOnly De, DateOnly Ate, TimeOnly? HoraDe, TimeOnly? HoraAte, string Motivo, bool DaClinica, string CriadoPor, DateTimeOffset CriadoEm);

public sealed record BloqueioInformado(DateOnly? De, DateOnly? Ate, TimeOnly? HoraDe, TimeOnly? HoraAte, string? Motivo);

/// <summary>A ausência avisada pelo próprio médico: não vem no dia, ou sai mais cedo. A recepção recebe o aviso com os pacientes afetados.</summary>
public sealed record AusenciaInformada(DateOnly? Data, TipoDeImprevisto? Tipo, TimeOnly? SaiAs, string? Motivo);

/// <summary>Uma ausência avisada (o imprevisto que a recepção vê), com quantos pacientes ela alcança e quantos ainda esperam decisão.</summary>
public sealed record AusenciaNaMinhaAgenda(Guid Id, DateOnly Data, string Descricao, string? Motivo, int Afetados, int Pendentes, bool Aberta, string RegistradoPor, DateTimeOffset RegistradoEm);

/// <summary>Quem a ausência alcançaria (nada gravado), para o médico ver antes de avisar.</summary>
public sealed record PrevisaoDaAusencia(string Descricao, IReadOnlyList<PacienteDaAusencia> Pacientes);

public sealed record PacienteDaAusencia(Guid AgendamentoId, string Paciente, TimeOnly Horario);

/// <summary>
/// O resumo do dia do profissional ao fechar: quantos atendeu, quantos faltaram, quantos ainda estão por atender e os documentos
/// emitidos (receitas, atestados, pedidos de exame), mais os procedimentos e os retornos pedidos.
/// </summary>
public sealed record ResumoDoDia(
    DateOnly Data,
    int Agendados,
    int Atendidos,
    int Faltas,
    int Cancelados,
    int PorAtender,
    int Receitas,
    int Atestados,
    int PedidosDeExame,
    int Procedimentos,
    int RetornosPedidos)
{
    public int Documentos => Receitas + Atestados + PedidosDeExame;
}

public interface IAgendaDoMedico
{
    /// <summary>Os bloqueios ativos de hoje em diante (os do médico e os da clínica toda).</summary>
    Task<IReadOnlyList<BloqueioNaMinhaAgenda>> BloqueiosAsync(CancellationToken ct = default);

    /// <summary>Fecha um horário ou dias da própria agenda. Campos: de, ate, horaDe, horaAte, motivo.</summary>
    Task<Resultado<Guid>> BloquearAsync(BloqueioInformado bloqueio, CancellationToken ct = default);

    /// <summary>Tira um bloqueio da própria agenda (o da clínica toda, não). Fica guardado como removido.</summary>
    Task<Resultado> TirarBloqueioAsync(Guid bloqueioId, CancellationToken ct = default);

    /// <summary>Quem a ausência alcançaria (nada gravado). Campos: data, tipo, saiAs.</summary>
    Task<Resultado<PrevisaoDaAusencia>> PreverAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default);

    /// <summary>
    /// Avisa a ausência: registra o imprevisto (a recepção vê os afetados na Mesa para avisar e decidir) e fecha a agenda no
    /// período, num salvamento só. Campos: data, tipo, saiAs, motivo.
    /// </summary>
    Task<Resultado<Guid>> AvisarAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default);

    /// <summary>As ausências avisadas de hoje em diante (do médico logado).</summary>
    Task<IReadOnlyList<AusenciaNaMinhaAgenda>> AusenciasAsync(CancellationToken ct = default);

    /// <summary>O resumo do dia do profissional logado (hoje, se a data for nula). Recusa sem profissional ligado.</summary>
    Task<Resultado<ResumoDoDia>> ResumoDoDiaAsync(DateOnly? data = null, CancellationToken ct = default);
}
