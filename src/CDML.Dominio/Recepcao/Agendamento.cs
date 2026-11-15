using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

public enum TipoDeAgendamento
{
    Consulta = 1,
    Retorno = 2,
    Exame = 3
}

/// <summary>
/// O caminho do paciente no dia: agendado (→ confirmado) → chegou → em atendimento → atendido; ou faltou, ou cancelado.
/// Nada se apaga: cancelado guarda quem, quando e por quê.
/// </summary>
public enum SituacaoDoAgendamento
{
    Agendado = 1,
    Confirmado = 2,
    Chegou = 3,
    EmAtendimento = 4,
    Atendido = 5,
    Faltou = 6,
    Cancelado = 7
}

/// <summary>Do atendimento de convênio ao faturamento: a guia que o sistema criou (rascunho) ou o motivo de não ter criado.</summary>
public enum GuiaDoAtendimento
{
    /// <summary>Particular, ou ainda não atendido.</summary>
    NaoSeAplica = 0,

    /// <summary>O rascunho não pôde ser criado: o faturamento resolve (o motivo fica guardado).</summary>
    Pendente = 1,

    /// <summary>O rascunho da guia foi criado no faturamento.</summary>
    Enviada = 2
}

/// <summary>
/// Um horário marcado para um paciente com um profissional. As regras que dependem de outros registros (conflito, grade,
/// bloqueio, passado) moram em <see cref="RegrasDaAgenda"/>; aqui, o ciclo do próprio agendamento.
/// </summary>
public sealed class Agendamento
{
    public const int ObservacaoMaxima = 300;

    private Agendamento()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O <see cref="Faturamento.ProfissionalDaClinica"/>.</summary>
    public Guid ProfissionalId { get; private set; }

    /// <summary>A contraparte do tipo Paciente (a mesma pessoa do faturamento e do financeiro).</summary>
    public Guid PacienteId { get; private set; }

    public DateOnly Data { get; private set; }

