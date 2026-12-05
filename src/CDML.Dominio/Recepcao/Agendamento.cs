using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

public enum TipoDeAgendamento
{
    Consulta = 1,
    Retorno = 2,
    Exame = 3,

    /// <summary>
    /// v91 (dono): procedimento ou sessão (infiltração, peeling, DIU, sessão de psicologia). O preço vai pelo cadastro
    /// "Procedimentos e sessões" (tipo de atendimento de natureza Sessão); na guia, vai como SP/SADT, igual ao exame.
    /// </summary>
    Sessao = 4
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
public sealed partial class Agendamento
{
    public const int ObservacaoMaxima = 300;

    private Agendamento()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O <see cref="Faturamento.ProfissionalDaClinica"/>.</summary>
    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>A contraparte do tipo Paciente (a mesma pessoa do faturamento e do financeiro).</summary>
    public Guid PacienteId { get; private set; }

    public DateOnly Data { get; private set; }

    public TimeOnly Inicio { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    public TimeOnly Fim => Inicio.AddMinutes(DuracaoEmMinutos);

    public TipoDeAgendamento Tipo { get; private set; }

    /// <summary>O convênio de faturamento; nulo = particular.</summary>
    public Guid? ConvenioId { get; private set; }

    /// <summary>
    /// v92 (dono): o convênio que NÃO é operadora ANS (cartão ou assistência) pelo qual o paciente veio. O atendimento é particular
    /// (<see cref="ConvenioId"/> nulo: sem guia, paga no balcão), e o preço é o da tabela deste convênio. Nulo: tabela do particular.
    /// </summary>
    public Guid? TabelaDoConvenioId { get; private set; }

    /// <summary>
    /// "Juntar convênios" (v95): o convênio e a tabela do que sai passam ao que fica. v114: o horário ainda ABERTO fica na forma do que
    /// fica (<paramref name="ficaGeraGuia"/>: pela guia, ou particular pela tabela dele); o que já aconteceu guarda a forma do dia.
    /// </summary>
    public bool JuntarConvenio(Guid sai, Guid fica, bool? ficaGeraGuia = null)
    {
        var antes = (ConvenioId, TabelaDoConvenioId);
        if (ConvenioId == sai) ConvenioId = fica;
        if (TabelaDoConvenioId == sai) TabelaDoConvenioId = fica;
        if (Aberto && ficaGeraGuia is { } guia && (ConvenioId == fica || TabelaDoConvenioId == fica)) (ConvenioId, TabelaDoConvenioId) = guia ? ((Guid?)fica, (Guid?)null) : ((Guid?)null, (Guid?)fica);
        return antes != (ConvenioId, TabelaDoConvenioId);
    }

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

    /// <summary>
    /// Atendimento sem horário marcado, por ordem de chegada (o profissional atende assim; ver
    /// <see cref="AgendaDoProfissional.PorOrdemDeChegada"/>). Nasce na chegada; <see cref="Inicio"/> é a hora em que chegou.
    /// </summary>
    public bool SemHorario { get; private set; }

    /// <summary>As condições de prioridade legal que a recepção marcou na chegada (a idade vem do nascimento).</summary>
    public CondicaoDePrioridade Prioridade { get; private set; }

    /// <summary>A última vez que o paciente foi chamado (pela recepção ou pelo profissional), e para que sala.</summary>
    public DateTimeOffset? ChamadoEm { get; private set; }

    public Guid? SalaId { get; private set; }

    /// <summary>Quantas vezes foi chamado (chamar de novo conta).</summary>
    public int Chamadas { get; private set; }

    /// <summary>A saída registrada pela recepção (a declaração de comparecimento usa esta hora, quando há).</summary>
    public DateTimeOffset? SaiuEm { get; private set; }

    public string? SaidaPorNome { get; private set; }

    /// <summary>O tipo de atendimento do cadastro (de onde veio a duração e o preparo). Nulo: marcado só com o <see cref="Tipo"/>.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    /// <summary>A série de que esta sessão faz parte (nula: horário avulso).</summary>
    public Guid? SerieId { get; private set; }

    /// <summary>O horário ainda ocupa a agenda (cancelado e falta liberam; o atendimento sem horário não ocupa a grade).</summary>
    public bool Ocupa => !SemHorario && Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);

