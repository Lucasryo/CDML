using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>O que o profissional avisou: vai atrasar, não vem hoje, ou precisa sair mais cedo.</summary>
public enum TipoDeImprevisto
{
    Atraso = 1,
    NaoVem = 2,
    SaiAntes = 3
}

public enum SituacaoDoImprevisto
{
    /// <summary>Valendo: os pacientes afetados aparecem para a recepção decidir.</summary>
    Aberto = 1,

    /// <summary>Encerrado (o profissional chegou, o aviso foi desfeito): fica no registro.</summary>
    Encerrado = 2
}

/// <summary>O que a recepção decidiu para um paciente afetado. Decidido uma vez: mudar depois é na agenda, com a trilha dela.</summary>
public enum DecisaoSobreAfetado
{
    /// <summary>Fica no horário (com o atraso previsto, no caso do atraso).</summary>
    Mantido = 1,

    Remarcado = 2,
    Cancelado = 3
}

/// <summary>Um paciente que o imprevisto alcança, como a regra o achou (a previsão de atraso, quando há).</summary>
/// <param name="AtrasoPrevisto">No atraso: quantos minutos depois do horário ele deve ser atendido.</param>
public sealed record AfetadoPrevisto(Guid AgendamentoId, Guid PacienteId, TimeOnly Inicio, int DuracaoEmMinutos, SituacaoDoAgendamento Situacao, int? AtrasoPrevisto);

/// <summary>Um horário do profissional no dia, como a regra do imprevisto precisa ler.</summary>
public sealed record HorarioDoProfissionalNoDia(Guid AgendamentoId, Guid PacienteId, TimeOnly Inicio, int DuracaoEmMinutos, SituacaoDoAgendamento Situacao, bool SemHorario)
{
    public TimeOnly Fim => Inicio.AddMinutes(DuracaoEmMinutos);

    /// <summary>Ainda vai ser atendido: marcado, confirmado ou já na sala de espera.</summary>
    public bool PorAtender => Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado or SituacaoDoAgendamento.Chegou;
}

/// <summary>
/// Um imprevisto do profissional no dia ("vai atrasar 40 min", "não vem hoje", "precisa sair às 15:00"), com os pacientes que
/// ele alcança congelados na hora do registro. Cada afetado recebe o aviso (o contato) e a decisão (manter, remarcar, cancelar);
/// a decisão é uma só e não se desfaz aqui. Nada se apaga: o imprevisto encerrado fica, com quem encerrou e por quê.
/// </summary>
public sealed class ImprevistoDoProfissional
{
    public const int MotivoMaximo = 200;
    public const int AtrasoMaximo = 480;

    private readonly List<PacienteAfetado> _afetados = [];

