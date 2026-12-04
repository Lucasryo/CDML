using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Portal;

/// <summary>
/// v111: o que o paciente avisou pelo portal sobre UMA consulta dele: "Cheguei" e "Vou me atrasar". Uma linha por agendamento
/// (índice único). O aviso NÃO muda o agendamento: a chegada continua sendo registrada pela recepção, e o atraso avisado não mexe
/// no horário nem na situação. Guarda quando cada aviso foi dado.
/// </summary>
public sealed class AvisoDoPaciente
{
    private AvisoDoPaciente()
    {
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>Quando o paciente tocou em "Cheguei". Um por consulta: não se avisa de novo.</summary>
    public DateTimeOffset? ChegadaAvisadaEm { get; private set; }

    /// <summary>Os minutos de atraso avisados (10, 20 ou 30). O último aviso vale.</summary>
    public int? AtrasoEmMinutos { get; private set; }

    public DateTimeOffset? AtrasoAvisadoEm { get; private set; }

    public static AvisoDoPaciente Novo(Guid agendamentoId, Guid pacienteId, DateTimeOffset agora)
    {
        if (agendamentoId == Guid.Empty || pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Consulta não encontrada. Recarregue a página.", "consulta");
        }

        return new AvisoDoPaciente { Id = Guid.NewGuid(), AgendamentoId = agendamentoId, PacienteId = pacienteId, CriadoEm = agora };
    }

    /// <summary>Quantas vezes o paciente trocou o atraso avisado no dia do horário (teto: <see cref="RegrasDoAvisoDoPaciente.TrocasDeAtrasoNoDia"/>).</summary>
    public int TrocasDeAtraso { get; private set; }

    /// <summary>
    /// O aviso só vale para o DIA do horário: remarcado para outro dia (o agendamento mantém o Id), o aviso antigo não conta.
    /// A chegada avisada, só se foi avisada no dia (em Brasília) do horário de agora.
    /// </summary>
    public DateTimeOffset? ChegadaNoDia(DateOnly diaDoHorario) => RegrasDoAvisoDoPaciente.NoDia(ChegadaAvisadaEm, diaDoHorario) ? ChegadaAvisadaEm : null;

    /// <summary>O atraso avisado, só se foi avisado no dia (em Brasília) do horário de agora.</summary>
    public int? AtrasoNoDia(DateOnly diaDoHorario) => RegrasDoAvisoDoPaciente.NoDia(AtrasoAvisadoEm, diaDoHorario) ? AtrasoEmMinutos : null;

    /// <summary>O que foi avisado para outro dia (antes de remarcar) sai: o paciente avisa de novo no dia novo.</summary>
    private void EsquecerOutroDia(DateOnly diaDoHorario)
    {
        if (ChegadaAvisadaEm is not null && !RegrasDoAvisoDoPaciente.NoDia(ChegadaAvisadaEm, diaDoHorario)) ChegadaAvisadaEm = null;
        if (AtrasoAvisadoEm is not null && !RegrasDoAvisoDoPaciente.NoDia(AtrasoAvisadoEm, diaDoHorario))
        {
            AtrasoEmMinutos = null;
            AtrasoAvisadoEm = null;
            TrocasDeAtraso = 0;
        }
    }

    public void AvisarChegada(DateTimeOffset agora, DateOnly diaDoHorario)
    {
        EsquecerOutroDia(diaDoHorario);
        if (ChegadaAvisadaEm is not null)
        {
            throw new RegraVioladaException(RegrasDoAvisoDoPaciente.FraseJaAvisou, "consulta");
        }

        ChegadaAvisadaEm = agora;
    }

    /// <summary>Verdadeiro quando o aviso mudou; os mesmos minutos de antes não são aviso novo (nada a gravar nem a avisar).</summary>
    public bool AvisarAtraso(int minutos, DateTimeOffset agora, DateOnly diaDoHorario)
    {
        if (!RegrasDoAvisoDoPaciente.AtrasosPossiveis.Contains(minutos))
        {
            throw new RegraVioladaException("Escolha 10, 20 ou 30 minutos.", "atraso");
        }

        EsquecerOutroDia(diaDoHorario);
        if (ChegadaAvisadaEm is not null)
        {
            throw new RegraVioladaException("Você já avisou que chegou.", "atraso");
        }

        if (AtrasoEmMinutos == minutos) return false;
        if (AtrasoEmMinutos is not null)
        {
            if (TrocasDeAtraso >= RegrasDoAvisoDoPaciente.TrocasDeAtrasoNoDia)
            {
                throw new RegraVioladaException(RegrasDoAvisoDoPaciente.FraseMuitasTrocas, "atraso");
            }

            TrocasDeAtraso++;
        }

        AtrasoEmMinutos = minutos;
        AtrasoAvisadoEm = agora;
        return true;
    }
}

/// <summary>A vez do paciente na espera, como o portal mostra: quantas pessoas antes e a espera estimada (sempre uma estimativa).</summary>
public sealed record VezEstimada(int PessoasAntes, int MinutosEstimados);

/// <summary>Quem espera o mesmo profissional, como a estimativa precisa ler (sem nome: só a ordem e a duração).</summary>
public sealed record EsperaParaAVez(Guid AgendamentoId, DateTimeOffset ChegouEm, TimeOnly Inicio, int DuracaoEmMinutos, bool SemHorario, NivelDePrioridade Nivel);

/// <summary>
/// As regras dos avisos do paciente, num lugar só (o serviço lê e grava; a tela só desenha): as janelas de tempo de cada botão e
/// a estimativa da vez. Regras e contas simples, explicáveis: nada de pontuação e nada que negue algo ao paciente.
/// </summary>
public static class RegrasDoAvisoDoPaciente
{
    /// <summary>"Cheguei" aparece desde tantos minutos antes do horário…</summary>
    public const int MinutosAntesParaAvisarChegada = 60;

