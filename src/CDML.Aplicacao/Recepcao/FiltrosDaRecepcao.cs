using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// Os filtros das listas da recepção (decisão em docs/decisoes/filtros.md). Cada um é um registro imutável que a consulta recebe
// e aplica; a tela só traduz o que a pessoa escolheu (e o endereço) para ele. Tudo vazio = sem filtro. A regra de cada
// critério mora aqui, com teste (RegrasDosFiltrosTests), e vale para todas as telas que mostram a mesma coisa.

/// <summary>
/// A situação de um horário como o filtro da agenda a enxerga: a do agendamento e, enquanto o horário está aberto, o pedido do
/// paciente pelo WhatsApp (pediu remarcar, pediu cancelar). Um horário pode estar em duas ao mesmo tempo ("confirmado" e
/// "pediu remarcar"): o filtro aceita se qualquer uma foi escolhida.
/// </summary>
public enum SituacaoNaAgenda
{
    Agendado = 1,
    Confirmado = 2,
    PediuRemarcar = 3,
    PediuCancelar = 4,
    Chegou = 5,
    EmAtendimento = 6,
    Atendido = 7,
    Faltou = 8,
    Cancelado = 9,
}

public static class SituacoesNaAgenda
{
    public static IEnumerable<SituacaoNaAgenda> Do(SituacaoDoAgendamento situacao, RespostaDoPaciente? pedido)
    {
        yield return situacao switch
        {
            SituacaoDoAgendamento.Agendado => SituacaoNaAgenda.Agendado,
            SituacaoDoAgendamento.Confirmado => SituacaoNaAgenda.Confirmado,
            SituacaoDoAgendamento.Chegou => SituacaoNaAgenda.Chegou,
            SituacaoDoAgendamento.EmAtendimento => SituacaoNaAgenda.EmAtendimento,
            SituacaoDoAgendamento.Atendido => SituacaoNaAgenda.Atendido,
            SituacaoDoAgendamento.Faltou => SituacaoNaAgenda.Faltou,
            _ => SituacaoNaAgenda.Cancelado,
        };

        if (situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado)
        {
            if (pedido == RespostaDoPaciente.PediuRemarcar)
            {
                yield return SituacaoNaAgenda.PediuRemarcar;
            }
            else if (pedido == RespostaDoPaciente.PediuCancelar)
            {
                yield return SituacaoNaAgenda.PediuCancelar;
            }
        }
    }

    public static string Rotulo(SituacaoNaAgenda s) => s switch
    {
        SituacaoNaAgenda.Agendado => "Agendado",
        SituacaoNaAgenda.Confirmado => "Confirmado",
        SituacaoNaAgenda.PediuRemarcar => "Pediu para remarcar",
        SituacaoNaAgenda.PediuCancelar => "Pediu para cancelar",
        SituacaoNaAgenda.Chegou => "Chegou",
        SituacaoNaAgenda.EmAtendimento => "Em atendimento",
        SituacaoNaAgenda.Atendido => "Atendido",
        SituacaoNaAgenda.Faltou => "Faltou",
        _ => "Cancelado",
    };
}

/// <summary>
/// O filtro dos horários: a agenda (dia, semana, o que pede ação) e a recepção do dia. Profissional e especialidade escolhem as
/// colunas; o resto escolhe os horários. Particular é o horário sem convênio. "Primeira vez": o paciente não tem atendimento
/// (atendido) antes do dia do horário. "Só prioridade": a fila legal (idoso, gestante…).
/// </summary>
public sealed record FiltroDaAgenda
{
    public static FiltroDaAgenda Nenhum { get; } = new();

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public string? Especialidade { get; init; }

    /// <summary>Os tipos de atendimento (procedimento) do cadastro da agenda.</summary>
    public IReadOnlyCollection<Guid> Tipos { get; init; } = [];

    public EscolhaDeConvenio Convenio { get; init; } = EscolhaDeConvenio.Todos;

    public IReadOnlyCollection<SituacaoNaAgenda> Situacoes { get; init; } = [];

    public bool SoEncaixes { get; init; }

    public bool SoPrimeiraVez { get; init; }

    public bool SoPrioridade { get; init; }

    /// <summary>Parte do nome do paciente.</summary>
    public string? Paciente { get; init; }

    public bool FiltraColunas => Profissionais.Count > 0 || !string.IsNullOrWhiteSpace(Especialidade);

