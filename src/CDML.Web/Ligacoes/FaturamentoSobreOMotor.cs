using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>
/// Convênios e preços sobre IServicoDeConvenios e IConsultasDoFaturamento (núcleo do faturamento). Só tradução: as regras
/// (prazo, versão TISS, encerrar definitivo, preço novo que encerra o anterior, retroativo que não mexe em guia baixada)
/// moram no serviço; os erros voltam com o nome do campo do formulário.
/// </summary>
public sealed class ConveniosSobreOMotor(
    IServicoDeConvenios convenios,
    IConsultasDoFaturamento consultas,
    IServicoDeContrapartes contrapartes,
    IServicoDeCadastrosFinanceiros cadastros) : IConveniosDaClinica
{
    /// <summary>Campo do serviço → campo do formulário, quando o nome muda.</summary>
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["codigoNaOperadora"] = "CodigoDaClinicaNaOperadora",
        ["prazoDeEnvio"] = "PrazoDeEnvioEmDias",
        ["prazoDePagamento"] = "PrazoDePagamentoEmDias",
        ["prazoDeRecurso"] = "PrazoDeRecursoEmDias",
        ["categoria"] = "CategoriaDeReceitaId",
        ["contraparte"] = "ContraparteId",
        ["codigo"] = "CodigoTuss",
    };

    public async Task<IReadOnlyList<ItemDeConvenio>> ListarAsync(CancellationToken ct = default) =>
        (await consultas.ListarConveniosAsync(true, ct))
            .OrderBy(c => c.Situacao == SituacaoDoConvenio.Encerrado)
            .ThenBy(c => c.Nome, StringComparer.CurrentCulture)
            .ToList();

    public Task<DetalheDoConvenio?> ObterAsync(Guid convenioId, CancellationToken ct = default) => consultas.ObterConvenioAsync(convenioId, ct);

    public async Task<IReadOnlyList<EscolhaDeConvenio>> CadastrosSemFaturamentoAsync(CancellationToken ct = default)
    {
        var configurados = (await consultas.ListarConveniosAsync(true, ct)).Select(c => c.ContraparteId).ToHashSet();
        return (await contrapartes.BuscarOpcoesAsync(null, TipoDeContraparte.Convenio, ct))
            .Where(o => !configurados.Contains(o.Id))
            .Select(o => new EscolhaDeConvenio(o.Id, o.Rotulo))
            .ToList();
    }

    public async Task<IReadOnlyList<EscolhaDeConvenio>> CategoriasDeReceitaAsync(CancellationToken ct = default) =>
        (await cadastros.ListarPlanoDeContasAsync(false, ct))
            .Where(n => n.Natureza == NaturezaDaCategoria.Receita && n.AceitaLancamento && n.Ativa)
            .Select(n => new EscolhaDeConvenio(n.Id, $"{n.Codigo} · {n.Nome}"))
            .ToList();

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? convenioId, DadosDoConvenioDeFaturamento dados, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (convenioId is { } id)
        {
            return Traducao.Acao(await convenios.AlterarAsync(id, dados, ct), "Regras salvas. Valem para as guias novas.", Campos);
        }

        return Traducao.Acao(await convenios.CriarAsync(dados, ct), "Convênio configurado. Agora cadastre os preços na tabela.", Campos);
    }

    public async Task<ResultadoDaAcao> PausarAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.PausarAsync(convenioId, ct), "Convênio pausado: não aceita guia nova; as existentes seguem.", Campos);

    public async Task<ResultadoDaAcao> ReativarAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ReativarAsync(convenioId, ct), "Convênio reativado.", Campos);

    public async Task<ResultadoDaAcao> EncerrarAsync(Guid convenioId, DateOnly em, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.EncerrarAsync(convenioId, em, ct), $"Convênio encerrado em {Formato.Data(em)}. As guias e as contas dele continuam nos relatórios.", Campos);

    public async Task<ResultadoDaAcao> ExcluirAsync(Guid convenioId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ExcluirAsync(convenioId, ct), "Convênio excluído, com a tabela de preços.", Campos);

    public async Task<ResultadoDaAcao> NovoPrecoAsync(NovoPreco preco, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preco);
        return Traducao.Acao(await convenios.IncluirPrecoAsync(preco, ct),
            $"Preço de {preco.CodigoTuss} salvo: {Formato.Dinheiro(preco.Valor)} a partir de {Formato.Data(preco.VigenteDe)}.", Campos);
    }

    public async Task<ResultadoDaAcao> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.EncerrarPrecoAsync(precoId, ultimoDia, ct), $"Vigência encerrada em {Formato.Data(ultimoDia)}.", Campos);

    public async Task<ResultadoDaAcao> ExcluirPrecoAsync(Guid precoId, CancellationToken ct = default) =>
        Traducao.Acao(await convenios.ExcluirPrecoAsync(precoId, ct), "Preço excluído.", Campos);
}

