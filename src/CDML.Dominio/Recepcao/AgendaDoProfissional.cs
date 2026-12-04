using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Um dia da semana da grade: das <see cref="Inicio"/> às <see cref="Fim"/>, com uma pausa opcional (almoço).</summary>
public sealed class TurnoDaAgenda
{
    private TurnoDaAgenda() { }

    public TurnoDaAgenda(DayOfWeek dia, TimeOnly inicio, TimeOnly fim, TimeOnly? pausaDe, TimeOnly? pausaAte)
    {
        if (fim <= inicio)
        {
            throw new RegraVioladaException($"{NomeDoDia(dia)}: o fim precisa ser depois do início.", "turnos");
        }

        if (pausaDe is null != pausaAte is null)
        {
            throw new RegraVioladaException($"{NomeDoDia(dia)}: informe o começo e o fim da pausa (ou nenhum dos dois).", "turnos");
        }

        if (pausaDe is { } de && pausaAte is { } ate && (ate <= de || de <= inicio || ate >= fim))
        {
            throw new RegraVioladaException($"{NomeDoDia(dia)}: a pausa fica dentro do horário e termina depois de começar.", "turnos");
        }

        Dia = dia;
        Inicio = inicio;
        Fim = fim;
        PausaDe = pausaDe;
        PausaAte = pausaAte;
    }

    public DayOfWeek Dia { get; private set; }

    public TimeOnly Inicio { get; private set; }

    public TimeOnly Fim { get; private set; }

    public TimeOnly? PausaDe { get; private set; }

    public TimeOnly? PausaAte { get; private set; }

    /// <summary>O horário inteiro (do início ao fim) cabe no turno e não toca a pausa.</summary>
    public bool Cabe(TimeOnly inicio, TimeOnly fim) =>
        inicio >= Inicio && fim <= Fim && fim > inicio
        && !(PausaDe is { } de && PausaAte is { } ate && inicio < ate && fim > de);

    public static string NomeDoDia(DayOfWeek dia) => dia switch
    {
        DayOfWeek.Monday => "Segunda",
        DayOfWeek.Tuesday => "Terça",
        DayOfWeek.Wednesday => "Quarta",
        DayOfWeek.Thursday => "Quinta",
        DayOfWeek.Friday => "Sexta",
        DayOfWeek.Saturday => "Sábado",
        _ => "Domingo",
    };
}

/// <summary>
/// A agenda de um profissional da clínica (1 para 1 com <see cref="ProfissionalDaClinica"/>, mesmo Id): a grade semanal, a
/// duração da consulta, o procedimento que vai na guia da consulta e, opcional, o usuário do sistema que é este profissional
/// (para a "Minha agenda"). Mudar a grade não mexe no que já foi marcado.
/// </summary>
public sealed class AgendaDoProfissional
{
    public const int DuracaoMinima = 5;
    public const int DuracaoMaxima = 240;

    private readonly List<TurnoDaAgenda> _turnos = [];

    private AgendaDoProfissional()
    {
        AlteradaPorNome = string.Empty;
    }

