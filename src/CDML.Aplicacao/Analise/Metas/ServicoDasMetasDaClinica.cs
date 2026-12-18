using System.Globalization;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Analise.Metas;

/// <summary>Um profissional que pode ter meta própria (os ativos), e se já tem.</summary>
public sealed record AlvoDaMeta(Guid Id, string Nome, bool TemMeta);

/// <summary>A visão "Metas da clínica" do mês corrente, pronta para desenhar.</summary>
/// <param name="Ate">Até que dia os números vão (hoje).</param>
/// <param name="Alvo">"A clínica" ou o nome do profissional.</param>
/// <param name="Valores">A meta que vale no mês (a própria ou a última informada antes): o formulário vem preenchido com ela.</param>
/// <param name="MetaDe">O mês em que a meta que vale foi informada; nulo sem meta.</param>
/// <param name="ReceitaDaClinica">Na clínica, a meta de receita do mês (Indicadores › Receita e meta); nula sem ela ou no profissional.</param>
public sealed record PainelDasMetas(DateOnly Mes, DateOnly Ate, Guid? ProfissionalId, string Alvo, IReadOnlyList<LinhaDaMeta> Linhas, string? Ritmo, RecomendacaoDaMeta Recomendacao,
    IReadOnlyList<AlvoDaMeta> Profissionais, bool PodeDefinir, ValoresDaMeta Valores, DateOnly? MetaDe, decimal? ReceitaDaClinica);

/// <summary>O que a gerência informa: as metas do mês corrente, da clínica (sem profissional) ou de um profissional.</summary>
public sealed record MetaInformada(Guid? ProfissionalId, ValoresDaMeta Valores);

public interface IMetasDaClinica
{
    /// <summary>Financeiro.Ver (o acesso do RDO): o mês corrente até hoje, da clínica ou do profissional.</summary>
    Task<PainelDasMetas> PainelAsync(Guid? profissionalId = null, CancellationToken ct = default);

    /// <summary>Analise.DefinirMeta (Master e Gerente): grava as metas do mês corrente; valem nos meses seguintes até mudarem.</summary>
    Task<Resultado> DefinirAsync(MetaInformada pedido, CancellationToken ct = default);
}

