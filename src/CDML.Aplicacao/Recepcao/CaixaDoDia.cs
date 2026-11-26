using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>O fechamento automático do dia (caixa simples, 26/11/2026): sem tela, chamado pela tarefa em segundo plano às 00h05.</summary>
public interface IFechamentoAutomatico
{
    /// <summary>
    /// Fecha, sem contagem, toda sessão de caixa ainda aberta de dia ANTERIOR a hoje (relógio de Brasília), inclusive as abertas à
    /// mão em produção. Idempotente. Trilha "caixa.fechamento-automatico". Devolve quantas fechou.
    /// </summary>
    Task<int> FecharDiasAnterioresAsync(CancellationToken ct = default);
}

/// <summary>
/// Caixa simples (dono, 26/11/2026: "apenas entrada e saída, sem isso de caixa; fechamento automático diariamente"). Por baixo, o
/// modelo fica: o dinheiro do balcão entra numa sessão INTERNA do dia na gaveta "Caixa da recepção" (criada sozinha, sem contagem e
/// sem operador; quem lançou fica em cada movimento), e o dia fecha sozinho (<see cref="FecharDiasAnterioresAsync"/>). A regra, num
/// lugar só: o balcão, a venda de pacote, a saída e o fechamento automático usam estas duas portas.
/// </summary>
public static class CaixaDoDia
{
    public const string NomeDaSessaoDoDia = "Sessão do dia (automática)";
    public const string AcaoDaSessaoDoDia = "caixa.sessao-do-dia";
    public const string AcaoDoFechamentoAutomatico = "caixa.fechamento-automatico";

    public delegate void Trilha(string acao, string entidade, Guid? id, string resumo, string? motivo);

    /// <summary>
    /// A sessão do dia na gaveta (a primeira ativa), sem salvar: a aberta de hoje sem operador, ou uma nova. A sessão de outro dia
    /// ou a aberta à mão (com operador) fecha sozinha antes, com a trilha. Sem gaveta, nulo (quem chama garante os padrões antes).
    /// </summary>
    public static async Task<(SessaoDeCaixa? Sessao, bool Mudou)> GarantirAsync(IDadosDoFinanceiro dados, DateOnly hoje, DateTimeOffset agora, Trilha trilha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(trilha);
        var gaveta = await dados.PrimeiroAsync(dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa).OrderBy(c => c.CriadaEm), ct)
            .ConfigureAwait(false);
        if (gaveta is null) return (null, false);

        var mudou = false;
        // Todas as sessões abertas, de qualquer conta: a de outro dia, a aberta à mão e a que ficou numa gaveta desativada fecham
        // sozinhas (achado do Qualidade, 26/11/2026: a sessão do dia numa gaveta desativada recusava o recebimento). Só fica a do dia
        // na gaveta ativa; conta desativada nunca recebe sessão nova.
        var abertas = await dados.ListarAsync(dados.Consultar<SessaoDeCaixa>().Where(s => s.FechadaEm == null), ct).ConfigureAwait(false);
        SessaoDeCaixa? doDia = null;
        foreach (var s in abertas)
        {
            if (s.ContaFinanceiraId == gaveta.Id && s.DoDia && s.DataDeAbertura == hoje && doDia is null)
            {
                doDia = s;
                continue;
            }

            mudou |= await FecharAsync(dados, s, agora, trilha, ct).ConfigureAwait(false);
        }

        if (doDia is not null) return (doDia, mudou);
        var saldo = gaveta.SaldoInicial + await dados.SomarAsync(dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == gaveta.Id).Select(m => m.Valor), ct).ConfigureAwait(false);
        var nova = SessaoDeCaixa.Abrir(gaveta.Id, new Autor(null, NomeDaSessaoDoDia), saldo, saldo, null, hoje, agora);
        dados.Adicionar(nova);
        trilha(AcaoDaSessaoDoDia, nameof(SessaoDeCaixa), nova.Id, $"Sessão do dia {hoje:dd/MM/yyyy} aberta sozinha na gaveta {gaveta.Nome} (sem contagem)", null);
        return (nova, true);
    }

    /// <summary>
    /// O fechamento automático: toda sessão aberta de dia ANTERIOR a <paramref name="hoje"/> (de qualquer gaveta, inclusive as abertas
    /// à mão em produção) fecha sem contagem, com a trilha. Idempotente. Não salva; devolve quantas fechou.
    /// </summary>
    public static async Task<int> FecharDiasAnterioresAsync(IDadosDoFinanceiro dados, DateOnly hoje, DateTimeOffset agora, Trilha trilha, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var antigas = await dados.ListarAsync(dados.Consultar<SessaoDeCaixa>().Where(s => s.FechadaEm == null && s.DataDeAbertura < hoje), ct).ConfigureAwait(false);
        var fechadas = 0;
        foreach (var s in antigas)
        {
            if (await FecharAsync(dados, s, agora, trilha, ct).ConfigureAwait(false)) fechadas++;
        }

        return fechadas;
    }

    private static async Task<bool> FecharAsync(IDadosDoFinanceiro dados, SessaoDeCaixa s, DateTimeOffset agora, Trilha trilha, CancellationToken ct)
    {
        var conta = await dados.PrimeiroAsync(dados.Ler<ContaFinanceira>().Where(c => c.Id == s.ContaFinanceiraId), ct).ConfigureAwait(false);
        var saldo = (conta?.SaldoInicial ?? 0m) + await dados.SomarAsync(dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == s.ContaFinanceiraId).Select(m => m.Valor), ct)
            .ConfigureAwait(false);
        if (!s.FecharAutomaticamente(saldo, agora)) return false;

        // O turno do balcão da mesma sessão (as abertas à mão antes do caixa simples) fecha junto, sem contagem.
        if (await dados.PrimeiroAsync(dados.Consultar<CaixaDoBalcao>().Where(c => c.Id == s.Id), ct).ConfigureAwait(false) is { } turno)
        {
            turno.FecharAutomaticamente(new ContagemDoCaixa(saldo, 0m, 0m, 0m), agora);
        }

        trilha(AcaoDoFechamentoAutomatico, nameof(SessaoDeCaixa), s.Id,
            $"Fechamento automático da sessão de {s.DataDeAbertura:dd/MM/yyyy} ({s.OperadorNome}) na conta {conta?.Nome}, sem contagem; saldo {Dinheiro.Formatar(saldo)}",
            null);
        return true;
    }
}