    private ImprevistoDoProfissional()
    {
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public DateOnly Data { get; private set; }

    public TipoDeImprevisto Tipo { get; private set; }

    /// <summary>No atraso: os minutos avisados.</summary>
    public int? MinutosDeAtraso { get; private set; }

    /// <summary>No atraso: a hora prevista de chegada (do registro, já com o atraso).</summary>
    public TimeOnly? ChegadaPrevista { get; private set; }

    /// <summary>No "sai antes": a hora em que precisa sair.</summary>
    public TimeOnly? SaiAs { get; private set; }

    /// <summary>O que o profissional disse, administrativo ("trânsito", "problema de família"). Nunca clínico.</summary>
    public string? Motivo { get; private set; }

    public SituacaoDoImprevisto Situacao { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public DateTimeOffset? EncerradoEm { get; private set; }

    public string? EncerradoPorNome { get; private set; }

    public string? MotivoDoEncerramento { get; private set; }

    /// <summary>A agenda do profissional foi fechada (bloqueio) no mesmo registro, para ninguém marcar no período.</summary>
    public Guid? BloqueioId { get; private set; }

    public IReadOnlyList<PacienteAfetado> Afetados => _afetados;

    /// <summary>Quantos afetados ainda esperam a decisão.</summary>
    public int Pendentes => _afetados.Count(a => a.Pendente);

    public static ImprevistoDoProfissional Registrar(Guid profissionalId, DateOnly hoje, TipoDeImprevisto tipo, int? minutosDeAtraso, TimeOnly? saiAs, string? motivo,
        TimeOnly? chegadaPrevista, IEnumerable<AfetadoPrevisto> afetados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(afetados);
        ArgumentNullException.ThrowIfNull(autor);
        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        RegrasDoImprevisto.Conferir(tipo, minutosDeAtraso, saiAs);
        var m = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (m?.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma (e nunca escreva dado de saúde aqui).", "motivo");
        }

        var i = new ImprevistoDoProfissional
        {
            Id = Guid.NewGuid(), ProfissionalId = profissionalId, Data = hoje, Tipo = tipo, MinutosDeAtraso = tipo == TipoDeImprevisto.Atraso ? minutosDeAtraso : null,
            ChegadaPrevista = tipo == TipoDeImprevisto.Atraso ? chegadaPrevista : null, SaiAs = tipo == TipoDeImprevisto.SaiAntes ? saiAs : null, Motivo = m,
            Situacao = SituacaoDoImprevisto.Aberto, RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
        foreach (var a in afetados.DistinctBy(a => a.AgendamentoId))
        {
            i._afetados.Add(new PacienteAfetado(i.Id, a));
        }

        return i;
    }

    /// <summary>A agenda foi fechada no período, no mesmo salvamento.</summary>
    public void LigarBloqueio(Guid bloqueioId) => BloqueioId = bloqueioId;

    /// <summary>O afetado deste agendamento (recusa se não é deste imprevisto).</summary>
    public PacienteAfetado Afetado(Guid agendamentoId) =>
        _afetados.FirstOrDefault(a => a.AgendamentoId == agendamentoId)
        ?? throw new RegraVioladaException("Este paciente não está entre os afetados pelo imprevisto: recarregue a tela.", "afetados");

    public void ConferirAberto()
    {
        if (Situacao != SituacaoDoImprevisto.Aberto)
        {
            throw new RegraVioladaException("Este imprevisto já foi encerrado: o que falta, resolva direto na agenda.", "situacao");
        }
    }

    /// <summary>Encerra (o profissional chegou, o aviso foi desfeito). Os afetados ainda sem decisão continuam como estão na agenda.</summary>
    public void Encerrar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirAberto();
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga por que encerra (o profissional chegou, o aviso foi desfeito…).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma.", "motivo");
        }

        Situacao = SituacaoDoImprevisto.Encerrado;
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
        MotivoDoEncerramento = m;
    }

    public static string Rotulo(TipoDeImprevisto t) => t switch
    {
        TipoDeImprevisto.Atraso => "Vai atrasar",
        TipoDeImprevisto.NaoVem => "Não vem hoje",
        _ => "Precisa sair mais cedo",
    };

    /// <summary>"Vai atrasar 40 min (chega às 08:40)", "Não vem hoje", "Precisa sair às 15:00".</summary>
    public string Descricao() => Tipo switch
    {
        TipoDeImprevisto.Atraso => $"Vai atrasar {MinutosDeAtraso} min" + (ChegadaPrevista is { } c ? $" (chega às {c:HH\\:mm})" : string.Empty),
        TipoDeImprevisto.NaoVem => "Não vem hoje",
        _ => $"Precisa sair às {SaiAs:HH\\:mm}",
    };

    public static string Rotulo(DecisaoSobreAfetado d) => d switch
    {
        DecisaoSobreAfetado.Mantido => "Mantido",
        DecisaoSobreAfetado.Remarcado => "Remarcado",
        _ => "Cancelado",
    };
}

/// <summary>
/// Um paciente alcançado pelo imprevisto: o horário original (congelado no registro), o último aviso (por onde, se falou com
/// ele) e a decisão. A decisão grava uma vez; o aviso pode ser tentado de novo (cada tentativa fica no contato do agendamento
/// e na trilha).
/// </summary>
public sealed class PacienteAfetado
{
    public const int DetalheMaximo = 200;

    private PacienteAfetado()
    {
    }

    internal PacienteAfetado(Guid imprevistoId, AfetadoPrevisto a)
    {
        Id = Guid.NewGuid();
        ImprevistoId = imprevistoId;
        AgendamentoId = a.AgendamentoId;
        PacienteId = a.PacienteId;
        InicioOriginal = a.Inicio;
        AtrasoPrevisto = a.AtrasoPrevisto;
        JaNaClinica = a.Situacao == SituacaoDoAgendamento.Chegou;
    }

    public Guid Id { get; private set; }

