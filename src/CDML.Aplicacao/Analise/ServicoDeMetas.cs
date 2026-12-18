using System.Globalization;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Aplicacao.Analise;

/// <summary>O pedido de definir (ou alterar) a meta do período que contém <paramref name="DiaDoPeriodo"/>.</summary>
/// <param name="Motivo">Obrigatório quando a meta já existia (alteração); ignorado na primeira definição.</param>
public sealed record NovaMetaDeReceita(TipoDeMeta Tipo, DateOnly DiaDoPeriodo, decimal Valor, string? Motivo);

/// <summary>Uma linha do histórico, como a tela a mostra: de quanto (nulo na definição), para quanto, por quê, quem e quando.</summary>
public sealed record LinhaDoHistoricoDaMeta(decimal? De, decimal Para, string? Motivo, string Por, DateTimeOffset Em);

/// <summary>A meta de um período, com o que o formulário precisa.</summary>
/// <param name="Valor">A meta informada; nula quando a gerência ainda não informou.</param>
/// <param name="Sugestao">A meta do mesmo tipo mais recente ANTES deste período (o formulário a traz preenchida como
/// sugestão, dizendo de quando é); nula quando nunca houve meta desse tipo.</param>
/// <param name="SugestaoDe">O início do período de onde a sugestão veio.</param>
/// <param name="Historico">Da mais recente para a mais antiga.</param>
public sealed record MetaDoPeriodo(TipoDeMeta Tipo, DateOnly Inicio, DateOnly Fim, decimal? Valor, decimal? Sugestao, DateOnly? SugestaoDe,
    IReadOnlyList<LinhaDoHistoricoDaMeta> Historico);

/// <summary>A receita do período de hoje contra a meta dele. <see cref="Progresso"/> é nulo sem meta: nenhum percentual inventado.</summary>
/// <param name="Realizado">O que entrou nas contas no período (a mesma leitura do "Entrou" dos Indicadores).</param>
public sealed record ReceitaSobreAMeta(MetaDoPeriodo Meta, decimal Realizado, ProgressoDaMeta? Progresso);

/// <summary>A meta de receita: a gerência informa, os Indicadores leem, o Início avisa quando falta.</summary>
public interface IServicoDeMetas
{
    /// <summary>Define a meta do período, ou altera a que já existe (com motivo). Meta e histórico entram no mesmo salvamento.</summary>
    Task<Resultado> DefinirAsync(NovaMetaDeReceita pedido, CancellationToken ct = default);

    /// <summary>A meta do período que contém <paramref name="dia"/>, com a sugestão e o histórico.</summary>
    Task<MetaDoPeriodo> MetaDoPeriodoAsync(TipoDeMeta tipo, DateOnly dia, CancellationToken ct = default);

    /// <summary>A receita da semana ou do mês de hoje contra a meta (pede ver o financeiro: a receita é dele).</summary>
    Task<ReceitaSobreAMeta> ReceitaSobreAMetaAsync(TipoDeMeta tipo, CancellationToken ct = default);

    /// <summary>A aba "Receita e meta": realizado contra a meta por semana do mês, ou por mês do trimestre ou do ano.</summary>
    Task<IReadOnlyList<FatiaDaMeta>> RealizadoContraAMetaAsync(PeriodoDaAnalise periodo, CancellationToken ct = default);

    /// <summary>As metas que faltam hoje (<see cref="RegraDoAvisoDeMeta"/>); vazio para quem não pode definir.</summary>
    Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default);
}

/// <summary>
/// O caso de uso da meta. Mora na análise e usa a mesma porta de dados do financeiro (um banco, um salvamento por ato): a
/// meta, a linha do histórico e a trilha de auditoria entram juntas ou nenhuma entra.
/// </summary>
public sealed class ServicoDeMetas(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, ILeiturasDoPainel leituras)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeMetas
{
    public const string FraseSemPermissaoDeDefinir = "Só a gerência informa a meta de receita. Peça ao gestor.";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<Resultado> DefinirAsync(NovaMetaDeReceita pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!Usuario.Pode(PermissoesDaAnalise.DefinirMeta))
        {
            return Resultado.Falha(FraseSemPermissaoDeDefinir, null, MotivoDaFalha.SemPermissao);
        }

