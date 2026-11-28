using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// Uma sala de atendimento (consultório, sala de exame) para onde o paciente é chamado. Cadastro simples: o nome é o que o
/// painel da sala de espera mostra. Sala desativada sai das escolhas e fica no histórico das chamadas.
/// </summary>
public sealed class SalaDeAtendimento
{
    public const int NomeMaximo = 40;

    private SalaDeAtendimento()
    {
        Nome = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public bool Ativa { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public static SalaDeAtendimento Criar(string? nome, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new SalaDeAtendimento { Id = Guid.NewGuid(), Nome = Limpo(nome), Ativa = true, CriadaEm = agora, CriadaPorNome = autor.Nome };
    }

    public void Renomear(string? nome) => Nome = Limpo(nome);

    public void Desativar() => Ativa = false;

    public void Ativar() => Ativa = true;

    /// <summary>O nome como o painel mostra: curto ("Consultório 2", "Sala de exames").</summary>
    public static string Limpo(string? nome)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException("Dê um nome à sala, como o painel vai mostrar (por exemplo: Consultório 2).", "nome");
        }

        return n.Length > NomeMaximo
            ? throw new RegraVioladaException($"O nome da sala passa de {NomeMaximo} caracteres: abrevie (o painel mostra em letra grande).", "nome")
            : n;
    }
}

/// <summary>
/// Uma chamada do paciente para uma sala, como o painel da sala de espera mostra. LGPD: guarda SÓ o nome do painel (primeiro
/// nome e a inicial do sobrenome, <see cref="RegrasDaFila.NomeNoPainel"/>) e o nome da sala, nunca o nome completo, o
/// profissional ou a especialidade. Nada se apaga: é também a trilha de quem chamou e quando.
/// </summary>
public sealed class ChamadaDoPaciente
{
    private ChamadaDoPaciente()
    {
        NomeNoPainel = string.Empty;
        Sala = string.Empty;
        ChamadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid SalaId { get; private set; }

    public string NomeNoPainel { get; private set; }

    /// <summary>O nome da sala no momento da chamada (o painel mostra o que foi chamado, mesmo se a sala for renomeada depois).</summary>
    public string Sala { get; private set; }

    public DateTimeOffset ChamadaEm { get; private set; }

    public string ChamadaPorNome { get; private set; }

    /// <summary>Chama (o agendamento confere se a pessoa já chegou) e registra o que o painel vai mostrar.</summary>
    public static ChamadaDoPaciente Registrar(Agendamento agendamento, string nomeParaChamar, SalaDeAtendimento sala, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(sala);
        ArgumentNullException.ThrowIfNull(autor);
        if (!sala.Ativa)
        {
            throw new RegraVioladaException($"A sala {sala.Nome} está desativada: escolha outra.", "sala");
        }

        agendamento.Chamar(sala.Id, agora);
        return new ChamadaDoPaciente
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, SalaId = sala.Id, NomeNoPainel = RegrasDaFila.NomeNoPainel(nomeParaChamar),
            Sala = sala.Nome, ChamadaEm = agora, ChamadaPorNome = autor.Nome,
        };
    }
}

/// <summary>Como foi o contato registrado com o paciente.</summary>
public enum MeioDeContato
{
    Telefone = 1,
    WhatsApp = 2,
    Presencial = 3,
    Email = 4,
    Outro = 9,
}

/// <summary>
/// Um contato com o paciente registrado pela recepção (ligou para confirmar, deixou recado, o paciente veio perguntar). É
/// trilha administrativa: o resumo nunca leva dado clínico. Não se apaga.
/// </summary>
public sealed class ContatoComPaciente
{
    public const int ResumoMaximo = 300;