    /// <summary>O mesmo Id do <see cref="ProfissionalDaClinica"/>.</summary>
    public Guid Id { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    /// <summary>Código TUSS da consulta deste profissional: vai no rascunho da guia de consulta e retorno. Nulo: a guia fica pendente.</summary>
    public string? ProcedimentoDaConsulta { get; private set; }

    /// <summary>O usuário do sistema que é este profissional (a "Minha agenda" mostra a agenda dele). Opcional; um usuário, um profissional.</summary>
    public Guid? UsuarioId { get; private set; }

    public IReadOnlyList<TurnoDaAgenda> Turnos => _turnos;

    public DateTimeOffset AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    /// <summary>Atende sem horário marcado, por ordem de chegada (a recepção registra a chegada sem horário para ele).</summary>
    public bool PorOrdemDeChegada { get; private set; }

    /// <summary>A sala (consultório) em que este profissional costuma atender: o "Chamar" já vem com ela.</summary>
    public Guid? SalaPadraoId { get; private set; }

    /// <summary>Como o profissional recebe os pacientes: por ordem de chegada (ou não) e a sala padrão. Não mexe na grade.</summary>
    public void DefinirAtendimento(bool porOrdemDeChegada, Guid? salaPadraoId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        PorOrdemDeChegada = porOrdemDeChegada;
        SalaPadraoId = salaPadraoId;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public static AgendaDoProfissional Criar(Guid profissionalId, int duracaoEmMinutos, IEnumerable<TurnoDaAgenda> turnos, string? procedimento, Guid? usuarioId, Autor autor, DateTimeOffset agora)
    {
        var a = new AgendaDoProfissional { Id = profissionalId };
        a.Definir(duracaoEmMinutos, turnos, procedimento, usuarioId, autor, agora);
        return a;
    }

    public void Definir(int duracaoEmMinutos, IEnumerable<TurnoDaAgenda> turnos, string? procedimento, Guid? usuarioId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(turnos);
        ArgumentNullException.ThrowIfNull(autor);
        if (duracaoEmMinutos is < DuracaoMinima or > DuracaoMaxima || duracaoEmMinutos % 5 != 0)
        {
            throw new RegraVioladaException($"A duração da consulta vai de {DuracaoMinima} a {DuracaoMaxima} minutos, de 5 em 5.", "duracao");
        }

        var lista = turnos.ToList();
        if (lista.Count == 0)
        {
            throw new RegraVioladaException("Marque ao menos um dia de atendimento.", "turnos");
        }

        if (lista.GroupBy(t => t.Dia).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            throw new RegraVioladaException($"{TurnoDaAgenda.NomeDoDia(repetido.Key)} aparece duas vezes: um horário por dia (use a pausa para o intervalo).", "turnos");
        }

        string? codigo = null;
        if (!string.IsNullOrWhiteSpace(procedimento))
        {
            codigo = Procedimento.LimparCodigo(procedimento);
            if (codigo.Length is < 8 or > 10)
            {
                throw new RegraVioladaException("O código do procedimento da consulta tem de 8 a 10 números (o código TUSS do convênio).", "procedimento");
            }
        }

        DuracaoEmMinutos = duracaoEmMinutos;
        _turnos.Clear();
        _turnos.AddRange(lista.OrderBy(t => ((int)t.Dia + 6) % 7));
        ProcedimentoDaConsulta = codigo;
        UsuarioId = usuarioId;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    /// <summary>v91: a linha só para o "como atende" (por ordem de chegada, sala padrão); os horários vêm do horário da clínica.</summary>
    public static AgendaDoProfissional SemGrade(Guid profissionalId) => new() { Id = profissionalId, DuracaoEmMinutos = 30 };

    /// <summary>Só a ligação com o usuário do sistema, ainda sem grade (dono, 24/11/2026: criar o acesso e ligar o médico num lugar
    /// só, em Usuários e acessos). Sem dias de atendimento a agenda não oferece horário: a grade vem depois, na Agenda.</summary>
    public static AgendaDoProfissional SoComUsuario(Guid profissionalId, Guid usuarioId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var a = new AgendaDoProfissional { Id = profissionalId, DuracaoEmMinutos = 30 };
        a.LigarUsuario(usuarioId, autor, agora);
        return a;
    }

    /// <summary>Liga, troca ou desliga o usuário do sistema que é este profissional. Não mexe na grade.</summary>
    public void LigarUsuario(Guid? usuarioId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        UsuarioId = usuarioId;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public TurnoDaAgenda? TurnoDo(DateOnly data) => _turnos.FirstOrDefault(t => t.Dia == data.DayOfWeek);

    /// <summary>O horário cabe na grade daquele dia (fora dela, só como encaixe).</summary>
    public bool Atende(DateOnly data, TimeOnly inicio, TimeOnly fim) => TurnoDo(data)?.Cabe(inicio, fim) == true;

    /// <summary>Os horários da grade no dia, de duração em duração, pulando a pausa.</summary>
    public IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> Horarios(DateOnly data)
    {
        var turno = TurnoDo(data);
        var lista = new List<(TimeOnly, TimeOnly)>();
        if (turno is null)
        {
            return lista;
        }

        var h = turno.Inicio;
        while (true)
        {
            var fim = h.AddMinutes(DuracaoEmMinutos);
            if (fim > turno.Fim || fim <= h)
            {
                break;
            }

            if (turno.PausaDe is { } de && turno.PausaAte is { } ate && h < ate && fim > de)
            {
                h = ate;
                continue;
            }

            lista.Add((h, fim));
            h = fim;
        }

        return lista;
    }
}

/// <summary>
/// Um bloqueio da agenda (férias, congresso, manutenção de aparelho): um profissional ou a clínica toda, de um dia a outro,
/// o dia inteiro ou só um horário. Feriado não precisa de bloqueio: vem do calendário da clínica. Bloqueio removido fica
/// guardado (quem e quando).
/// </summary>
public sealed class BloqueioDaAgenda
{
    private BloqueioDaAgenda()
    {
        Motivo = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Nulo: a clínica toda.</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public DateOnly De { get; private set; }

    public DateOnly Ate { get; private set; }

    /// <summary>Nulo com <see cref="HoraAte"/> nulo: o dia inteiro.</summary>
    public TimeOnly? HoraDe { get; private set; }

    public TimeOnly? HoraAte { get; private set; }

    public string Motivo { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? RemovidoEm { get; private set; }

    public string? RemovidoPorNome { get; private set; }

    public static BloqueioDaAgenda Criar(Guid? profissionalId, DateOnly de, DateOnly ate, TimeOnly? horaDe, TimeOnly? horaAte, string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (ate < de)
        {
            throw new RegraVioladaException("O último dia do bloqueio não pode ser antes do primeiro.", "ate");
        }

        if (ate.DayNumber - de.DayNumber > 366)
        {
            throw new RegraVioladaException("Um bloqueio vai até um ano. Para mais, encerre a agenda do profissional.", "ate");
        }

        if (horaDe is null != horaAte is null)
        {
            throw new RegraVioladaException("Informe as duas horas do bloqueio, ou nenhuma (o dia inteiro).", "horaAte");
        }

        if (horaDe is { } hd && horaAte is { } ha && ha <= hd)
        {
            throw new RegraVioladaException("A hora final do bloqueio precisa ser depois da inicial.", "horaAte");
        }

        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo do bloqueio (férias, congresso, manutenção…).", "motivo");
        }

        if (m.Length > 200)
        {
            throw new RegraVioladaException("O motivo passa de 200 caracteres: resuma.", "motivo");
        }

        return new BloqueioDaAgenda
        {
            Id = Guid.NewGuid(), ProfissionalId = profissionalId, De = de, Ate = ate, HoraDe = horaDe, HoraAte = horaAte,
            Motivo = m, Ativo = true, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>
    /// O pedido do portal que reserva este horário (dono, 22/11/2026). Só no bloqueio montado em memória a partir do pedido
    /// (<see cref="DaReserva"/>), nunca gravado: a reserva vem do pedido (uma fonte só), e assim os horários livres, a
    /// conferência ao marcar e a grade a respeitam pelo mesmo caminho dos bloqueios.
    /// </summary>
    public Guid? PedidoDoPortalId { get; private set; }

    /// <summary>A reserva do pedido do portal como bloqueio em memória (não se grava).</summary>
    public static BloqueioDaAgenda DaReserva(Guid pedidoId, Guid profissionalId, DateOnly data, TimeOnly de, TimeOnly ate, string motivo, DateTimeOffset criadoEm) => new()
    {
        Id = pedidoId, ProfissionalId = profissionalId, De = data, Ate = data, HoraDe = de, HoraAte = ate, Motivo = motivo, Ativo = true,
        CriadoEm = criadoEm, CriadoPorNome = "Portal do paciente", PedidoDoPortalId = pedidoId,
    };

    public void Remover(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (PedidoDoPortalId is not null)
        {
            throw new RegraVioladaException("Esta é a reserva de um pedido do portal: responda ao pedido.", "bloqueio");
        }

        if (!Ativo)
        {
            throw new RegraVioladaException("Este bloqueio já foi removido.", "bloqueio");
        }

        Ativo = false;
        RemovidoEm = agora;
        RemovidoPorNome = autor.Nome;
    }

    public bool DiaInteiro => HoraDe is null;

    /// <summary>O bloqueio vale para o profissional, no dia, e toca o horário.</summary>
    public bool Cobre(Guid profissionalId, DateOnly data, TimeOnly inicio, TimeOnly fim) =>
        Ativo && (ProfissionalId is null || ProfissionalId == profissionalId) && data >= De && data <= Ate
        && (HoraDe is not { } hd || HoraAte is not { } ha || (inicio < ha && fim > hd));
}