/// <summary>
/// Painel do faturamento sobre IConsultasDoFaturamento (ciclo, rosca, prazo vencido), IServicoDeGuias (as pendências,
/// pela conferência do próprio serviço) e ILeiturasDoPainel (a receber de convênio, a MESMA leitura da rosca de Contas a
/// receber, para os dois números baterem). A tela só desenha.
/// </summary>
public sealed class PainelDoFaturamentoSobreOMotor(IConsultasDoFaturamento consultas, ILeiturasDoPainel financeiro) : IPainelDoFaturamento
{
    /// <summary>Rascunhos lidos para achar as pendências (a conferência é do serviço, guia a guia).</summary>
    private const int RascunhosLidos = 200;

    public async Task<PainelDoFaturamento> LerAsync(CancellationToken ct = default)
    {
        var ciclo = await consultas.TotaisPorSituacaoAsync(new FiltroDeGuias(), ct);

        var porConvenio = new List<GuiasDoConvenio>();
        foreach (var c in await consultas.ListarConveniosAsync(true, ct))
        {
            var totais = await consultas.TotaisPorSituacaoAsync(new FiltroDeGuias(ConvenioId: c.ConvenioId), ct);
            var vivas = totais.Where(t => t.Situacao != SituacaoDaGuia.Cancelada).ToList();
            if (vivas.Sum(t => t.Quantidade) > 0)
            {
                porConvenio.Add(new GuiasDoConvenio(c.ConvenioId, c.Nome, vivas.Sum(t => t.Quantidade), vivas.Sum(t => t.Valor)));
            }
        }

        var rascunhos = (await consultas.ListarGuiasAsync(new FiltroDeGuias(SituacaoDaGuia.Rascunho, TamanhoDaPagina: RascunhosLidos), ct)).Pagina.Itens;
        var hoje = new List<GuiaQuePedeAcao>();
        foreach (var r in rascunhos.OrderBy(r => r.DataDoAtendimento))
        {
            var detalhe = await consultas.ObterGuiaAsync(r.GuiaId, ct);
            if (detalhe is { Pendencias.Count: > 0 } d)
            {
                hoje.Add(new GuiaQuePedeAcao(r.GuiaId, r.Numero, r.Paciente, r.Convenio, r.Tipo, r.Valor, d.Pendencias[0], d.Pendencias.Count));
            }
        }

        var pendencias = hoje.Sum(h => h.Pendencias);
        var comPendencia = new ChipDoFaturamento(hoje.Count, hoje.Sum(h => h.Valor),
            hoje.Count == 0 ? "nenhum rascunho com pendência" : $"{Formato.Quantos(hoje.Count, "guia", "guias")} · {Formato.Quantos(pendencias, "pendência", "pendências")}");

        var vencidas = await consultas.ListarGuiasAsync(new FiltroDeGuias(SoComPrazoDeEnvioVencido: true, TamanhoDaPagina: 1), ct);
        var desde = (await consultas.ListarGuiasAsync(new FiltroDeGuias(SoComPrazoDeEnvioVencido: true, TamanhoDaPagina: RascunhosLidos), ct)).Pagina.Itens
            .Select(g => (DateOnly?)g.PrazoDeEnvio).Min();
        var prazoVencido = new ChipDoFaturamento(vencidas.Pagina.Total, vencidas.ValorDoFiltro,
            vencidas.Pagina.Total == 0 ? "nenhuma guia com prazo vencido" : $"{Formato.Quantos(vencidas.Pagina.Total, "guia", "guias")}{(desde is { } dd ? $" · venceu em {Formato.DataCurta(dd)}" : "")}");

        decimal? aReceber = null;
        var convenios = 0;
        try
        {
            var origens = await financeiro.AReceberPorOrigemAsync(ct);
            var fatias = origens.Fatias.Where(f => f.Origem == OrigemDoRecebivel.Convenio).ToList();
            aReceber = fatias.Sum(f => f.Valor);
            convenios = fatias.Count;
        }
        catch (UnauthorizedAccessException)
        {
            // quem só fatura não vê o financeiro: o chip mostra "—" e o link some
        }

        return new PainelDoFaturamento(ciclo, porConvenio.OrderByDescending(p => p.Valor).ToList(), comPendencia, prazoVencido, aReceber, convenios, hoje);
    }
}