    public TimeOnly Inicio { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    public TimeOnly Fim => Inicio.AddMinutes(DuracaoEmMinutos);

    public TipoDeAgendamento Tipo { get; private set; }

    /// <summary>O convênio de faturamento; nulo = particular.</summary>
    public Guid? ConvenioId { get; private set; }

    /// <summary>Fora da grade (ou por cima de outro horário), marcado de propósito.</summary>
    public bool Encaixe { get; private set; }

    /// <summary>Código TUSS do que será feito (exame, por exemplo). Nulo: na consulta, vale o da agenda do profissional.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>Observação administrativa do horário (trazer exames anteriores). Nunca dado clínico.</summary>
    public string? Observacao { get; private set; }

    public SituacaoDoAgendamento Situacao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public int Remarcacoes { get; private set; }

    public DateTimeOffset? ConfirmadoEm { get; private set; }

    public string? ConfirmadoPorNome { get; private set; }

    public DateTimeOffset? ChegouEm { get; private set; }

    public string? ChegadaPorNome { get; private set; }

    public DateTimeOffset? AtendimentoIniciadoEm { get; private set; }

    /// <summary>Quando foi marcado atendido: é a saída da declaração de comparecimento.</summary>
    public DateTimeOffset? AtendidoEm { get; private set; }

    public string? AtendidoPorNome { get; private set; }

    public DateTimeOffset? FaltaEm { get; private set; }

    public string? FaltaPorNome { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public GuiaDoAtendimento Guia { get; private set; }

    public Guid? GuiaId { get; private set; }

    public string? MotivoDaGuiaPendente { get; private set; }

    /// <summary>O tipo de atendimento do cadastro (de onde veio a duração e o preparo). Nulo: marcado só com o <see cref="Tipo"/>.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    /// <summary>A série de que esta sessão faz parte (nula: horário avulso).</summary>
    public Guid? SerieId { get; private set; }

    /// <summary>O horário ainda ocupa a agenda (cancelado e falta liberam).</summary>
    public bool Ocupa => Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);

    public bool Aberto => Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;

    public static Agendamento Marcar(Guid pacienteId, Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, TipoDeAgendamento tipo,
        Guid? convenioId, bool encaixe, string? codigoDoProcedimento, string? observacao, Autor autor, DateTimeOffset agora, Guid? tipoDeAtendimentoId = null,
        Guid? serieId = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha o tipo: consulta, retorno ou exame.", "tipo");
        }

        var a = new Agendamento
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = profissionalId, Tipo = tipo, ConvenioId = convenioId,
            Situacao = SituacaoDoAgendamento.Agendado, CriadoEm = agora, CriadoPorNome = autor.Nome, TipoDeAtendimentoId = tipoDeAtendimentoId,
            SerieId = serieId,
        };
        a.DefinirHorario(data, inicio, duracaoEmMinutos, encaixe);
        a.CodigoDoProcedimento = LimparCodigo(codigoDoProcedimento);
        a.Observacao = LimparObservacao(observacao);
        return a;
    }

    /// <summary>Muda dia e hora (e se é encaixe). Confirmação anterior não vale para o horário novo.</summary>
    public void Remarcar(DateOnly data, TimeOnly inicio, int duracaoEmMinutos, bool encaixe)
    {
        if (!Aberto)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)} não se remarca: marque um horário novo.", "situacao");
        }

        DefinirHorario(data, inicio, duracaoEmMinutos, encaixe);
        Situacao = SituacaoDoAgendamento.Agendado;
        ConfirmadoEm = null;
        ConfirmadoPorNome = null;
        Remarcacoes++;
    }

    public void Confirmar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDoAgendamento.Agendado)
        {
            throw new RegraVioladaException(Situacao == SituacaoDoAgendamento.Confirmado
                ? "Este horário já está confirmado."
                : $"Agendamento {Minusculo(Situacao)} não se confirma.", "situacao");
        }

        Situacao = SituacaoDoAgendamento.Confirmado;
        ConfirmadoEm = agora;
        ConfirmadoPorNome = autor.Nome;
    }

    /// <summary>O paciente chegou à clínica. Só no dia do agendamento.</summary>
    public void RegistrarChegada(DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirChegada(hoje);
        Situacao = SituacaoDoAgendamento.Chegou;
        ChegouEm = agora;
        ChegadaPorNome = autor.Nome;
    }

    /// <summary>Recusa (sem mudar nada) a chegada que não pode ser registrada: quem chama confere antes de gravar o resto.</summary>
    public void ConferirChegada(DateOnly hoje)
    {
        if (!Aberto)
        {
            throw new RegraVioladaException(Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido
                ? "A chegada deste paciente já foi registrada."
                : $"Agendamento {Minusculo(Situacao)}: não dá para registrar a chegada.", "situacao");
        }

        if (Data != hoje)
        {
            throw new RegraVioladaException($"Este agendamento é de {Data:dd/MM/yyyy}: a chegada se registra no dia. Se o paciente veio hoje, remarque para hoje.", "data");
        }
    }

    public void IniciarAtendimento(DateTimeOffset agora)
    {
        if (Situacao != SituacaoDoAgendamento.Chegou)
        {
            throw new RegraVioladaException("Só entra em atendimento quem já chegou.", "situacao");
        }

        Situacao = SituacaoDoAgendamento.EmAtendimento;
        AtendimentoIniciadoEm = agora;
    }

    /// <summary>Atendido. No convênio, a guia começa pendente; quem chama cria o rascunho e registra com <see cref="RegistrarGuia"/>.</summary>
    public void MarcarAtendido(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao is not (SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento))
        {
            throw new RegraVioladaException(Situacao == SituacaoDoAgendamento.Atendido
                ? "Este atendimento já foi marcado como atendido."
                : "Só se marca atendido quem chegou: registre a chegada primeiro.", "situacao");
        }

        Situacao = SituacaoDoAgendamento.Atendido;
        AtendimentoIniciadoEm ??= agora;
        AtendidoEm = agora;
        AtendidoPorNome = autor.Nome;
        if (ConvenioId is not null)
        {
            Guia = GuiaDoAtendimento.Pendente;
            MotivoDaGuiaPendente = "A guia ainda não foi criada.";
        }
    }

    public void RegistrarGuia(Guid guiaId)
    {
        if (Situacao != SituacaoDoAgendamento.Atendido || ConvenioId is null)
        {
            throw new RegraVioladaException("Só o atendimento de convênio já atendido leva guia.", "situacao");
        }

        if (Guia == GuiaDoAtendimento.Enviada)
        {
            throw new RegraVioladaException("A guia deste atendimento já foi criada.", "guia");
        }

        Guia = GuiaDoAtendimento.Enviada;
        GuiaId = guiaId;
        MotivoDaGuiaPendente = null;
    }

    public void MarcarGuiaPendente(string motivo)
    {
        if (Situacao != SituacaoDoAgendamento.Atendido || ConvenioId is null || Guia == GuiaDoAtendimento.Enviada)
        {
            return;
        }

        Guia = GuiaDoAtendimento.Pendente;
        var m = string.IsNullOrWhiteSpace(motivo) ? "A guia não pôde ser criada." : motivo.Trim();
        MotivoDaGuiaPendente = m.Length > 300 ? m[..300] : m;
    }

    /// <summary>O paciente não veio. Só depois de o horário começar.</summary>
    public void RegistrarFalta(Autor autor, DateTimeOffset agora, DateTime agoraNaClinica)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Aberto)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: não dá para registrar falta.", "situacao");
        }

        if (Data.ToDateTime(Inicio) > agoraNaClinica)
        {
            throw new RegraVioladaException("A falta só se registra depois do horário marcado. Se o paciente avisou que não vem, cancele com o motivo.", "situacao");
        }

        Situacao = SituacaoDoAgendamento.Faltou;
        FaltaEm = agora;
        FaltaPorNome = autor.Nome;
    }

    /// <summary>Cancela com motivo. O registro fica, com quem, quando e por quê; o horário se libera.</summary>
    public void Cancelar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Aberto)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)} não se cancela.", "situacao");
        }

        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo do cancelamento (o paciente pediu, o profissional não atende…).", "motivo");
        }

        if (m.Length > 300)
        {
            throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo");
        }

        Situacao = SituacaoDoAgendamento.Cancelado;
        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = m;
    }

    public static string Rotulo(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Agendado => "Agendado",
        SituacaoDoAgendamento.Confirmado => "Confirmado",
        SituacaoDoAgendamento.Chegou => "Chegou",
        SituacaoDoAgendamento.EmAtendimento => "Em atendimento",
        SituacaoDoAgendamento.Atendido => "Atendido",
        SituacaoDoAgendamento.Faltou => "Faltou",
        _ => "Cancelado",
    };

    private static string Minusculo(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Chegou => "com chegada registrada",
        SituacaoDoAgendamento.EmAtendimento => "em atendimento",
        SituacaoDoAgendamento.Atendido => "já atendido",
        SituacaoDoAgendamento.Faltou => "com falta registrada",
        SituacaoDoAgendamento.Cancelado => "cancelado",
        SituacaoDoAgendamento.Confirmado => "confirmado",
        _ => "agendado",
    };

    public static string Rotulo(TipoDeAgendamento t) => t switch
    {
        TipoDeAgendamento.Consulta => "Consulta",
        TipoDeAgendamento.Retorno => "Retorno",
        _ => "Exame",
    };

    /// <summary>Passos da barra na fila do dia (de 4: agendado, chegou, em atendimento, atendido).</summary>
    public static int Passos(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado => 1,
        SituacaoDoAgendamento.Chegou => 2,
        SituacaoDoAgendamento.EmAtendimento => 3,
        SituacaoDoAgendamento.Atendido => 4,
        _ => 0,
    };

    private void DefinirHorario(DateOnly data, TimeOnly inicio, int duracaoEmMinutos, bool encaixe)
    {
        if (duracaoEmMinutos is < AgendaDoProfissional.DuracaoMinima or > AgendaDoProfissional.DuracaoMaxima)
        {
            throw new RegraVioladaException($"A duração vai de {AgendaDoProfissional.DuracaoMinima} a {AgendaDoProfissional.DuracaoMaxima} minutos.", "duracao");
        }

        if (inicio.AddMinutes(duracaoEmMinutos) <= inicio)
        {
            throw new RegraVioladaException("O horário passa da meia-noite: escolha um horário mais cedo.", "inicio");
        }

        Data = data;
        Inicio = inicio;
        DuracaoEmMinutos = duracaoEmMinutos;
        Encaixe = encaixe;
    }

    private static string? LimparCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var c = Faturamento.Procedimento.LimparCodigo(codigo);
        return c.Length is < 8 or > 10
            ? throw new RegraVioladaException("O código do procedimento tem de 8 a 10 números (TUSS).", "procedimento")
            : c;
    }

    private static string? LimparObservacao(string? observacao)
    {
        if (string.IsNullOrWhiteSpace(observacao))
        {
            return null;
        }

        var o = observacao.Trim();
        return o.Length > ObservacaoMaxima
            ? throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma (e nunca escreva dado clínico aqui).", "observacao")
            : o;
    }
}
