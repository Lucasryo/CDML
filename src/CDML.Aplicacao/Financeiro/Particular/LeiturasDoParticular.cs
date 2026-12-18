using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

// ═════════════ O dia do particular (o Início da clínica popular) ═════════════

/// <summary>O que entrou no balcão no dia, por forma. Cartão soma débito e crédito (os dois também vêm separados).</summary>
public sealed record RecebidoNoDia(decimal Total, decimal Dinheiro, decimal Pix, decimal Cartao, decimal CartaoDeDebito, decimal CartaoDeCredito, int Recebimentos);

/// <summary>Uma gaveta (caixa em espécie) no dia: aberta agora (por quem, desde quando) ou fechada hoje.</summary>
public sealed record CaixaNoDia(Guid ContaId, string Gaveta, bool Aberto, string? Operador, DateTimeOffset? AbertoEm, DateTimeOffset? FechadoEm);

/// <summary>
/// As gavetas e o que o financeiro tem a fazer nelas: <see cref="ParaConferir"/> fechamentos do balcão ainda não conferidos.
/// <see cref="AlgumAberto"/> responde "o caixa do dia está aberto?".
/// </summary>
public sealed record CaixasDoDia(IReadOnlyList<CaixaNoDia> Gavetas, int ParaConferir)
{
    public bool AlgumAberto => Gavetas.Any(g => g.Aberto);
}

/// <summary>
/// Os atendimentos particulares do dia (sem convênio, sem os cancelados). <see cref="Pagos"/>: com recebimento no balcão;
/// <see cref="EmAberto"/>: já chegaram ou foram atendidos e ainda não pagaram; <see cref="APorVir"/>: agendados ou confirmados.
/// </summary>
/// <param name="Aguardando">Chegaram e esperam ser chamados.</param>
/// <param name="EmAtendimento">Estão sendo atendidos agora.</param>
public sealed record AtendimentosDoDia(int Total, int Atendidos, int Pagos, int EmAberto, int Faltas, int APorVir, decimal ValorEmAberto, int Aguardando = 0, int EmAtendimento = 0);

/// <summary>O que os pacientes devem (contas a receber do particular em aberto): pacotes, parcelas e atendimentos fiados.</summary>
/// <param name="VenceHoje">Parcelas dos pacientes que vencem hoje.</param>
public sealed record AReceberDoParticular(TotalComQuantidade EmAberto, TotalComQuantidade Vencido, TotalComQuantidade VenceEm7Dias, int Pacientes, TotalComQuantidade? VenceHoje = null);

/// <summary>O dia do particular, numa leitura só. <see cref="AReceberDeConvenios"/> é o bloco secundário do Início.</summary>
public sealed record DiaDoParticular(
    DateOnly Dia,
    RecebidoNoDia Recebido,
    CaixasDoDia Caixas,
    AtendimentosDoDia Atendimentos,
    AReceberDoParticular AReceber,
    TotalComQuantidade AReceberDeConvenios);

// ═════════════ Indicadores do particular ═════════════

/// <summary>
/// A taxa de faltas, num lugar só (Indicadores e Relatórios): faltas sobre o que estava marcado e se resolveu (atendidos +
/// faltas), em percentual com uma casa, meio para longe do zero; nulo sem nada marcado. Cancelado não entra.
/// </summary>
public static class TaxaDeFaltas
{
    public static decimal? De(int atendidos, int faltas) =>
        atendidos + faltas == 0 ? null : Math.Round(faltas * 100m / (atendidos + faltas), 1, MidpointRounding.AwayFromZero);
}

public sealed record ProfissionalNoPeriodo(Guid ProfissionalId, string Nome, int Atendimentos, int Faltas, decimal Recebido)
{
    /// <summary>Faltas sobre o que estava marcado (atendidos + faltas), em percentual com uma casa; nulo sem nada marcado.</summary>
    public decimal? TaxaDeFaltas => Particular.TaxaDeFaltas.De(Atendimentos, Faltas);
}

public sealed record DiaNoPeriodo(DateOnly Dia, int Atendimentos, int Faltas, decimal Recebido);

/// <summary>
/// Indicadores do particular num período: <see cref="TicketMedio"/> = recebido no balcão ÷ recebimentos (nulo sem recebimento);
/// atendimentos e faltas por profissional e por dia (todos os dias do período, inclusive os zerados).
/// </summary>
public sealed record IndicadoresDoParticular(
    DateOnly Inicio,
    DateOnly Fim,
    decimal Recebido,
    int Recebimentos,
    decimal? TicketMedio,
    int Atendimentos,
    int Faltas,
    decimal? TaxaDeFaltas,
    IReadOnlyList<ProfissionalNoPeriodo> PorProfissional,
    IReadOnlyList<DiaNoPeriodo> PorDia);