        return await ExecutarAsync(PermissoesDaAnalise.DefinirMeta, async () =>
        {
            var (inicio, _) = PeriodoDaMeta.De(pedido.Tipo, pedido.DiaDoPeriodo);
            var existente = await Dados.PrimeiroAsync(Dados.Consultar<MetaDeReceita>().Where(m => m.Tipo == pedido.Tipo && m.Inicio == inicio), ct).ConfigureAwait(false);
            if (existente is null)
            {
                var (meta, historico) = MetaDeReceita.Definir(pedido.Tipo, pedido.DiaDoPeriodo, pedido.Valor, Autor, Agora, Hoje);
                Dados.Adicionar(meta);
                Dados.Adicionar(historico);
                Auditar("meta.definida", nameof(MetaDeReceita), meta.Id, $"Meta {NomeDoPeriodo(meta.Tipo, meta.Inicio, meta.Fim)} definida: {Moeda(meta.Valor)}");
            }
            else
            {
                var anterior = existente.Valor;
                var historico = existente.Alterar(pedido.Valor, pedido.Motivo, Autor, Agora, Hoje);
                Dados.Adicionar(historico);
                Auditar("meta.alterada", nameof(MetaDeReceita), existente.Id,
                    $"Meta {NomeDoPeriodo(existente.Tipo, existente.Inicio, existente.Fim)} alterada de {Moeda(anterior)} para {Moeda(existente.Valor)}", historico.Motivo);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    public async Task<MetaDoPeriodo> MetaDoPeriodoAsync(TipoDeMeta tipo, DateOnly dia, CancellationToken ct = default)
    {
        ExigirVerIndicadores();
        var (inicio, fim) = PeriodoDaMeta.De(tipo, dia);
        var meta = await Dados.PrimeiroAsync(Dados.Ler<MetaDeReceita>().Where(m => m.Tipo == tipo && m.Inicio == inicio), ct).ConfigureAwait(false);
        var anterior = await Dados.PrimeiroAsync(Dados.Ler<MetaDeReceita>().Where(m => m.Tipo == tipo && m.Inicio < inicio).OrderByDescending(m => m.Inicio)
            .Select(m => new { m.Valor, m.Inicio }), ct).ConfigureAwait(false);
        var historico = meta is null
            ? []
            : await Dados.ListarAsync(Dados.Ler<AlteracaoDeMetaDeReceita>().Where(h => h.MetaId == meta.Id).OrderByDescending(h => h.Em)
                .Select(h => new LinhaDoHistoricoDaMeta(h.ValorAnterior, h.ValorNovo, h.Motivo, h.PorNome, h.Em)), ct).ConfigureAwait(false);
        return new MetaDoPeriodo(tipo, inicio, fim, meta?.Valor, anterior?.Valor, anterior?.Inicio, historico);
    }

    public async Task<ReceitaSobreAMeta> ReceitaSobreAMetaAsync(TipoDeMeta tipo, CancellationToken ct = default)
    {
        ExigirVer();
        var meta = await MetaDoPeriodoAsync(tipo, Hoje, ct).ConfigureAwait(false);
        // v122 (R2-1): até hoje, como o RDO e as Metas; o que tem data à frente ainda não entrou.
        var realizado = (await leituras.SerieAsync(meta.Inicio, meta.Fim, ct).ConfigureAwait(false)).RecebidoAteHoje;
        var progresso = meta.Valor is { } valor ? CalculoDaMeta.Calcular(valor, realizado, meta.Inicio, meta.Fim, Hoje, calendario) : null;
        return new ReceitaSobreAMeta(meta, realizado, progresso);
    }

    public async Task<IReadOnlyList<FatiaDaMeta>> RealizadoContraAMetaAsync(PeriodoDaAnalise periodo, CancellationToken ct = default)
    {
        ExigirVer();
        var pedacos = FatiasDaMeta.Pedacos(periodo, Hoje);
        var de = pedacos[0].Inicio;
        var ate = pedacos[^1].Fim;
        var serie = await leituras.SerieAsync(de, ate, ct).ConfigureAwait(false);
        var tipo = pedacos[0].Tipo;
        var metas = (await Dados.ListarAsync(Dados.Ler<MetaDeReceita>().Where(m => m.Tipo == tipo && m.Inicio >= de && m.Inicio <= ate).Select(m => new { m.Tipo, m.Inicio, m.Valor }), ct).ConfigureAwait(false))
            .ToDictionary(m => (m.Tipo, m.Inicio), m => m.Valor);
        return FatiasDaMeta.Montar(periodo, Hoje, serie.Dias.ToDictionary(d => d.Dia, d => d.Dia <= Hoje ? d.Recebido : 0m), metas, calendario);
    }

    public async Task<IReadOnlyList<MetaQueFalta>> MetasQueFaltamAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaAnalise.DefinirMeta))
        {
            return [];
        }

        var mes = PeriodoDaMeta.De(TipoDeMeta.Mensal, Hoje).Inicio;
        var semana = PeriodoDaMeta.De(TipoDeMeta.Semanal, Hoje).Inicio;
        var metas = Dados.Ler<MetaDeReceita>();
        var temMes = await Dados.ExisteAsync(metas.Where(m => m.Tipo == TipoDeMeta.Mensal && m.Inicio == mes), ct).ConfigureAwait(false);
        var temSemana = await Dados.ExisteAsync(metas.Where(m => m.Tipo == TipoDeMeta.Semanal && m.Inicio == semana), ct).ConfigureAwait(false);
        var jaUsouSemanal = !temSemana && await Dados.ExisteAsync(metas.Where(m => m.Tipo == TipoDeMeta.Semanal && m.Inicio < semana), ct).ConfigureAwait(false);
        return RegraDoAvisoDeMeta.Avaliar(Hoje, temMes, temSemana, jaUsouSemanal);
    }