/// <summary>
/// v111, "Metas da clínica". Todo número vem do RDO (<see cref="ICentralDeRelatorios"/>, o mesmo pedido que a tela Relatórios faz):
/// o mês até hoje, os três meses anteriores inteiros e a oferta do mês inteiro (para o ritmo). Aqui só se guarda a meta e
/// se compara (<see cref="RegrasDasMetasDaClinica"/>). São 5 RDOs por abertura, em sequência; o profissional só é lido quando
/// alguém o escolhe.
/// </summary>
public sealed class ServicoDasMetasDaClinica(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICentralDeRelatorios central, IServicoDeRecursos? recursos = null,
    ICalendarioDeDiasUteis? calendario = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IMetasDaClinica
{
    public const string FraseDesligado = "As metas da clínica estão desligadas em Configuração › O que a clínica usa.";
    public const string FraseSemPermissaoDeDefinir = "Só a gerência informa as metas. Peça ao gestor.";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<PainelDasMetas> PainelAsync(Guid? profissionalId = null, CancellationToken ct = default)
    {
        ExigirVer();
        var podeDefinir = Usuario.Pode(PermissoesDaAnalise.DefinirMeta);
        var hoje = Hoje;
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaGestaoV111.MetasDaClinica, ct).ConfigureAwait(false)) throw new UnauthorizedAccessException(FraseDesligado);
        var mes = MetaDaClinica.MesDe(hoje);
        var ativos = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        var profissional = profissionalId is { } id ? ativos.FirstOrDefault(p => p.Id == id) ?? throw new NaoEncontradoException("Profissional não encontrado ou inativo.", "profissional") : null;
        var daClinica = profissional is null;

        // As metas que valem: de cada alvo, a do mês ou a última antes dele.
        var metas = (await Dados.ListarAsync(Dados.Ler<MetaDaClinica>().Where(m => m.Mes <= mes), ct).ConfigureAwait(false))
            .GroupBy(m => m.AlvoId).ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.Mes).First());
        var meta = metas.GetValueOrDefault(profissionalId ?? Guid.Empty);
        var receitaDaClinica = daClinica
            ? (await Dados.PrimeiroAsync(Dados.Ler<MetaDeReceita>().Where(m => m.Tipo == TipoDeMeta.Mensal && m.Inicio == mes).Select(m => new { m.Valor }), ct).ConfigureAwait(false))?.Valor
            : null;
        var valores = meta?.Valores ?? new ValoresDaMeta(null, null, null, null);
        var comReceita = daClinica ? valores with { Receita = receitaDaClinica } : valores;

        // O RDO, em sequência: o mês até hoje, o último dia do mês (o acumulado dele traz a oferta do mês inteiro) e os três meses
        // antes, inteiros (R2-5: "Mês passado" é o mês que o Resultado mostra, não só os dias até hoje).
        var atual = NumerosDoRdo.Do(await RdoAsync(mes, hoje, profissionalId, ct).ConfigureAwait(false), daClinica);
        var fim = mes.AddMonths(1).AddDays(-1);
        var ofertadosDoMes = hoje == fim
            ? atual.Ofertados
            : profissionalId is not null ? await OfertaDoProfissionalNoMesAsync(atual.Ofertados, mes, hoje, fim, ct).ConfigureAwait(false)
            : (int)(NumerosDoRdo.DaTabela(await RdoAsync(fim, fim, profissionalId, ct).ConfigureAwait(false), "Frequência e ocupação", "Horários ofertados") ?? 0m);
        var antes = new List<NumerosDoRdo>();
        for (var k = 1; k <= 3; k++)
        {
            var (de, ate) = MesInteiroAntes(mes, k);
            antes.Add(NumerosDoRdo.Do(await RdoAsync(de, ate, profissionalId, ct).ConfigureAwait(false), daClinica));
        }

        var leitura = RegrasDasMetasDaClinica.Montar(atual, antes[0], antes, comReceita, ofertadosDoMes, profissional?.Nome);
        var alvos = ativos.OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).Select(p => new AlvoDaMeta(p.Id, p.Nome, metas.TryGetValue(p.Id, out var m) && !m.Valores.Vazia)).ToList();
        return new PainelDasMetas(mes, hoje, profissionalId, profissional?.Nome ?? "A clínica", leitura.Linhas, leitura.Ritmo, leitura.Recomendacao, alvos, podeDefinir, valores,
            meta is { Valores.Vazia: false } ? meta.Mes : null, receitaDaClinica);
    }

    /// <summary>
    /// v120: a oferta de um profissional só conta os dias com marcação, e os dias que faltam ainda não têm tudo marcado. Para o ritmo,
    /// o mês vai na proporção dos dias de atendimento da clínica.
    /// </summary>
    private async Task<int> OfertaDoProfissionalNoMesAsync(int ateHoje, DateOnly mes, DateOnly hoje, DateOnly fim, CancellationToken ct)
    {
        var horario = await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false);
        int Atende(DateOnly ate) => Enumerable.Range(0, ate.DayNumber - mes.DayNumber + 1).Select(mes.AddDays)
            .Count(d => calendario is null ? horario.Abre(d.DayOfWeek) : GradeDaClinica.Atende(horario, calendario, d));
        var passados = Atende(hoje);
        return passados == 0 ? ateHoje : (int)Math.Round((decimal)ateHoje * Atende(fim) / passados, MidpointRounding.AwayFromZero);
    }

    public async Task<Resultado> DefinirAsync(MetaInformada pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (!Usuario.Pode(PermissoesDaAnalise.DefinirMeta))
        {
            return Resultado.Falha(FraseSemPermissaoDeDefinir, null, MotivoDaFalha.SemPermissao);
        }

        return await ExecutarAsync(PermissoesDaAnalise.DefinirMeta, async () =>
        {
            if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaGestaoV111.MetasDaClinica, ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligado, "recurso");
            var nome = "a clínica";
            if (pedido.ProfissionalId is { } prof)
            {
                nome = (await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == prof && p.Ativo).Select(p => new { p.Nome }), ct).ConfigureAwait(false))?.Nome
                    ?? throw new NaoEncontradoException("Profissional não encontrado ou inativo.", "profissional");
            }

            var mes = MetaDaClinica.MesDe(Hoje);
            var alvo = pedido.ProfissionalId ?? Guid.Empty;
            var existente = await Dados.PrimeiroAsync(Dados.Consultar<MetaDaClinica>().Where(m => m.Mes == mes && m.AlvoId == alvo), ct).ConfigureAwait(false);
            if (existente is null)
            {
                existente = MetaDaClinica.Definir(mes, pedido.ProfissionalId, pedido.Valores, Autor, Agora);
                Dados.Adicionar(existente);
            }
            else
            {
                existente.Alterar(pedido.Valores, Autor, Agora);
            }

            Auditar("metas-da-clinica.definidas", nameof(MetaDaClinica), existente.Id, $"Metas de {mes.ToString("MM/yyyy", PtBr)} para {nome}: {Resumo(existente.Valores)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// O mês inteiro de <paramref name="mesesAntes"/> meses atrás, do dia 1º ao último (R2-5): o mesmo mês que o Resultado e o RDO do
    /// mês mostram. Antes era só até o mesmo dia de hoje, e o mês passado com movimento no fim aparecia zerado.
    /// </summary>
    public static (DateOnly De, DateOnly Ate) MesInteiroAntes(DateOnly mes, int mesesAntes)
    {
        var de = mes.AddMonths(-mesesAntes);
        return (de, new DateOnly(de.Year, de.Month, DateTime.DaysInMonth(de.Year, de.Month)));
    }

    public static string Resumo(ValoresDaMeta v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var partes = new List<string>();
        if (v.OcupacaoMinima is { } o) partes.Add($"ocupação {o.ToString("0.#", PtBr)}%");
        if (v.FaltaMaxima is { } f) partes.Add($"faltas até {f.ToString("0.#", PtBr)}%");
        if (v.TicketMedio is { } t) partes.Add($"ticket {Moeda(t)}");
        if (v.Receita is { } r) partes.Add($"receita {Moeda(r)}");
        return partes.Count == 0 ? "sem meta" : string.Join(", ", partes);
    }

    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("MetasDaClinica", StringComparison.Ordinal) == true
            ? "Outra pessoa informou estas metas agora há pouco. Feche, abra de novo e confira antes de mudar."
            : base.FraseDeRepetido(indice);

    private Task<RelatorioPronto> RdoAsync(DateOnly de, DateOnly ate, Guid? profissionalId, CancellationToken ct) =>
        central.GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, de, ate, profissionalId), ct);
}