    public bool Aberto => Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;

    public static Agendamento Marcar(Guid pacienteId, Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, TipoDeAgendamento tipo,
        Guid? convenioId, bool encaixe, string? codigoDoProcedimento, string? observacao, Autor autor, DateTimeOffset agora, Guid? tipoDeAtendimentoId = null,
        Guid? serieId = null, Guid? tabelaDoConvenioId = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirConvenios(convenioId, tabelaDoConvenioId);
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
            throw new RegraVioladaException("Escolha o tipo: consulta, retorno, exame ou sessão.", "tipo");
        }

        var a = new Agendamento
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = profissionalId, Tipo = tipo, ConvenioId = convenioId,
            Situacao = SituacaoDoAgendamento.Agendado, CriadoEm = agora, CriadoPorNome = autor.Nome, TipoDeAtendimentoId = tipoDeAtendimentoId,
            SerieId = serieId, TabelaDoConvenioId = tabelaDoConvenioId,
        };
        a.DefinirHorario(data, inicio, duracaoEmMinutos, encaixe);
        a.CodigoDoProcedimento = LimparCodigo(codigoDoProcedimento);
        a.Observacao = LimparObservacao(observacao);
        return a;
    }

    /// <summary>
    /// O horário de outro sistema que JÁ PASSOU (importação, dono, 23/11/2026): nasce na situação final de lá (atendido, faltou ou
    /// cancelado), com a data e a hora de lá, sem passar pelas regras do dia (grade, passado, chegada no dia) e SEM conta: é
    /// histórico. No convênio, a guia não fica pendente (o faturamento de lá não vem para cá).
    /// </summary>
    public static Agendamento DoHistorico(Guid pacienteId, Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, TipoDeAgendamento tipo,
        Guid? convenioId, string? codigoDoProcedimento, string? observacao, SituacaoDoAgendamento situacao, string? motivoDoCancelamento, Autor autor,
        DateTimeOffset criadoEm, Guid? tipoDeAtendimentoId = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (situacao is not (SituacaoDoAgendamento.Atendido or SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado))
        {
            throw new RegraVioladaException("O histórico importado entra atendido, com falta ou cancelado.", "situacao");
        }

        var a = Marcar(pacienteId, profissionalId, data, inicio, duracaoEmMinutos, tipo, convenioId, false, codigoDoProcedimento, observacao, autor, criadoEm,
            tipoDeAtendimentoId);
        var quando = criadoEm;
        switch (situacao)
        {
            case SituacaoDoAgendamento.Atendido:
                a.Situacao = SituacaoDoAgendamento.Atendido;
                a.AtendimentoIniciadoEm = quando;
                a.AtendidoEm = quando;
                a.AtendidoPorNome = autor.Nome;
                break;
            case SituacaoDoAgendamento.Faltou:
                a.Situacao = SituacaoDoAgendamento.Faltou;
                a.FaltaEm = quando;
                a.FaltaPorNome = autor.Nome;
                break;
            default:
                var m = string.IsNullOrWhiteSpace(motivoDoCancelamento) ? "Cancelado no sistema anterior" : motivoDoCancelamento.Trim();
                a.Situacao = SituacaoDoAgendamento.Cancelado;
                a.CanceladoEm = quando;
                a.CanceladoPorNome = autor.Nome;
                a.MotivoDoCancelamento = m.Length > 300 ? m[..300] : m;
                break;
        }

        return a;
    }

    /// <summary>
    /// Quem chegou sem horário para um profissional que atende por ordem de chegada: o atendimento nasce já com a chegada
    /// registrada, na hora em que a pessoa chegou. Quem chama confere antes que o profissional atende assim.
    /// </summary>
    public static Agendamento ChegadaSemHorario(Guid pacienteId, Guid profissionalId, DateOnly hoje, int duracaoEmMinutos, TipoDeAgendamento tipo,
        Guid? convenioId, CondicaoDePrioridade prioridade, string? observacao, Autor autor, DateTimeOffset agora)
    {
        var hora = new TimeOnly(agora.Hour, agora.Minute);
        if (hora.AddMinutes(duracaoEmMinutos) <= hora)
        {
            duracaoEmMinutos = AgendaDoProfissional.DuracaoMinima;
        }

        var a = Marcar(pacienteId, profissionalId, hoje, hora, duracaoEmMinutos, tipo, convenioId, false, null, observacao, autor, agora);
        a.SemHorario = true;
        a.Prioridade = prioridade;
        a.RegistrarChegada(hoje, autor, agora);
        return a;
    }

    /// <summary>Marca (ou corrige) as condições de prioridade legal. Só enquanto a pessoa não foi atendida.</summary>
    public void MarcarPrioridade(CondicaoDePrioridade condicoes)
    {
        if (Situacao is SituacaoDoAgendamento.Atendido or SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: a prioridade não muda mais.", "prioridade");
        }

        Prioridade = condicoes & (CondicaoDePrioridade)63;
    }

    /// <summary>
    /// Troca o convênio (ou passa a particular) antes da chegada ser registrada: o paciente avisa no balcão que vai por outro
    /// convênio. Depois da chegada, não: a guia já pode estar a caminho.
    /// </summary>
    public void TrocarConvenio(Guid? convenioId, Guid? tabelaDoConvenioId = null)
    {
        if (!Aberto)
        {
            throw new RegraVioladaException("O convênio só se troca antes de registrar a chegada.", "convenio");
        }

        ConferirConvenios(convenioId, tabelaDoConvenioId);
        ConvenioId = convenioId;
        TabelaDoConvenioId = tabelaDoConvenioId;
    }

    /// <summary>Ou vai pelo convênio que gera guia, ou é particular (com ou sem a tabela de um cartão): nunca os dois.</summary>
    private static void ConferirConvenios(Guid? convenioId, Guid? tabelaDoConvenioId)
    {
        if (convenioId is not null && tabelaDoConvenioId is not null)
        {
            throw new RegraVioladaException("O atendimento vai pelo convênio OU é particular pela tabela de um cartão: escolha um só.", "convenio");
        }
    }

    /// <summary>Chama o paciente para a sala (pelo painel da sala de espera). Chamar de novo vale: conta e atualiza a hora.</summary>
    public void Chamar(Guid salaId, DateTimeOffset agora)
    {
        if (Situacao is not (SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento))
        {
            throw new RegraVioladaException(Aberto
                ? "Só se chama quem já chegou: registre a chegada primeiro."
                : $"Agendamento {Minusculo(Situacao)}: não dá para chamar.", "situacao");
        }

        if (salaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a sala para onde o paciente vai.", "sala");
        }

        SalaId = salaId;
        ChamadoEm = agora;
        Chamadas++;
    }

    /// <summary>A saída do paciente da clínica, depois de atendido (vai na declaração de comparecimento).</summary>
    public void RegistrarSaida(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDoAgendamento.Atendido)
        {
            throw new RegraVioladaException("A saída se registra depois de marcar atendido.", "situacao");
        }

        if (SaiuEm is not null)
        {
            throw new RegraVioladaException("A saída deste paciente já foi registrada.", "situacao");
        }

        SaiuEm = agora;
        SaidaPorNome = autor.Nome;
    }

    /// <summary>Só pela mescla de cadastros duplicados (a mesma pessoa): o agendamento passa para o cadastro que fica.</summary>
    public void TransferirPaciente(Guid pacienteId)
    {
        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        PacienteId = pacienteId;
    }

    /// <summary>Muda dia e hora (e se é encaixe). Confirmação anterior não vale para o horário novo.</summary>
    public void Remarcar(DateOnly data, TimeOnly inicio, int duracaoEmMinutos, bool encaixe)
    {
        if (SemHorario)
        {
            throw new RegraVioladaException("Atendimento sem horário não se remarca: marque um horário na agenda.", "situacao");
        }

        if (!Aberto)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)} não se remarca: marque um horário novo.", "situacao");
        }

        GuardarHorarioDaRemarcacao();
        DefinirHorario(data, inicio, duracaoEmMinutos, encaixe);
        Situacao = SituacaoDoAgendamento.Agendado;
        ConfirmadoEm = null;
        ConfirmadoPorNome = null;
        Remarcacoes++;
    }

    /// <summary>
    /// Remarca para outro profissional (o imprevisto do dia: outro da mesma especialidade atende). Quem chama confere a agenda
    /// do novo profissional antes; a confirmação anterior não vale para o horário novo.
    /// </summary>
    public void RemarcarCom(Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, bool encaixe)
    {
        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        Remarcar(data, inicio, duracaoEmMinutos, encaixe);
        ProfissionalId = profissionalId;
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

    /// <summary>Por quanto tempo a chegada registrada por engano ainda se desfaz (fluxo da chegada, onda 1, dono 26/11/2026).</summary>
    public const int MinutosParaDesfazerAChegada = 5;

    /// <summary>
    /// Desfaz a chegada registrada por engano: só de quem está como "Chegou", ainda não chamado, até
    /// <see cref="MinutosParaDesfazerAChegada"/> minutos depois da chegada. Volta ao que era antes (Confirmado, se tinha confirmado;
    /// senão, Agendado). O recebimento, se houve, não se desfaz aqui (o estorno é do balcão, com motivo); a chegada sem horário,
    /// que nasce na chegada, não volta: cancela-se com o motivo. Quem chama registra na trilha quem desfez e quando.
    /// </summary>
    /// <param name="peloGerente">v111: a correção do gerente, com motivo na trilha, vale fora do prazo e depois da chamada.</param>
    public void DesfazerChegada(Autor autor, DateTimeOffset agora, bool peloGerente = false)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDoAgendamento.Chegou)
        {
            throw new RegraVioladaException(Situacao is SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido
                ? "O atendimento já começou: a chegada fica."
                : "Só se desfaz a chegada de quem está como chegou.", "situacao");
        }

        if (SemHorario)
        {
            throw new RegraVioladaException("A chegada sem horário não se desfaz: cancele o atendimento, com o motivo.", "situacao");
        }

        if (!peloGerente && (Chamadas > 0 || ChamadoEm is not null))
        {
            throw new RegraVioladaException("O paciente já foi chamado: a chegada fica.", "situacao");
        }

        if (!peloGerente && (ChegouEm is not { } chegou || agora - chegou > TimeSpan.FromMinutes(MinutosParaDesfazerAChegada)))
        {
            throw new RegraVioladaException($"Passaram {MinutosParaDesfazerAChegada} minutos: a chegada fica. Se foi engano, peça ajuda ao gerente.", "prazo");
        }

        Situacao = ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado;
        ChegouEm = null;
        ChegadaPorNome = null;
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

    /// <summary>v111: o atendimento aconteceu, mas foi registrado no papel ou em outro sistema (a correção do gerente o marca atendido).</summary>
    public bool AtendidoForaDoSistema { get; private set; }

    /// <summary>
    /// v111 (dono, 04/12/2026): marca atendido o que foi feito fora do sistema, de hoje ou de um dia que passou, de quem estava
    /// marcado, confirmado, na clínica ou em atendimento. A chegada e o início que faltarem ficam com a hora do registro.
    /// </summary>
    public void MarcarAtendidoForaDoSistema(Autor autor, DateTimeOffset agora, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao is not (SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado or SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento))
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: não dá para marcar como atendido.", "situacao");
        }

        if (Data > hoje)
        {
            throw new RegraVioladaException($"Este horário é de {Data:dd/MM/yyyy}: só se marca atendido o que já aconteceu.", "data");
        }

        if (Aberto)
        {
            ChegouEm = agora;
            ChegadaPorNome = autor.Nome;
        }

        Situacao = SituacaoDoAgendamento.Chegou;
        MarcarAtendido(autor, agora);
        AtendidoForaDoSistema = true;
    }

    /// <summary>
    /// v111: troca o convênio (ou passa a particular) DEPOIS da chegada, pela correção do gerente, enquanto a guia não foi criada.
    /// No atendido, a guia passa a pendente (convênio) ou deixa de se aplicar (particular). A conta é de quem chama.
    /// </summary>
    public void TrocarConvenioDepoisDaChegada(Guid? convenioId, Guid? tabelaDoConvenioId)
    {
        if (Situacao is not (SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido))
        {
            throw new RegraVioladaException(Aberto ? "Antes da chegada, o convênio se troca na própria chegada." : $"Agendamento {Minusculo(Situacao)}: o convênio não muda mais.", "situacao");
        }

        if (GuiaId is not null || Guia == GuiaDoAtendimento.Enviada)
        {
            throw new RegraVioladaException("A guia deste atendimento já foi criada: cancele a guia no faturamento antes de trocar.", "guia");
        }

        ConferirConvenios(convenioId, tabelaDoConvenioId);
        ConvenioId = convenioId;
        TabelaDoConvenioId = tabelaDoConvenioId;
        var pendente = Situacao == SituacaoDoAgendamento.Atendido && convenioId is not null;
        Guia = pendente ? GuiaDoAtendimento.Pendente : GuiaDoAtendimento.NaoSeAplica;
        MotivoDaGuiaPendente = pendente ? "A guia ainda não foi criada." : null;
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

    /// <summary>v107: o faturamento completa o código do procedimento que faltou na guia pendente (antes de criar a guia de novo).</summary>
    public void InformarProcedimentoDaGuia(string codigo)
    {
        if (Situacao != SituacaoDoAgendamento.Atendido || ConvenioId is null || Guia != GuiaDoAtendimento.Pendente)
        {
            throw new RegraVioladaException("O código só se completa no atendimento de convênio com a guia pendente.", "guia");
        }

        CodigoDoProcedimento = LimparCodigo(codigo)
            ?? throw new RegraVioladaException("Informe o código do procedimento com 8 a 10 números (TUSS tem 8).", "procedimento");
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

    /// <summary>
    /// v110 (dono, 03/12/2026: "desfazer o faltou caso o paciente fique marcado como faltou e depois chegue"): só de quem está como
    /// "Faltou" e só no dia do horário (dia passado não volta: a falta já contou nos números do dia). Volta ao que era antes
    /// (Confirmado, se tinha confirmado; senão, Agendado) e a falta sai. Quem chama registra na trilha quem desfez, quando e por quê.
    /// </summary>
    /// <param name="peloGerente">v111: a correção do gerente, com motivo na trilha, vale para a falta de um dia que já passou.</param>
    public void DesfazerFalta(Autor autor, DateOnly hoje, bool peloGerente = false)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDoAgendamento.Faltou)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: só se desfaz a falta de quem está como faltou.", "situacao");
        }

        if (Data != hoje && !(peloGerente && Data < hoje))
        {
            throw new RegraVioladaException("A falta só se desfaz no dia do horário. Para atender agora, marque um novo horário.", "situacao");
        }

        Situacao = ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado;
        FaltaEm = null;
        FaltaPorNome = null;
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

    /// <summary>
    /// v100 (cliente, 01/12/2026): troca o tipo de atendimento (marcou "com preventivo" e é "sem"). Mesmo paciente, dia, hora e
    /// profissional; a natureza, o código e a duração passam a ser os do tipo novo (sem horário, a duração fica). Cancelado e falta
    /// não trocam; convênio com guia criada, também não (a guia já levou o atendimento). Quem chama acerta a conta e grava a trilha.
    /// </summary>
    public void TrocarTipoDeAtendimento(Guid tipoId, TipoDeAgendamento natureza, string? codigo, int duracaoEmMinutos)
    {
        if (Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)} não troca de atendimento.", "situacao");
        }

        if (ConvenioId is not null && GuiaId is not null)
        {
            throw new RegraVioladaException(FraseDaGuiaCriada, "situacao");
        }

        if (tipoId == Guid.Empty || !Enum.IsDefined(natureza))
        {
            throw new RegraVioladaException("Escolha o novo atendimento.", "tipo");
        }

        if (!SemHorario) DefinirHorario(Data, Inicio, duracaoEmMinutos, Encaixe);
        TipoDeAtendimentoId = tipoId;
        Tipo = natureza;
        CodigoDoProcedimento = LimparCodigo(codigo);
    }

    public const string FraseDaGuiaCriada =
        "A guia deste atendimento já foi criada no faturamento: a troca agora se faz na guia (Convênios › Guias), para o convênio receber o certo.";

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
        TipoDeAgendamento.Sessao => "Sessão",
        _ => "Exame",
    };

    /// <summary>Consulta ou retorno (vai na guia de consulta e usa o código da consulta da agenda); exame e sessão, não.</summary>
    public static bool EhConsulta(TipoDeAgendamento t) => t is TipoDeAgendamento.Consulta or TipoDeAgendamento.Retorno;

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
            ? throw new RegraVioladaException("O código do procedimento tem de 8 a 10 números (o código TUSS do convênio).", "procedimento")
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