    /// <summary>O nome do período como a trilha e o aviso o escrevem: "de novembro de 2026", "da semana de 16/11 a 22/11/2026".</summary>
    public static string NomeDoPeriodo(TipoDeMeta tipo, DateOnly inicio, DateOnly fim) => tipo == TipoDeMeta.Mensal
        ? $"de {inicio.ToString("MMMM 'de' yyyy", PtBr)}"
        : $"da semana de {inicio.ToString("dd/MM", PtBr)} a {fim.ToString("dd/MM/yyyy", PtBr)}";

    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("MetasDeReceita", StringComparison.Ordinal) == true
            ? "Outra pessoa informou esta meta agora há pouco. Feche, abra de novo e confira o valor antes de mudar."
            : base.FraseDeRepetido(indice);

    /// <summary>Quem vê os Indicadores (financeiro ou faturamento) ou define a meta, vê a meta.</summary>
    private void ExigirVerIndicadores()
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver) && !Usuario.Pode(PermissoesDoFaturamento.Ver) && !Usuario.Pode(PermissoesDaAnalise.DefinirMeta))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }
    }
}

/// <summary>Registro da análise. O Program.cs chama depois de <c>AddFinanceiro()</c> (usa a porta de dados e as leituras do painel).</summary>
public static class RegistroDaAnalise
{
    public static IServiceCollection AddAnalise(this IServiceCollection servicos)
    {
        servicos.AddScoped<IServicoDeMetas, ServicoDeMetas>();
        servicos.AddScoped<Metas.IMetasDaClinica, Metas.ServicoDasMetasDaClinica>();
        Relatorios.RegistroDosRelatorios.AddRelatorios(servicos);
        return servicos;
    }
}