    public Guid ImprevistoId { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public TimeOnly InicioOriginal { get; private set; }

    public int? AtrasoPrevisto { get; private set; }

    /// <summary>Já estava na sala de espera quando o imprevisto foi registrado: o aviso é no balcão.</summary>
    public bool JaNaClinica { get; private set; }

    public DateTimeOffset? AvisadoEm { get; private set; }

    public string? AvisadoPorNome { get; private set; }

    public MeioDoContato? MeioDoAviso { get; private set; }

    /// <summary>Falou com o paciente (verdadeiro) ou tentou e não conseguiu (falso). Nulo: ainda não tentou.</summary>
    public bool? Falou { get; private set; }

    public DecisaoSobreAfetado? Decisao { get; private set; }

    /// <summary>"para ter 18/11 às 09:00 com Dra. Lívia", o motivo do cancelamento.</summary>
    public string? DetalheDaDecisao { get; private set; }

    public DateTimeOffset? DecididoEm { get; private set; }

    public string? DecididoPorNome { get; private set; }

    public bool Pendente => Decisao is null;

    public void RegistrarAviso(MeioDoContato meio, bool falou, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha por onde avisou.", "meio");
        }

        MeioDoAviso = meio;
        Falou = falou;
        AvisadoEm = agora;
        AvisadoPorNome = autor.Nome;
    }

    public void Decidir(DecisaoSobreAfetado decisao, string? detalhe, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(decisao))
        {
            throw new RegraVioladaException("Escolha o que fazer: manter, remarcar ou cancelar.", "decisao");
        }

        if (Decisao is { } ja)
        {
            throw new RegraVioladaException($"Este paciente já foi {ImprevistoDoProfissional.Rotulo(ja).ToLowerInvariant()}: nada foi gravado. Recarregue a tela.", "afetados");
        }

        var d = string.IsNullOrWhiteSpace(detalhe) ? null : detalhe.Trim();
        Decisao = decisao;
        DetalheDaDecisao = d is { Length: > DetalheMaximo } ? d[..(DetalheMaximo - 1)] + "…" : d;
        DecididoEm = agora;
        DecididoPorNome = autor.Nome;
    }
}

/// <summary>Uma remarcação proposta (ou nenhuma: <paramref name="Horario"/> nulo, com o motivo).</summary>
public sealed record RemarcacaoProposta(Guid AgendamentoId, HorarioAchado? Horario, string? SemHorario);

/// <summary>
/// As regras do imprevisto, num lugar só: quem ele alcança (com a previsão do atraso em cascata) e a proposta de remarcação em
/// lote, sem dar o mesmo horário a dois pacientes. A tela mostra; o serviço confere de novo na hora de gravar.
/// </summary>
public static class RegrasDoImprevisto
{
    /// <summary>Até quantos dias à frente a proposta de remarcação procura.</summary>
    public const int DiasDeProcura = 30;