/// <summary>As leituras do particular para o Início e para a Análise. Só leitura; pede Financeiro.Ver.</summary>
public interface ILeiturasDoParticular
{
    /// <summary>O dia do particular (padrão: hoje).</summary>
    Task<DiaDoParticular> DiaAsync(DateOnly? dia = null, CancellationToken ct = default);

    /// <summary>Indicadores do período (as duas datas inclusive, até 366 dias).</summary>
    Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);

    /// <summary>O que entrou no balcão entre as datas (inclusive), por forma: a mesma conta do Início, para um período.</summary>
    Task<RecebidoNoDia> RecebidoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default);
}

/// <summary>
/// O particular visto pelo financeiro: lê o que o balcão gravou (recebimentos e caixas), a agenda (atendimentos e faltas) e
/// as contas a receber dos pacientes. Atendimento particular é o que não tem convênio; cancelado não conta.
/// </summary>
public sealed class LeiturasDoParticular(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), ILeiturasDoParticular
{
    public const int MaximoDeDias = 366;

    public async Task<DiaDoParticular> DiaAsync(DateOnly? dia = null, CancellationToken ct = default)
    {
        ExigirVer();
        var d = dia ?? Hoje;
        var recebido = await RecebidoNoPeriodoAsync(d, d, ct).ConfigureAwait(false);
        var caixas = await CaixasAsync(d, ct).ConfigureAwait(false);
        var atendimentos = await AtendimentosAsync(d, ct).ConfigureAwait(false);
        var aReceber = await AReceberAsync(d, ct).ConfigureAwait(false);
        var convenios = await TotalAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados))
            .Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Convenio), ct).ConfigureAwait(false);
        return new DiaDoParticular(d, recebido, caixas, atendimentos, aReceber, convenios);
    }

    public async Task<IndicadoresDoParticular> IndicadoresAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        ExigirVer();
        if (fim < inicio)
        {
            (inicio, fim) = (fim, inicio);
        }

        if (fim.DayNumber - inicio.DayNumber + 1 > MaximoDeDias)
        {
            throw new ArgumentOutOfRangeException(nameof(fim), $"O período vai até {MaximoDeDias} dias.");
        }

        // v106: o comprovante vale pelo que sobrou das devoluções de parte (o Desconto aqui leva o desconto e o devolvido).
        var recebimentos = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.Data >= inicio && r.Data <= fim && r.EstornadoEm == null)
            .Select(r => new { r.Data, r.AgendamentoId, r.Valor, Desconto = r.Desconto + (Dados.Ler<DevolucaoNoBalcao>().Where(d => d.RecebimentoId == r.Id).Sum(d => (decimal?)d.Valor) ?? 0m) }), ct)
            .ConfigureAwait(false);
        // D070: a mesma regra dos Relatórios (Analise.RegraDosAtendimentos), aqui só o particular.
        var agendamentos = await Dados.ListarAsync(CDML.Aplicacao.Analise.RegraDosAtendimentos.Resolvidos(CDML.Aplicacao.Analise.RegraDosAtendimentos.SoParticular(
                CDML.Aplicacao.Analise.RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), inicio, fim)))
            .Select(a => new { a.Id, a.Data, a.ProfissionalId, a.Situacao }), ct).ConfigureAwait(false);
        // v122 (R2-1): o recebido de cada profissional é o do RDO (EntradasDoAtendimento): o balcão e a conta do atendimento baixada
        // pelo Financeiro, pelo atendimento de qualquer data, até hoje (o que tem data à frente ainda não entrou).
        var recebidoPorProfissional = await RecebidoPorProfissionalAsync(Dados, inicio, fim < Hoje ? fim : Hoje, null, ct).ConfigureAwait(false);
        var ids = agendamentos.Select(a => a.ProfissionalId).Concat(recebidoPorProfissional.Keys).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);

        var totalRecebido = recebimentos.Sum(r => r.Valor - r.Desconto);
        var atendidos = agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Atendido);
        var faltas = agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou);
        var porProfissional = agendamentos.Select(a => a.ProfissionalId).Concat(recebidoPorProfissional.Keys).Distinct()
            .Select(id => new ProfissionalNoPeriodo(id, nomes.GetValueOrDefault(id, "Profissional"),
                agendamentos.Count(a => a.ProfissionalId == id && a.Situacao == SituacaoDoAgendamento.Atendido),
                agendamentos.Count(a => a.ProfissionalId == id && a.Situacao == SituacaoDoAgendamento.Faltou),
                recebidoPorProfissional.GetValueOrDefault(id)))
            .OrderByDescending(p => p.Atendimentos).ThenBy(p => p.Nome, StringComparer.Ordinal).ToList();
        var porDia = new List<DiaNoPeriodo>();
        for (var d = inicio; d <= fim; d = d.AddDays(1))
        {
            porDia.Add(new DiaNoPeriodo(d, agendamentos.Count(a => a.Data == d && a.Situacao == SituacaoDoAgendamento.Atendido),
                agendamentos.Count(a => a.Data == d && a.Situacao == SituacaoDoAgendamento.Faltou), recebimentos.Where(r => r.Data == d).Sum(r => r.Valor - r.Desconto)));
        }

        return new IndicadoresDoParticular(inicio, fim, totalRecebido, recebimentos.Count,
            recebimentos.Count == 0 ? null : Dinheiro.Arredondar(totalRecebido / recebimentos.Count),
            atendidos, faltas, TaxaDeFaltas.De(atendidos, faltas),
            porProfissional, porDia);
    }

    public Task<RecebidoNoDia> RecebidoAsync(DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        ExigirVer();
        return fim < inicio ? RecebidoNoPeriodoAsync(fim, inicio, ct) : RecebidoNoPeriodoAsync(inicio, fim, ct);
    }

    /// <summary>
    /// v122 (R2-1): o recebido por profissional, a conta da tabela "Produção por profissional" do RDO: as entradas do balcão e de
    /// fora do balcão ligadas a um atendimento, com o estorno abatendo, pelo profissional do atendimento. O que não tem atendimento
    /// (venda de pacote, outra receita) não é de ninguém. Os Indicadores e a Produção da Gestão leem daqui.
    /// </summary>
    public static async Task<Dictionary<Guid, decimal>> RecebidoPorProfissionalAsync(IDadosDoFinanceiro dados, DateOnly de, DateOnly ate, Guid? profissionalId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (ate < de) return [];
        var entradas = await CDML.Aplicacao.Recepcao.EntradasDoAtendimento.DoPeriodoAsync(dados, de, ate, ct).ConfigureAwait(false);
        var ligados = entradas.Where(l => l.AgendamentoId is not null).Select(l => l.AgendamentoId!.Value).Distinct().ToList();
        if (ligados.Count == 0) return [];
        var deQuem = (await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => ligados.Contains(a.Id)).Select(a => new { a.Id, a.ProfissionalId }), ct).ConfigureAwait(false))
            .ToDictionary(a => a.Id, a => a.ProfissionalId);
        return entradas.Where(l => l.AgendamentoId is { } a && deQuem.ContainsKey(a) && (profissionalId is null || deQuem[a] == profissionalId))
            .GroupBy(l => deQuem[l.AgendamentoId!.Value]).ToDictionary(g => g.Key, g => g.Sum(CDML.Aplicacao.Recepcao.EntradasDoAtendimento.Sinal));
    }

    // ───────────── Peças ─────────────

    /// <summary>
    /// O recebido no balcão (caixa simples, 26/11/2026): a mesma conta do "Entrou" da tela Entradas e saídas e do RDO
    /// (<see cref="CDML.Aplicacao.Recepcao.LeituraDasEntradasESaidas"/>): os recebimentos e a venda de pacote pela data, menos os
    /// estornos feitos no período. A quantidade é a de recebimentos (um por comprovante ou venda).
    /// </summary>
    private async Task<RecebidoNoDia> RecebidoNoPeriodoAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var linhas = (await CDML.Aplicacao.Recepcao.LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, de, ate, ct).ConfigureAwait(false)).Select(l => l.Lancamento).ToList();
        decimal De(FormaNoBalcao f) => CDML.Aplicacao.Recepcao.LeituraDasEntradasESaidas.Totais(linhas.Where(l => l.Forma == f)).Entrou;
        var debito = De(FormaNoBalcao.CartaoDeDebito);
        var credito = De(FormaNoBalcao.CartaoDeCredito);
        var quantos = linhas.Where(l => l.Tipo == CDML.Aplicacao.Recepcao.TipoDoLancamentoDoDia.Entrada && l.Situacao != CDML.Aplicacao.Recepcao.SituacaoDoLancamento.Estornado)
            .Select(l => l.Id).Distinct().Count();
        return new RecebidoNoDia(CDML.Aplicacao.Recepcao.LeituraDasEntradasESaidas.Totais(linhas).Entrou, De(FormaNoBalcao.Dinheiro), De(FormaNoBalcao.Pix), debito + credito,
            debito, credito, quantos);
    }

    private async Task<CaixasDoDia> CaixasAsync(DateOnly dia, CancellationToken ct)
    {
        var gavetas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa).OrderBy(c => c.Nome)
            .Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var ids = gavetas.Select(g => g.Id).ToList();
        var sessoes = await Dados.ListarAsync(Dados.Ler<SessaoDeCaixa>().Where(s => ids.Contains(s.ContaFinanceiraId) && (s.FechadaEm == null || s.DataDeAbertura == dia))
            .OrderByDescending(s => s.AbertaEm).Select(s => new { s.ContaFinanceiraId, s.OperadorNome, s.AbertaEm, s.FechadaEm }), ct).ConfigureAwait(false);
        var lista = gavetas.Select(g =>
        {
            var aberta = sessoes.FirstOrDefault(s => s.ContaFinanceiraId == g.Id && s.FechadaEm == null);
            var ultima = aberta ?? sessoes.FirstOrDefault(s => s.ContaFinanceiraId == g.Id);
            return new CaixaNoDia(g.Id, g.Nome, aberta is not null, ultima?.OperadorNome, ultima?.AbertaEm, aberta is null ? ultima?.FechadaEm : null);
        }).ToList();
        var paraConferir = await Dados.ContarAsync(Dados.Ler<CaixaDoBalcao>().Where(c => c.FechadoEm != null && c.ConferidoEm == null), ct).ConfigureAwait(false);
        return new CaixasDoDia(lista, paraConferir);
    }

    private async Task<AtendimentosDoDia> AtendimentosAsync(DateOnly dia, CancellationToken ct)
    {
        var agendamentos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == dia && a.ConvenioId == null && a.Situacao != SituacaoDoAgendamento.Cancelado)
            .Select(a => new { a.Id, a.Situacao }), ct).ConfigureAwait(false);
        var ids = agendamentos.Select(a => a.Id).ToList();
        var pagos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => ids.Contains(r.AgendamentoId) && r.EstornadoEm == null).Select(r => r.AgendamentoId), ct)
            .ConfigureAwait(false)).ToHashSet();

        // Em aberto: já chegou ou foi atendido e não pagou no balcão. O valor é o saldo da conta do atendimento, quando já existe.
        var emAberto = agendamentos.Where(a => !pagos.Contains(a.Id) && a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido)
            .Select(a => a.Id).ToList();
        var chaves = emAberto.Select(ChaveDoAtendimento).ToList();
        var valorEmAberto = await Dados.SomarAsync(BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados))
            .Join(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem)), p => p.TituloId, t => t.Id, (p, t) => p.Valor - p.ValorBaixado), ct).ConfigureAwait(false);
        return new AtendimentosDoDia(
            agendamentos.Count,
            agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Atendido),
            agendamentos.Count(a => pagos.Contains(a.Id)),
            emAberto.Count,
            agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou),
            agendamentos.Count(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado),
            valorEmAberto,
            agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.Chegou),
            agendamentos.Count(a => a.Situacao == SituacaoDoAgendamento.EmAtendimento));
    }

    private async Task<AReceberDoParticular> AReceberAsync(DateOnly dia, CancellationToken ct)
    {
        var abertas = BaseDeLeitura.Abertas(BaseDeLeitura.Parcelas(Dados)).Where(p => p.Natureza == NaturezaDoTitulo.Receber && p.TipoDeContraparte == TipoDeContraparte.Paciente);
        var em7 = dia.AddDays(7);
        var pacientes = await Dados.ContarAsync(abertas.Select(p => p.ContraparteId).Distinct(), ct).ConfigureAwait(false);
        return new AReceberDoParticular(
            await TotalAsync(abertas, ct).ConfigureAwait(false),
            new TotalComQuantidade(0, 0),   // v115 (dono, 06/12/2026): o paciente paga no ato; não existe conta de paciente vencida
            await TotalAsync(abertas.Where(p => p.Vencimento >= dia && p.Vencimento <= em7), ct).ConfigureAwait(false),
            pacientes,
            await TotalAsync(abertas.Where(p => p.Vencimento == dia), ct).ConfigureAwait(false));
    }

    private async Task<TotalComQuantidade> TotalAsync(IQueryable<ParcelaComTitulo> q, CancellationToken ct)
    {
        var r = await Dados.PrimeiroAsync(q.GroupBy(_ => 1).Select(g => new { Valor = g.Sum(p => p.Valor - p.ValorBaixado), Qtd = g.Count(), Min = g.Min(p => p.Vencimento) }), ct)
            .ConfigureAwait(false);
        return r is null ? new TotalComQuantidade(0, 0) : new TotalComQuantidade(r.Valor, r.Qtd, r.Min);
    }

    /// <summary>A mesma chave que o balcão usa para a conta a receber de um atendimento (ServicoDoBalcao.ChaveDoAtendimento).</summary>
    private static string ChaveDoAtendimento(Guid agendamentoId) => Recepcao.ServicoDoBalcao.ChaveDoAtendimento(agendamentoId);
}