    public bool FiltraHorarios => Tipos.Count > 0 || Convenio.Ativa || Situacoes.Count > 0 || SoEncaixes || SoPrimeiraVez || SoPrioridade
        || TextoDaBusca.Termo(Paciente) is not null;

    public bool Ativo => FiltraColunas || FiltraHorarios;

    public bool AceitaProfissional(Guid profissionalId, string? especialidade) =>
        Escolha.Aceita(Profissionais, profissionalId)
        && (string.IsNullOrWhiteSpace(Especialidade) || string.Equals(especialidade, Especialidade.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// O horário passa? <paramref name="tipoId"/>: o tipo de atendimento do horário; <paramref name="pedido"/>: o pedido aberto do
    /// paciente; <paramref name="primeiraVez"/>: o paciente não tem atendimento antes deste dia.
    /// </summary>
    public bool AceitaHorario(AgendamentoNaTela a, Guid? tipoId = null, RespostaDoPaciente? pedido = null, bool primeiraVez = false)
    {
        ArgumentNullException.ThrowIfNull(a);
        return Escolha.Aceita(Profissionais, a.ProfissionalId)
            && (Tipos.Count == 0 || (tipoId is { } t && Tipos.Contains(t)))
            && Convenio.Aceita(a.ConvenioId)
            && Escolha.AceitaAlgum(Situacoes, SituacoesNaAgenda.Do(a.Situacao, pedido))
            && (!SoEncaixes || a.Encaixe)
            && (!SoPrimeiraVez || primeiraVez)
            && (!SoPrioridade || a.Prioridade != NivelDePrioridade.Comum)
            && TextoDaBusca.Contem(Paciente, a.Paciente);
    }

    public bool Aceita(BlocoNaGrade b)
    {
        ArgumentNullException.ThrowIfNull(b);
        return AceitaHorario(b.Agendamento, b.TipoDeAtendimentoId, b.PedidoDoPaciente, b.PrimeiraVez);
    }
}

/// <summary>O filtro da lista de espera. Um pedido "qualquer profissional da especialidade" passa no filtro de um profissional dessa especialidade.</summary>
public sealed record FiltroDaEspera
{
    public static FiltroDaEspera Nenhum { get; } = new();

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public string? Especialidade { get; init; }

    public IReadOnlyCollection<Guid> Tipos { get; init; } = [];

    public EscolhaDeConvenio Convenio { get; init; } = EscolhaDeConvenio.Todos;

    public IReadOnlyCollection<PrioridadeDaEspera> Prioridades { get; init; } = [];

    public string? Paciente { get; init; }

    public bool Ativo => Profissionais.Count > 0 || !string.IsNullOrWhiteSpace(Especialidade) || Tipos.Count > 0 || Convenio.Ativa || Prioridades.Count > 0
        || TextoDaBusca.Termo(Paciente) is not null;

    /// <param name="especialidadeDo">A especialidade de cada profissional (para o pedido sem profissional).</param>
    public bool Aceita(EsperaNaTela e, Func<Guid, string?> especialidadeDo)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArgumentNullException.ThrowIfNull(especialidadeDo);
        var esp = string.IsNullOrWhiteSpace(Especialidade) ? null : Especialidade.Trim();
        var especialidadeDoPedido = e.Especialidade ?? (e.ProfissionalId is { } pid ? especialidadeDo(pid) : null);
        var profissionalOk = Profissionais.Count == 0
            || (e.ProfissionalId is { } p ? Profissionais.Contains(p)
                : e.Especialidade is not null && Profissionais.Any(x => string.Equals(especialidadeDo(x), e.Especialidade, StringComparison.OrdinalIgnoreCase)));
        return profissionalOk
            && (esp is null || string.Equals(especialidadeDoPedido, esp, StringComparison.OrdinalIgnoreCase))
            && (Tipos.Count == 0 || (e.TipoDeAtendimentoId is { } t && Tipos.Contains(t)))
            && Convenio.Aceita(e.ConvenioId)
            && Escolha.Aceita(Prioridades, e.Prioridade)
            && TextoDaBusca.Contem(Paciente, e.Paciente);
    }
}

/// <summary>O filtro das confirmações do dia: em que pé está (o grupo da confirmação), o profissional, o convênio e o tipo de atendimento.</summary>
public sealed record FiltroDasConfirmacoes
{
    public static FiltroDasConfirmacoes Nenhum { get; } = new();