    public static void Conferir(TipoDeImprevisto tipo, int? minutosDeAtraso, TimeOnly? saiAs)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha o que aconteceu: vai atrasar, não vem ou precisa sair mais cedo.", "tipo");
        }

        if (tipo == TipoDeImprevisto.Atraso && minutosDeAtraso is not (> 0 and <= ImprevistoDoProfissional.AtrasoMaximo))
        {
            throw new RegraVioladaException("Diga de quantos minutos é o atraso (de 1 a 480).", "minutos");
        }

        if (tipo == TipoDeImprevisto.SaiAntes && saiAs is null)
        {
            throw new RegraVioladaException("Diga a que horas o profissional precisa sair.", "saiAs");
        }
    }

    /// <summary>A hora prevista de chegada: o início do dia (ou agora, se já passou) mais o atraso avisado.</summary>
    public static TimeOnly ChegadaPrevista(TimeOnly inicioDoDia, TimeOnly agora, int minutos) =>
        (agora > inicioDoDia ? agora : inicioDoDia).AddMinutes(minutos);

    /// <summary>
    /// Quem o imprevisto alcança, na ordem do horário. Não vem: todos que ainda serão atendidos hoje. Sai antes: os que
    /// terminam depois da saída. Atraso: a agenda anda em cascata a partir da chegada prevista (um buraco na agenda absorve o
    /// atraso); alcança quem passa a ser atendido depois do próprio horário.
    /// </summary>
    public static IReadOnlyList<AfetadoPrevisto> Afetados(TipoDeImprevisto tipo, int? minutosDeAtraso, TimeOnly? saiAs, TimeOnly? chegadaPrevista,
        IEnumerable<HorarioDoProfissionalNoDia> doDia)
    {
        ArgumentNullException.ThrowIfNull(doDia);
        Conferir(tipo, minutosDeAtraso, saiAs);
        var porAtender = doDia.Where(h => h.PorAtender).OrderBy(h => h.Inicio).ThenBy(h => h.AgendamentoId).ToList();
        AfetadoPrevisto Previsto(HorarioDoProfissionalNoDia h, int? atraso) => new(h.AgendamentoId, h.PacienteId, h.Inicio, h.DuracaoEmMinutos, h.Situacao, atraso);
        switch (tipo)
        {
            case TipoDeImprevisto.NaoVem:
                return porAtender.Select(h => Previsto(h, null)).ToList();
            case TipoDeImprevisto.SaiAntes:
                return porAtender.Where(h => h.Fim > saiAs!.Value).Select(h => Previsto(h, null)).ToList();
            default:
                if (chegadaPrevista is not { } livreEm)
                {
                    throw new RegraVioladaException("Falta a hora prevista de chegada.", "minutos");
                }

                var lista = new List<AfetadoPrevisto>();
                foreach (var h in porAtender)
                {
                    var comeca = h.Inicio > livreEm ? h.Inicio : livreEm;
                    var atraso = (int)(comeca - h.Inicio).TotalMinutes;
                    if (comeca > h.Inicio && atraso > 0)
                    {
                        lista.Add(Previsto(h, atraso));
                    }

                    // Cada atendimento ocupa a duração dele a partir de quando começa; atendimentos sobrepostos (encaixe) se somam.
                    livreEm = comeca.AddMinutes(h.DuracaoEmMinutos);
                    if (livreEm < comeca)
                    {
                        break;
                    }
                }

                return lista;
        }
    }

    /// <summary>
    /// A proposta de remarcação em lote: para cada pedido (na ordem dada), o primeiro horário livre entre as agendas candidatas
    /// (na ordem dada: o mesmo profissional primeiro, quando é ele), a partir do dia pedido, com a duração do horário original.
    /// Um horário dado a um não vai para o próximo. <paramref name="aceita"/> filtra (por exemplo: não hoje para quem faltou).
    /// </summary>
    public static IReadOnlyList<RemarcacaoProposta> Propor(IReadOnlyList<(Guid AgendamentoId, Guid PacienteId, int DuracaoEmMinutos)> pedidos,
        IReadOnlyList<AgendaDoProfissional> agendas, DateOnly aPartirDe, Func<DateOnly, string?> feriado, IEnumerable<Agendamento> agendamentos,
        IEnumerable<BloqueioDaAgenda> bloqueios, DateTime agoraNaClinica, Func<HorarioAchado, bool> aceita, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(agendas);
        ArgumentNullException.ThrowIfNull(feriado);
        ArgumentNullException.ThrowIfNull(aceita);
        ArgumentNullException.ThrowIfNull(autor);
        var ocupados = (agendamentos ?? []).ToList();
        var bs = (bloqueios ?? []).ToList();
        var propostas = new List<RemarcacaoProposta>();
        foreach (var (agendamentoId, pacienteId, duracao) in pedidos)
        {
            HorarioAchado? achado = null;
            for (var d = aPartirDe; d < aPartirDe.AddDays(DiasDeProcura) && achado is null; d = d.AddDays(1))
            {
                var nome = feriado(d);
                var dia = d;
                foreach (var agenda in agendas)
                {
                    var doPaciente = ocupados.Where(a => a.PacienteId == pacienteId && a.Data == dia && a.Ocupa && a.Id != agendamentoId).ToList();
                    achado = ProcuraDeHorario.Livres(agenda, dia, duracao, ocupados.Where(a => a.ProfissionalId == agenda.Id && a.Data == dia), bs, nome, agoraNaClinica)
                        .Select(h => new HorarioAchado(agenda.Id, dia, h.Inicio, h.Fim))
                        .Where(h => aceita(h) && !doPaciente.Any(a => a.Inicio < h.Fim && a.Fim > h.Inicio))
                        .FirstOrDefault();
                    if (achado is not null)
                    {
                        break;
                    }
                }
            }

            if (achado is null)
            {
                propostas.Add(new RemarcacaoProposta(agendamentoId, null, $"Nenhum horário livre nos próximos {DiasDeProcura} dias: remarque pela agenda."));
                continue;
            }

            // O horário dado fica ocupado para os próximos pedidos (um agendamento de mentira, que nunca é gravado).
            ocupados.Add(Agendamento.Marcar(pacienteId, achado.ProfissionalId, achado.Data, achado.Inicio, duracao, TipoDeAgendamento.Consulta, null, false, null, null,
                autor, agora));
            propostas.Add(new RemarcacaoProposta(agendamentoId, achado, null));
        }

        return propostas;
    }
}