    private ContatoComPaciente()
    {
        Resumo = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public MeioDeContato Meio { get; private set; }

    public string Resumo { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public static ContatoComPaciente Registrar(Guid pacienteId, MeioDeContato meio, string? resumo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha como foi o contato.", "meio");
        }

        var r = (resumo ?? string.Empty).Trim();
        if (r.Length == 0)
        {
            throw new RegraVioladaException("Diga em poucas palavras o que foi tratado (por exemplo: confirmou o horário de amanhã).", "resumo");
        }

        if (r.Length > ResumoMaximo)
        {
            throw new RegraVioladaException($"O resumo passa de {ResumoMaximo} caracteres: resuma (e nunca escreva dado clínico aqui).", "resumo");
        }

        return new ContatoComPaciente { Id = Guid.NewGuid(), PacienteId = pacienteId, Meio = meio, Resumo = r, RegistradoEm = agora, RegistradoPorNome = autor.Nome };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    public static string Rotulo(MeioDeContato m) => m switch
    {
        MeioDeContato.Telefone => "Telefone",
        MeioDeContato.WhatsApp => "WhatsApp",
        MeioDeContato.Presencial => "Presencial",
        MeioDeContato.Email => "E-mail",
        _ => "Outro",
    };
}

/// <summary>Uma declaração de comparecimento emitida (a ficha mostra quais; o papel não se guarda: refaz-se pelo agendamento).</summary>
public sealed class DeclaracaoEmitida
{
    private DeclaracaoEmitida()
    {
        Codigo = string.Empty;
        EmitidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public string Codigo { get; private set; }

    public DateTimeOffset EmitidaEm { get; private set; }

    public string EmitidaPorNome { get; private set; }

    public static DeclaracaoEmitida Registrar(Agendamento agendamento, string codigo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        return new DeclaracaoEmitida
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, PacienteId = agendamento.PacienteId, Codigo = codigo, EmitidaEm = agora, EmitidaPorNome = autor.Nome,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>
/// O que a clínica configura da fila (uma linha só): a espera que acende o alerta suave e a tolerância antes de o paciente
/// aparecer como atrasado.
/// </summary>
public sealed class PreferenciasDaRecepcao
{
    /// <summary>A chave da única linha.</summary>
    public static readonly Guid Unica = new("00000000-0000-0000-0000-00000000f11a");

    private PreferenciasDaRecepcao()
    {
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public int LimiteDeEsperaEmMinutos { get; private set; }

    public int ToleranciaDeAtrasoEmMinutos { get; private set; }

    public DateTimeOffset AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    /// <summary>Por quantas horas o pedido do portal reserva o horário (padrão 24; fora de 1 a 168, vale o padrão).</summary>
    public int HorasDeReservaDoPortal { get; private set; } = PedidoDeAgendamentoPadrao.Horas;

    /// <summary>Os tipos que o paciente pode pedir pelo portal (soma de <see cref="TiposDoPortal"/>); a consulta sempre.</summary>
    public int TiposNoPortal { get; private set; } = PedidoDeAgendamentoPadrao.Tipos;

    // ───── v91 (dono, a pedido da cliente): a grade dos profissionais saiu; os livres de TODOS vêm do horário da clínica. ─────

    /// <summary>Os dias em que a clínica abre (soma de 1 &lt;&lt; DayOfWeek); padrão: de segunda a sábado.</summary>
    public int DiasDeFuncionamento { get; private set; } = HorarioDaClinicaPadrao.Dias;

    public TimeOnly AbreAs { get; private set; } = HorarioDaClinicaPadrao.Abre;

    public TimeOnly FechaAs { get; private set; } = HorarioDaClinicaPadrao.Fecha;

    /// <summary>A duração do horário quando o tipo de atendimento não diz (e o passo dos horários na agenda).</summary>
    public int DuracaoPadraoEmMinutos { get; private set; } = HorarioDaClinicaPadrao.Duracao;

    /// <summary>A clínica abre neste dia da semana.</summary>
    public bool Abre(DayOfWeek dia) => (DiasDeFuncionamento & (1 << (int)dia)) != 0;

    /// <summary>Os dias de funcionamento, de segunda a domingo.</summary>
    public IReadOnlyList<DayOfWeek> Dias() => HorarioDaClinicaPadrao.Semana.Where(Abre).ToList();

    /// <summary>
    /// A agenda de um profissional, montada do horário da clínica (v91): a regra dos livres, da procura e do "fora do horário" é a
    /// de sempre (<see cref="ProcuraDeHorario"/>, <see cref="RegrasDaAgenda"/>), só que a "grade" é a da clínica, igual para todos.
    /// Nada disto se grava: a tabela da grade fica no banco, sem uso para os horários.
    /// </summary>
    public AgendaDoProfissional AgendaDaClinica(Guid profissionalId) =>
        AgendaDoProfissional.Criar(profissionalId, DuracaoPadraoEmMinutos, Dias().Select(d => new TurnoDaAgenda(d, AbreAs, FechaAs, null, null)), null, null,
            new Autor(null, "Horário da clínica"), DateTimeOffset.UnixEpoch);

    /// <summary>O horário de funcionamento e a duração padrão (Configuração). Ao menos um dia; abre antes de fechar; duração de 5 em 5.</summary>
    public void DefinirHorario(IEnumerable<DayOfWeek> dias, TimeOnly abre, TimeOnly fecha, int duracaoPadrao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dias);
        ArgumentNullException.ThrowIfNull(autor);
        var soma = dias.Distinct().Aggregate(0, (s, d) => s | (1 << (int)d));
        if (soma == 0)
        {
            throw new RegraVioladaException("Marque ao menos um dia em que a clínica abre.", "dias");
        }

        if (fecha <= abre)
        {
            throw new RegraVioladaException("A clínica fecha depois de abrir: confira os horários.", "fecha");
        }

        if (duracaoPadrao is < AgendaDoProfissional.DuracaoMinima or > AgendaDoProfissional.DuracaoMaxima || duracaoPadrao % 5 != 0)
        {
            throw new RegraVioladaException($"A duração padrão vai de {AgendaDoProfissional.DuracaoMinima} a {AgendaDoProfissional.DuracaoMaxima} minutos, de 5 em 5.", "duracao");
        }

        if (abre.AddMinutes(duracaoPadrao) > fecha)
        {
            throw new RegraVioladaException("Entre abrir e fechar não cabe nem um horário com essa duração.", "duracao");
        }

        DiasDeFuncionamento = soma;
        AbreAs = abre;
        FechaAs = fecha;
        DuracaoPadraoEmMinutos = duracaoPadrao;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public static PreferenciasDaRecepcao Padrao() => new()
    {
        Id = Unica, LimiteDeEsperaEmMinutos = RegrasDaFila.LimiteDeEsperaPadrao, ToleranciaDeAtrasoEmMinutos = RegrasDaFila.ToleranciaDeAtrasoPadrao,
    };

    /// <summary>Os tipos liberados no portal, a consulta sempre entre eles.</summary>
    public IReadOnlyList<TipoDeAgendamento> TiposLiberadosNoPortal() => TiposDoPortal.Liberados(TiposNoPortal);

    /// <summary>O pedido pelo portal: as horas de reserva e os tipos liberados (a consulta fica sempre).</summary>
    public void DefinirPortal(int horasDeReserva, IEnumerable<TipoDeAgendamento> tipos, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (horasDeReserva is < Portal.PedidoDeAgendamento.HorasDeReservaMinimas or > Portal.PedidoDeAgendamento.HorasDeReservaMaximas)
        {
            throw new RegraVioladaException(
                $"A reserva do pedido vai de {Portal.PedidoDeAgendamento.HorasDeReservaMinimas} a {Portal.PedidoDeAgendamento.HorasDeReservaMaximas} horas.", "horas");
        }

        HorasDeReservaDoPortal = horasDeReserva;
        TiposNoPortal = TiposDoPortal.Somar(tipos);
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public void Definir(int limiteDeEspera, int toleranciaDeAtraso, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (limiteDeEspera is < 5 or > 240)
        {
            throw new RegraVioladaException("O limite de espera vai de 5 a 240 minutos.", "limite");
        }

        if (toleranciaDeAtraso is < 0 or > 120)
        {
            throw new RegraVioladaException("A tolerância de atraso vai de 0 a 120 minutos.", "tolerancia");
        }

        LimiteDeEsperaEmMinutos = limiteDeEspera;
        ToleranciaDeAtrasoEmMinutos = toleranciaDeAtraso;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}

/// <summary>v91: o horário da clínica enquanto ela não configurou (também o padrão das colunas novas no banco): de segunda a sábado,
/// das 07:00 às 19:00 (o expediente que a v86 já usava para quem não tinha grade), horários de 30 minutos.</summary>
public static class HorarioDaClinicaPadrao
{
    /// <summary>De segunda a domingo, na ordem da tela.</summary>
    public static readonly IReadOnlyList<DayOfWeek> Semana =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    /// <summary>Segunda a sábado: 2+4+8+16+32+64.</summary>
    public const int Dias = 126;

    public static readonly TimeOnly Abre = new(7, 0);

    public static readonly TimeOnly Fecha = new(19, 0);

    public const int Duracao = 30;
}

/// <summary>O padrão do pedido pelo portal nas preferências da recepção (também o da coluna nova no banco).</summary>
public static class PedidoDeAgendamentoPadrao
{
    public const int Horas = Portal.PedidoDeAgendamento.HorasDeReservaPadrao;

    /// <summary>Só a consulta.</summary>
    public const int Tipos = 1 << (int)TipoDeAgendamento.Consulta;
}

/// <summary>Os tipos do portal guardados como soma de bits (1 &lt;&lt; tipo). A consulta entra sempre.</summary>
public static class TiposDoPortal
{
    public static int Somar(IEnumerable<TipoDeAgendamento> tipos) =>
        (tipos ?? []).Where(t => Enum.IsDefined(t)).Aggregate(PedidoDeAgendamentoPadrao.Tipos, (soma, t) => soma | (1 << (int)t));

    public static IReadOnlyList<TipoDeAgendamento> Liberados(int soma) =>
        Enum.GetValues<TipoDeAgendamento>().Where(t => t == TipoDeAgendamento.Consulta || (soma & (1 << (int)t)) != 0).ToList();
}
