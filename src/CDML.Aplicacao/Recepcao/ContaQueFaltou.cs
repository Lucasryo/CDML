using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v104 (dono, 02/12/2026: "hoje 11 particulares e só 8 contas vencendo"): a conta prevista do particular que não nasceu na
/// marcação (marcado antes de o preço existir, ou importado sem tipo e depois corrigido) nasce quando o preço passa a existir. A
/// regra de cada horário é a de <see cref="ContaDoAgendamento.LancarSeFaltarSemSalvarAsync"/>; aqui, a passada por um período:
/// <list type="bullet">
/// <item>toda leitura da fila de hoje por quem recebe no balcão (<see cref="ConsultasDaRecepcao"/>); quem só vê, só lê;</item>
/// <item>a passada na subida e às 00h05 (<see cref="IContaQueFaltou"/>): de hoje em diante, nunca o passado nem o cancelado.</item>
/// </list>
/// Idempotente: quem já tem conta (inclusive cancelada à mão) fica como está; rodar de novo não lança nada.
/// </summary>
public static class ContaQueFaltou
{
    /// <summary>Lança, sem duplicar, as contas que faltam no período e salva uma vez. Devolve quantas lançou.</summary>
    public static async Task<int> LancarAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly? ate, Autor autor, DateTimeOffset agora, DateOnly hoje,
        ContaDoAgendamento.Trilha auditar, string quando, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        // Só os ids primeiro (a passada olha o futuro inteiro); a entidade, só de quem não tem conta.
        var ativos = await dados.ListarAsync(dados.Ler<Agendamento>()
            .Where(a => a.ConvenioId == null && a.Data >= de && (ate == null || a.Data <= ate)
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado
                    || a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento))
            .Select(a => a.Id), ct).ConfigureAwait(false);
        if (ativos.Count == 0) return 0;
        var chaves = ativos.Select(ServicoDoBalcao.ChaveDoAtendimento).ToList();
        var comConta = (await dados.ListarAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem))
            .Select(t => t.ChaveDeOrigem!), ct).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var semConta = ativos.Where(id => !comConta.Contains(ServicoDoBalcao.ChaveDoAtendimento(id))).ToList();
        if (semConta.Count == 0) return 0;

        var lancadas = 0;
        foreach (var a in await dados.ListarAsync(dados.Consultar<Agendamento>().Where(a => semConta.Contains(a.Id)), ct).ConfigureAwait(false))
        {
            if (await ContaDoAgendamento.LancarSeFaltarSemSalvarAsync(dados, a, autor, agora, hoje, auditar, quando, ct).ConfigureAwait(false) is not null) lancadas++;
        }

        if (lancadas > 0) await dados.SalvarAsync(ct).ConfigureAwait(false);
        return lancadas;
    }
}

/// <summary>A passada das contas que faltam (a tarefa da subida e das 00h05).</summary>
public interface IContaQueFaltou
{
    /// <summary>De hoje em diante: os particulares ativos sem conta e com preço agora ganham a conta prevista. Devolve quantas.</summary>
    Task<Resultado<int>> LancarDeHojeEmDianteAsync(CancellationToken ct = default);

    /// <summary>v105: cancela os extras sem procedimento e sem pagamento (<see cref="ProcedimentosACobrar.CancelarExtrasSemProcedimentoAsync"/>).</summary>
    Task<Resultado<int>> CancelarExtrasSemProcedimentoAsync(CancellationToken ct = default);
}

public sealed class ServicoDaContaQueFaltou(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IContaQueFaltou
{
    public Task<Resultado<int>> LancarDeHojeEmDianteAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao,
            () => ContaQueFaltou.LancarAsync(Dados, Hoje, null, Autor, Agora, Hoje, Trilha, "na passada diária", ct), ct);

    public Task<Resultado<int>> CancelarExtrasSemProcedimentoAsync(CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, () => ProcedimentosACobrar.CancelarExtrasSemProcedimentoAsync(Dados, Autor, Agora, Trilha, ct), ct);
}
