using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Dominio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O que a tela oferece: o nome do pacote que cobre hoje (para tirar), ou que dá para voltar a usá-lo.</summary>
public sealed record UsoDoPacote(string? Cobre, bool PodeVoltar);

public interface IUsoDoPacoteNoAtendimento
{
    Task<UsoDoPacote> EstadoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.AjustarValorDoAtendimento. A sessão volta (ou não baixa) e a conta nasce pela tabela da forma atual.</summary>
    Task<Resultado> NaoUsarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Recepcao.AjustarValorDoAtendimento. Só enquanto a conta avulsa não tem recebimento: ela sai e o pacote volta a cobrir.</summary>
    Task<Resultado> UsarDeNovoAsync(Guid agendamentoId, CancellationToken ct = default);
}

/// <summary>v114 (decisão do Chefe, 06/12/2026): "Não usar o pacote neste atendimento" e "Usar o pacote de novo", com trilha.</summary>
public sealed class ServicoDoUsoDoPacote(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IUsoDoPacoteNoAtendimento
{
    private const string JaRecebida = "A conta deste atendimento já foi recebida: devolva o recebimento antes de voltar a usar o pacote.";

    public async Task<UsoDoPacote> EstadoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false);
        if (a is null || !a.Vivo || a.ConvenioId is not null || !Usuario.Pode(PermissoesDaRecepcao.AjustarValorDoAtendimento)) return new UsoDoPacote(null, false);
        if (a.SemPacote) return new UsoDoPacote(null, !await RecebidaAsync(agendamentoId, ct).ConfigureAwait(false));
        return new UsoDoPacote((await PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false))?.Nome, false);
    }

    public Task<Resultado> NaoUsarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AjustarValorDoAtendimento, async () =>
        {
            var porque = (motivo ?? string.Empty).Trim();
            if (porque.Length == 0) throw new RegraVioladaException("Diga o motivo.", "motivo");
            var a = await AtendimentoAsync(agendamentoId, ct).ConfigureAwait(false);
            var pacote = await PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Nenhum pacote cobre este atendimento: recarregue a tela.", "pacote");
            a.UsarOPacote(false);
            await SessaoNoAtendimento.DevolverSemSalvarAsync(Dados, a.Id, porque, Autor, Agora, Trilha, ct).ConfigureAwait(false);
            await ContaDoAgendamento.LancarPrevistaSemSalvarAsync(Dados, a, Autor, Agora, Trilha, ct, "sem o pacote", motivo: porque, liberarCancelada: true).ConfigureAwait(false);
            Auditar("recepcao.pacote-nao-usado", nameof(Agendamento), a.Id, $"O pacote {pacote.Nome} não é usado neste atendimento", porque);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> UsarDeNovoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AjustarValorDoAtendimento, async () =>
        {
            var a = await AtendimentoAsync(agendamentoId, ct).ConfigureAwait(false);
            if (!a.SemPacote) throw new RegraVioladaException("Este atendimento já usa o pacote: recarregue a tela.", "pacote");
            if (await RecebidaAsync(agendamentoId, ct).ConfigureAwait(false)) throw new RegraVioladaException(JaRecebida, "pacote");
            var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
            if (await Dados.PrimeiroAsync(Dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct).ConfigureAwait(false) is { } conta)
            {
                conta.Cancelar("O atendimento voltou a usar o pacote", Autor, Agora);
                conta.LiberarChaveDeOrigem();
                Auditar("titulo.cancelado", nameof(Titulo), conta.Id, $"Conta a receber do atendimento cancelada: {conta.Descricao}", "O atendimento voltou a usar o pacote");
            }

            a.UsarOPacote(true);
            // O já atendido não passa de novo pela baixa: a sessão sai aqui, no mesmo salvar.
            if (a.Situacao == SituacaoDoAgendamento.Atendido)
                await SessaoNoAtendimento.BaixarSemSalvarAsync(Dados, a, Hoje, Autor, Agora, Trilha, ct).ConfigureAwait(false);
            Auditar("recepcao.pacote-usado-de-novo", nameof(Agendamento), a.Id, "O atendimento voltou a usar o pacote");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private async Task<Agendamento> AtendimentoAsync(Guid id, CancellationToken ct)
    {
        var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == id), "Horário não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        if (!a.Vivo || a.ConvenioId is not null) throw new RegraVioladaException("Só o particular marcado, na clínica ou atendido usa pacote.", "pacote");
        var mes = a.Data;
        if (await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == mes.Year && f.Mes == mes.Month && f.ReabertoEm == null), ct).ConfigureAwait(false))
            throw new RegraVioladaException($"O mês de {mes:MM/yyyy} já está fechado no Financeiro: peça ao financeiro para reabrir o mês em Fechamento do mês.", "pacote");
        return a;
    }

    private async Task<bool> RecebidaAsync(Guid id, CancellationToken ct)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == id && r.EstornadoEm == null), ct).ConfigureAwait(false)
            || await Dados.ExisteAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null && t.Parcelas.Any(p => p.ValorBaixado != 0)), ct)
                .ConfigureAwait(false);
    }
}