    public IReadOnlyCollection<GrupoDaConfirmacao> Grupos { get; init; } = [];

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public EscolhaDeConvenio Convenio { get; init; } = EscolhaDeConvenio.Todos;

    public IReadOnlyCollection<Guid> Tipos { get; init; } = [];

    public string? Paciente { get; init; }

    public bool Aceita(ConfirmacaoDoHorario c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return Escolha.Aceita(Grupos, RegrasDaConfirmacao.Grupo(c.Estado))
            && Escolha.Aceita(Profissionais, c.ProfissionalId)
            && Convenio.Aceita(c.ConvenioId)
            && (Tipos.Count == 0 || (c.TipoDeAtendimentoId is { } t && Tipos.Contains(t)))
            && TextoDaBusca.Contem(Paciente, c.Paciente);
    }
}

/// <summary>O que o paciente mandou, como o filtro dos pedidos enxerga.</summary>
public enum TipoDePedidoDoPaciente
{
    Remarcar = 1,
    Cancelar = 2,
    Confirmou = 3,
    RespostaAVaga = 4,
    Mensagem = 5,
}

/// <summary>O filtro dos pedidos dos pacientes: o tipo do pedido, o profissional do horário e quando chegou.</summary>
public sealed record FiltroDosPedidos
{
    public static FiltroDosPedidos Nenhum { get; } = new();

    public IReadOnlyCollection<TipoDePedidoDoPaciente> Tipos { get; init; } = [];

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public IntervaloDeDatas RecebidoEm { get; init; } = IntervaloDeDatas.Sempre;

    public string? Paciente { get; init; }

    public static TipoDePedidoDoPaciente TipoDe(MensagemDoPacienteNaTela m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return m.Interpretacao switch
        {
            RespostaDoPaciente.PediuRemarcar => TipoDePedidoDoPaciente.Remarcar,
            RespostaDoPaciente.PediuCancelar => TipoDePedidoDoPaciente.Cancelar,
            RespostaDoPaciente.Confirmou => TipoDePedidoDoPaciente.Confirmou,
            RespostaDoPaciente.AceitouVaga or RespostaDoPaciente.RecusouVaga => TipoDePedidoDoPaciente.RespostaAVaga,
            _ => TipoDePedidoDoPaciente.Mensagem,
        };
    }

    /// <param name="dataNaClinica">A data (na clínica) em que a mensagem chegou.</param>
    public bool Aceita(MensagemDoPacienteNaTela m, Func<DateTimeOffset, DateOnly> dataNaClinica)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(dataNaClinica);
        return Escolha.Aceita(Tipos, TipoDe(m))
            && (Profissionais.Count == 0 || (m.ProfissionalId is { } p && Profissionais.Contains(p)))
            && RecebidoEm.Contem((DateOnly?)dataNaClinica(m.RecebidaEm))
            && TextoDaBusca.Contem(Paciente, m.Quem);
    }
}

/// <summary>O prazo de uma autorização prévia (o dia do atendimento), como o filtro enxerga.</summary>
public enum PrazoDaAutorizacao
{
    /// <summary>A poucos dias do atendimento (a regra de urgência do pré-atendimento).</summary>
    Urgente = 1,
    ProximosSeteDias = 2,
}

/// <summary>O filtro das autorizações prévias: convênio, situação, prazo e profissional.</summary>
public sealed record FiltroDasAutorizacoes
{
    public static FiltroDasAutorizacoes Nenhum { get; } = new();

    public EscolhaDeConvenio Convenio { get; init; } = EscolhaDeConvenio.Todos;

    public IReadOnlyCollection<EstadoDaAutorizacaoPrevia> Estados { get; init; } = [];

    public PrazoDaAutorizacao? Prazo { get; init; }

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    public string? Paciente { get; init; }

    public bool Aceita(LinhaDeAutorizacaoPrevia l, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(l);
        return Convenio.Aceita(l.Agendamento.ConvenioId)
            && Escolha.Aceita(Estados, l.Estado)
            && Prazo switch
            {
                PrazoDaAutorizacao.Urgente => l.Urgente,
                PrazoDaAutorizacao.ProximosSeteDias => l.Agendamento.Data >= hoje && l.Agendamento.Data <= hoje.AddDays(6),
                _ => true,
            }
            && Escolha.Aceita(Profissionais, l.Agendamento.ProfissionalId)
            && TextoDaBusca.Contem(Paciente, l.Agendamento.Paciente);
    }
}

