using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Um horário que se quer marcar (ou remarcar), com o que a regra precisa saber dele.</summary>
public sealed record HorarioPedido(Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, int DuracaoEmMinutos, bool Encaixe, Guid? IgnorarAgendamentoId = null)
{
    public TimeOnly Fim => Inicio.AddMinutes(DuracaoEmMinutos);
}

/// <summary>Uma carteirinha do paciente no convênio, como a regra do aviso precisa.</summary>
public sealed record CarteirinhaParaAviso(Guid ConvenioId, string Numero, DateOnly? Validade, bool Ativa);

/// <summary>
/// As regras de marcar na agenda, num lugar só (UX, DX: uma regra, um lugar, um teste): sem horário no passado, sem marcar em
/// bloqueio nem feriado, dentro da grade do profissional (fora dela, só encaixe) e sem dois agendamentos no mesmo horário do
/// profissional (exceto encaixe, que é marcado por cima de propósito). Convênio sem carteirinha válida na data só AVISA: a
/// recepção decide.
/// </summary>
public static class RegrasDaAgenda
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Recusa com a frase (e o campo) quando o horário não pode ser marcado.</summary>
    /// <param name="agoraNaClinica">A hora de agora no fuso da clínica.</param>
    /// <param name="feriado">O nome do feriado na data, se for feriado no calendário da clínica.</param>
    public static void Conferir(HorarioPedido pedido, AgendaDoProfissional? agenda, IEnumerable<Agendamento> doProfissionalNoDia,
        IEnumerable<BloqueioDaAgenda> bloqueios, string? feriado, DateTime agoraNaClinica)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(doProfissionalNoDia);
        ArgumentNullException.ThrowIfNull(bloqueios);
        if (pedido.Data.ToDateTime(pedido.Inicio) < agoraNaClinica.AddSeconds(-agoraNaClinica.Second))
        {
            throw new RegraVioladaException("Este horário já passou: escolha um horário a partir de agora.", "inicio");
        }

        if (feriado is not null)
        {
            throw new RegraVioladaException($"{pedido.Data.ToString("dd/MM", PtBr)} é feriado ({feriado}): a clínica não atende.", "data");
        }

        if (bloqueios.FirstOrDefault(b => b.Cobre(pedido.ProfissionalId, pedido.Data, pedido.Inicio, pedido.Fim)) is { } bloqueio)
        {
            throw new RegraVioladaException($"Agenda bloqueada neste horário ({bloqueio.Motivo}). Escolha outro horário.", "inicio");
        }

        if (pedido.Encaixe)
        {
            return;
        }

        if (agenda is null)
        {
            throw new RegraVioladaException("A clínica ainda não tem horário de funcionamento: configure em Configuração › Horário da clínica, ou marque como encaixe.", "profissional");
        }

        if (!agenda.Atende(pedido.Data, pedido.Inicio, pedido.Fim))
        {
            throw new RegraVioladaException("Fora do horário da clínica neste dia: escolha um horário em que a clínica está aberta, ou marque como encaixe.", "inicio");
        }

        if (doProfissionalNoDia.FirstOrDefault(a => a.Id != pedido.IgnorarAgendamentoId && a.Ocupa && a.Data == pedido.Data
                && a.Inicio < pedido.Fim && a.Fim > pedido.Inicio) is { } outro)
        {
            throw new RegraVioladaException($"Já há um paciente às {outro.Inicio.ToString("HH:mm", PtBr)} com este profissional. Escolha outro horário, ou marque como encaixe.", "inicio");
        }
    }

    /// <summary>
    /// v98 (pedido da cliente, 30/11/2026): o horário digitado (09:15, 10:45) só é ENCAIXE quando precisa ser: sem horário da
    /// clínica, fora dele, ou por cima de outro paciente do mesmo profissional (do início até o início mais a duração). Fora do passo
    /// da grade, num horário vago dentro do expediente, é horário normal. Encaixes já gravados não mudam.
    /// </summary>
    public static bool PrecisaDeEncaixe(HorarioPedido pedido, AgendaDoProfissional? agenda, IEnumerable<Agendamento> doProfissionalNoDia)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(doProfissionalNoDia);
        return agenda is null || !agenda.Atende(pedido.Data, pedido.Inicio, pedido.Fim)
            || doProfissionalNoDia.Any(a => a.Id != pedido.IgnorarAgendamentoId && a.Ocupa && a.Data == pedido.Data && a.Inicio < pedido.Fim && a.Fim > pedido.Inicio);
    }

    /// <summary>
    /// O aviso do convênio sem carteirinha válida na data (nulo quando está tudo certo, ou é particular). Não recusa: a recepção
    /// decide (às vezes o paciente traz a carteirinha nova no dia).
    /// </summary>
    public static string? AvisoDeCarteirinha(Guid? convenioId, IEnumerable<CarteirinhaParaAviso> carteirinhas, DateOnly data)
    {
        ArgumentNullException.ThrowIfNull(carteirinhas);
        if (convenioId is not { } convenio)
        {
            return null;
        }

        var ativas = carteirinhas.Where(c => c.ConvenioId == convenio && c.Ativa).ToList();
        if (ativas.Count == 0)
        {
            return "O paciente não tem carteirinha cadastrada neste convênio: peça a carteirinha na chegada.";
        }

        if (ativas.Any(c => c.Validade is null || c.Validade >= data))
        {
            return null;
        }

        var ultima = ativas.Max(c => c.Validade!.Value);
        return $"A carteirinha venceu em {ultima.ToString("dd/MM/yyyy", PtBr)}, antes do atendimento: peça a carteirinha nova na chegada.";
    }

    /// <summary>A carteirinha ativa mais recente no convênio que vale na data (ou, sem nenhuma válida, a mais recente).</summary>
    public static CarteirinhaParaAviso? CarteirinhaDoDia(Guid convenioId, IEnumerable<CarteirinhaParaAviso> carteirinhas, DateOnly data)
    {
        ArgumentNullException.ThrowIfNull(carteirinhas);
        var ativas = carteirinhas.Where(c => c.ConvenioId == convenioId && c.Ativa).ToList();
        return ativas.Where(c => c.Validade is null || c.Validade >= data).OrderByDescending(c => c.Validade ?? DateOnly.MaxValue).FirstOrDefault()
            ?? ativas.OrderByDescending(c => c.Validade).FirstOrDefault();
    }

    /// <summary>Os horários livres da grade no dia (sem agendamento que ocupe, sem bloqueio e, hoje, só os que ainda não passaram).</summary>
    public static IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> HorariosLivres(AgendaDoProfissional? agenda, DateOnly data, IEnumerable<Agendamento> doProfissionalNoDia,
        IEnumerable<BloqueioDaAgenda> bloqueios, string? feriado, DateTime agoraNaClinica)
    {
        ArgumentNullException.ThrowIfNull(doProfissionalNoDia);
        ArgumentNullException.ThrowIfNull(bloqueios);
        if (agenda is null || feriado is not null)
        {
            return [];
        }

        var ocupados = doProfissionalNoDia.Where(a => a.Ocupa && a.Data == data).ToList();
        var bs = bloqueios.ToList();
        return agenda.Horarios(data)
            .Where(h => data.ToDateTime(h.Inicio) >= agoraNaClinica.AddSeconds(-agoraNaClinica.Second))
            .Where(h => !bs.Any(b => b.Cobre(agenda.Id, data, h.Inicio, h.Fim)))
            .Where(h => !ocupados.Any(a => a.Inicio < h.Fim && a.Fim > h.Inicio))
            .ToList();
    }
}