    /// <summary>…e "Vou me atrasar" vale até tantos minutos depois do horário (o maior atraso que se avisa).</summary>
    public const int MinutosDepoisParaAvisarAtraso = 30;

    /// <summary>Quantas vezes o paciente troca o atraso avisado no mesmo dia (depois disso, fala com a recepção).</summary>
    public const int TrocasDeAtrasoNoDia = 3;

    public const string FraseMuitasTrocas = "Você já mudou o aviso de atraso 3 vezes hoje. Fale com a recepção.";

    private static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    /// <summary>O aviso foi dado no dia do horário? O dia do aviso é o de Brasília (nunca a data crua do instante, que pode vir em UTC).</summary>
    public static bool NoDia(DateTimeOffset? avisadoEm, DateOnly diaDoHorario) =>
        avisadoEm is { } quando && DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quando, FusoDaClinica).DateTime) == diaDoHorario;

    public const string FraseJaAvisou = "Você já avisou que chegou. Passe na recepção para confirmar a chegada.";

    public static IReadOnlyList<int> AtrasosPossiveis { get; } = [10, 20, 30];

    private static bool Aberto(SituacaoDoAgendamento s) => s is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;

    /// <summary>
    /// "Cheguei": só no dia da consulta, com o horário ainda marcado ou confirmado, de 60 minutos antes até o horário (inclusive).
    /// Fora disso o botão não aparece e o serviço recusa.
    /// </summary>
    public static bool PodeAvisarChegada(DateOnly data, TimeOnly inicio, SituacaoDoAgendamento situacao, bool semHorario, DateTime agoraNaClinica)
    {
        if (semHorario || !Aberto(situacao) || data != DateOnly.FromDateTime(agoraNaClinica)) return false;
        var horario = data.ToDateTime(inicio);
        return agoraNaClinica >= horario.AddMinutes(-MinutosAntesParaAvisarChegada) && agoraNaClinica <= horario;
    }

    /// <summary>"Vou me atrasar": só no dia, com o horário ainda marcado ou confirmado, até 30 minutos depois do horário.</summary>
    public static bool PodeAvisarAtraso(DateOnly data, TimeOnly inicio, SituacaoDoAgendamento situacao, bool semHorario, DateTime agoraNaClinica)
    {
        if (semHorario || !Aberto(situacao) || data != DateOnly.FromDateTime(agoraNaClinica)) return false;
        return agoraNaClinica <= data.ToDateTime(inicio).AddMinutes(MinutosDepoisParaAvisarAtraso);
    }

    /// <summary>"Confirmar presença": a consulta de hoje (antes do horário) ou futura, ainda só marcada.</summary>
    public static bool PodeConfirmar(DateOnly data, TimeOnly inicio, SituacaoDoAgendamento situacao, bool semHorario, DateTime agoraNaClinica) =>
        !semHorario && situacao == SituacaoDoAgendamento.Agendado && data.ToDateTime(inicio) > agoraNaClinica;

    /// <summary>
    /// A vez de quem já teve a chegada registrada. A posição vem da MESMA ordem sugerida da recepção (<see cref="RegrasDaFila.OrdemSugerida"/>:
    /// horário, prioridade legal, ordem de chegada). A espera estimada soma o que falta do atendimento em curso com a duração marcada
    /// de quem está antes; nunca é menor do que o tempo até o próprio horário nem do que o atraso previsto que o profissional avisou.
    /// Arredonda para cima de 5 em 5 minutos. Nulo quando o paciente não está na espera.
    /// </summary>
    /// <param name="restanteDoAtendimentoEmCurso">Minutos que faltam do atendimento em curso com o profissional (0 se não há).</param>
    /// <param name="atrasoPrevisto">O atraso que o profissional avisou para este horário (imprevisto aberto), em minutos depois do horário.</param>
    public static VezEstimada? Vez(Guid agendamentoId, IReadOnlyCollection<EsperaParaAVez> esperandoOProfissional, int restanteDoAtendimentoEmCurso,
        int? atrasoPrevisto, DateTime agoraNaClinica)
    {
        ArgumentNullException.ThrowIfNull(esperandoOProfissional);
        var eu = esperandoOProfissional.FirstOrDefault(e => e.AgendamentoId == agendamentoId);
        if (eu is null) return null;
        var agora = TimeOnly.FromDateTime(agoraNaClinica);
        var ordem = RegrasDaFila.OrdemSugerida(
            esperandoOProfissional.Select(e => new EsperaNaFila(e.AgendamentoId, Guid.Empty, e.ChegouEm, e.Inicio, e.SemHorario, e.Nivel)), agora);
        var minha = ordem.First(o => o.AgendamentoId == agendamentoId).Posicao;
        var antes = ordem.Where(o => o.Posicao < minha).Select(o => o.AgendamentoId).ToHashSet();
        var minutos = Math.Max(0, restanteDoAtendimentoEmCurso) + esperandoOProfissional.Where(e => antes.Contains(e.AgendamentoId)).Sum(e => Math.Max(0, e.DuracaoEmMinutos));
        if (!eu.SemHorario)
        {
            var ateOHorario = (int)Math.Ceiling((eu.Inicio.ToTimeSpan() - agora.ToTimeSpan()).TotalMinutes);
            minutos = Math.Max(minutos, ateOHorario);
            if (atrasoPrevisto is { } atraso and > 0) minutos = Math.Max(minutos, ateOHorario + atraso);
        }

        return new VezEstimada(antes.Count, Math.Max(0, (int)Math.Ceiling(minutos / 5.0) * 5));
    }

    /// <summary>A frase da vez no portal: "2 pessoas antes de você · cerca de 25 min".</summary>
    public static string FraseDaVez(VezEstimada vez)
    {
        ArgumentNullException.ThrowIfNull(vez);
        var antes = vez.PessoasAntes switch
        {
            0 => "Você é a próxima pessoa",
            1 => "1 pessoa antes de você",
            _ => $"{vez.PessoasAntes} pessoas antes de você",
        };
        return vez.MinutosEstimados <= 0 ? $"{antes} · em instantes" : $"{antes} · cerca de {vez.MinutosEstimados} min";
    }

    /// <summary>O selo da linha na Recepção do dia para o atraso avisado.</summary>
    public static string SeloDoAtraso(int minutos) => $"Avisou atraso de {minutos} min";
}
