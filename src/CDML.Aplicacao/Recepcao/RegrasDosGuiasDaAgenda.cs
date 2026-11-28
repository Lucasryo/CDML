using System.Globalization;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// Os guias da agenda da rodada v88 (dono, 28/11/2026: "colocar como guia"): Remarcar, Encaixe / chegou sem horário e Bloquear
/// horário ou ausência. Os atos são os serviços de sempre (RemarcarAsync, MarcarAsync, ChegadaSemHorarioAsync, BloquearAsync,
/// AvisarAusenciaAsync); aqui fica só o que os guias decidem por conta própria: o turno do horário, a mensagem de remarcação, a
/// espera estimada e a ordem da fila menor, os motivos em pílulas e quem o bloqueio alcança.
/// </summary>
public static class RegrasDosGuiasDaAgenda
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os motivos de sempre, antes dos recentes da clínica (as pílulas do passo 2 do bloqueio).</summary>
    public static readonly IReadOnlyList<string> MotivosDePartida = ["Congresso", "Férias", "Consulta médica", "Compromisso pessoal", "Manutenção da sala"];

    /// <summary>Quantas pílulas de motivo o passo mostra (as de partida mais as recentes, sem repetir).</summary>
    public const int PilulasDeMotivo = 6;

    /// <summary>O mesmo turno do horário (a regra da lista de espera): manhã antes do meio-dia, tarde até as 18h, noite depois.</summary>
    public static PeriodoDoDia Turno(TimeOnly hora) => hora.Hour < 12 ? PeriodoDoDia.Manha : hora.Hour < 18 ? PeriodoDoDia.Tarde : PeriodoDoDia.Noite;

    /// <summary>"manhã", "tarde" ou "noite", para a sugestão ("mesmo turno: manhã").</summary>
    public static string NomeDoTurno(TimeOnly hora) => Turno(hora) switch
    {
        PeriodoDoDia.Manha => "manhã",
        PeriodoDoDia.Tarde => "tarde",
        _ => "noite",
    };

    /// <summary>
    /// A mensagem pronta da remarcação (o guia mostra e copia; nada é enviado daqui): o primeiro nome, a clínica, o profissional, o
    /// horário de antes e o novo.
    /// </summary>
    public static string MensagemDeRemarcacao(string paciente, string? clinica, string profissional, DateOnly deData, TimeOnly deHora, DateOnly paraData, TimeOnly paraHora)
    {
        ArgumentNullException.ThrowIfNull(paciente);
        var primeiro = paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? paciente;
        // A clínica assina no fim (o nome dela nem sempre aceita "na" ou "no" antes).
        var assinatura = string.IsNullOrWhiteSpace(clinica) ? string.Empty : $" {clinica.Trim()}";
        return $"Olá, {primeiro}! Seu horário com {profissional} mudou: era {Dia(deData)} às {Hora(deHora)} e agora é "
            + $"{Dia(paraData)} às {Hora(paraHora)}. Se não puder vir, responda esta mensagem.{assinatura}";
    }

    /// <summary>
    /// A espera estimada, em minutos, de quem entra agora na fila do profissional: quem já está esperando vezes a duração da consulta
    /// dele. É estimativa (a tela diz "cerca de"); sem duração cadastrada, 30 minutos.
    /// </summary>
    public static int EsperaEstimada(int naFrente, int duracaoEmMinutos) => Math.Max(naFrente, 0) * (duracaoEmMinutos > 0 ? duracaoEmMinutos : 30);

    /// <summary>A fila menor primeiro (menos gente esperando, depois a espera menor), e o nome para desempatar.</summary>
    public static IReadOnlyList<FilaDoProfissional> PelaFilaMenor(IEnumerable<FilaDoProfissional> filas) =>
        [.. filas.OrderBy(f => f.NaFrente).ThenBy(f => f.EsperaEmMinutos).ThenBy(f => f.Nome, StringComparer.Create(PtBr, true))];

    /// <summary>
    /// As pílulas de motivo: as de partida e os motivos que a clínica já usou (os mais recentes primeiro), sem repetir (sem olhar
    /// maiúscula), no máximo <see cref="PilulasDeMotivo"/>.
    /// </summary>
    public static IReadOnlyList<string> Motivos(IEnumerable<string?> recentes)
    {
        var lista = new List<string>();
        foreach (var m in MotivosDePartida.Concat(recentes.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r!.Trim())))
        {
            if (lista.Count >= PilulasDeMotivo) break;
            if (!lista.Contains(m, StringComparer.OrdinalIgnoreCase)) lista.Add(m);
        }

        return lista;
    }

    /// <summary>
    /// Quem o bloqueio alcança: os horários ainda em aberto (agendado ou confirmado) do profissional (ou de todos, no da clínica
    /// toda) nos dias do bloqueio e, com horas, os que cruzam o intervalo. Na ordem do dia e da hora.
    /// </summary>
    public static IReadOnlyList<AgendamentoNaTela> Afetados(IEnumerable<AgendamentoNaTela> agendamentos, Guid? profissionalId, DateOnly de, DateOnly? ate,
        TimeOnly? horaDe, TimeOnly? horaAte)
    {
        var fim = ate ?? de;
        return [.. agendamentos
            .Where(a => a.Aberto && !a.SemHorario && a.Data >= de && a.Data <= fim && (profissionalId is null || a.ProfissionalId == profissionalId))
            .Where(a => horaDe is not { } hd || horaAte is not { } ha || (a.Inicio < ha && a.Fim > hd))
            .DistinctBy(a => a.AgendamentoId)
            .OrderBy(a => a.Data).ThenBy(a => a.Inicio)];
    }

    /// <summary>Quantos dias o guia lê para achar os afetados (bloqueio maior que isso mostra só os primeiros dias e diz).</summary>
    public const int DiasLidosDosAfetados = 31;

    private static string Dia(DateOnly d) => $"{d.ToString("ddd", PtBr).TrimEnd('.')}, {d.ToString("dd/MM", PtBr)}";

    private static string Hora(TimeOnly h) => h.ToString("HH:mm", PtBr);
}

/// <summary>A fila de um profissional hoje, no passo "com quem" do encaixe.</summary>
/// <param name="PorOrdemDeChegada">Atende por ordem de chegada (Salas e painel): o encaixe entra na fila sem horário.</param>
/// <param name="NaFrente">Quem chegou e espera por ele agora.</param>
/// <param name="EsperaEmMinutos">A espera estimada (<see cref="RegrasDosGuiasDaAgenda.EsperaEstimada"/>).</param>
public sealed record FilaDoProfissional(Guid ProfissionalId, string Nome, string? Especialidade, bool PorOrdemDeChegada, int NaFrente, int EsperaEmMinutos, int DuracaoEmMinutos);