/// <summary>O filtro das ligações recebidas: o motivo, o período (sem período: hoje) e quem atendeu.</summary>
public sealed record FiltroDasLigacoes
{
    public static FiltroDasLigacoes Nenhum { get; } = new();

    public IReadOnlyCollection<MotivoDaLigacao> Motivos { get; init; } = [];

    /// <summary>Sem ponta nenhuma, vale hoje.</summary>
    public IntervaloDeDatas Periodo { get; init; } = IntervaloDeDatas.Sempre;

    /// <summary>O nome de quem atendeu, como a trilha guardou.</summary>
    public IReadOnlyCollection<string> AtendidaPor { get; init; } = [];

    public bool Aceita(LigacaoNaTela l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return Escolha.Aceita(Motivos, l.Motivo) && (AtendidaPor.Count == 0 || AtendidaPor.Contains(l.Por, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>O prazo de um recado, como o filtro enxerga.</summary>
public enum PrazoDoRecado
{
    Atrasado = 1,
    Hoje = 2,
    ProximosSeteDias = 3,
}

/// <summary>O filtro do livro de recados: destino, urgência, situação, prazo e profissional.</summary>
public sealed record FiltroDosRecados
{
    public static FiltroDosRecados Nenhum { get; } = new();

    public IReadOnlyCollection<DestinoDoRecado> Destinos { get; init; } = [];

    public IReadOnlyCollection<UrgenciaDoRecado> Urgencias { get; init; } = [];

    public IReadOnlyCollection<SituacaoDoRecado> Situacoes { get; init; } = [];

    public PrazoDoRecado? Prazo { get; init; }

    public IReadOnlyCollection<Guid> Profissionais { get; init; } = [];

    /// <summary>Quem ligou, o assunto ou para quem.</summary>
    public string? Texto { get; init; }

    /// <param name="hoje">Hoje na clínica; <paramref name="dataNaClinica"/> converte o prazo para a data da clínica.</param>
    public bool Aceita(RecadoNaTela r, DateOnly hoje, Func<DateTimeOffset, DateOnly> dataNaClinica)
    {
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(dataNaClinica);
        var prazo = dataNaClinica(r.Prazo);
        var aberto = r.Situacao != SituacaoDoRecado.Resolvido;
        return Escolha.Aceita(Destinos, r.Destino)
            && Escolha.Aceita(Urgencias, r.Urgencia)
            && Escolha.Aceita(Situacoes, r.Situacao)
            && Prazo switch
            {
                PrazoDoRecado.Atrasado => aberto && r.Atrasado,
                PrazoDoRecado.Hoje => aberto && prazo == hoje,
                PrazoDoRecado.ProximosSeteDias => aberto && prazo >= hoje && prazo <= hoje.AddDays(6),
                _ => true,
            }
            && (Profissionais.Count == 0 || (r.ProfissionalId is { } p && Profissionais.Contains(p)))
            && TextoDaBusca.Contem(Texto, r.DeQuem, r.Reservado ? null : r.Assunto, r.ParaQuem);
    }
}

/// <summary>
/// O filtro da lista de pacientes, aplicado no banco (a lista é a maior do sistema). Convênio: tem carteirinha ativa dele.
/// Com faltas: faltou ao menos uma vez. Sem consentimento de WhatsApp: a ficha não registra o consentimento. Sem celular: nenhum
/// telefone da ficha é celular (a regra é <see cref="TelefoneCelular"/>). Cadastro incompleto: pré-cadastro, sem ficha ou sem
/// nascimento. Último atendimento: o último horário atendido cai no período.
/// </summary>
public sealed record FiltroDePacientes
{
    public static FiltroDePacientes Nenhum { get; } = new();

    public IReadOnlyCollection<Guid> Convenios { get; init; } = [];

    public bool ComFaltas { get; init; }

    public bool SemConsentimentoDeWhatsApp { get; init; }

    public bool SemCelular { get; init; }

    public bool CadastroIncompleto { get; init; }

    public IntervaloDeDatas UltimoAtendimento { get; init; } = IntervaloDeDatas.Sempre;

    public bool Ativo => Convenios.Count > 0 || ComFaltas || SemConsentimentoDeWhatsApp || SemCelular || CadastroIncompleto || UltimoAtendimento.Ativo;
}
