using System.Globalization;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>
/// As guias sobre IServicoDeGuias e IConsultasDoFaturamento. Só junta leituras e traduz: a conferência, o formato do número
/// no portal, o tudo-ou-nada do lote e os totais são do motor.
/// </summary>
public sealed class GuiasSobreOMotor(
    IServicoDeGuias servico,
    IConsultasDoFaturamento consultas,
    IConsultasDoFinanceiro financeiro,
    IServicoDeContrapartes contrapartes,
    IRelogio relogio) : IGuiasNaTela
{
    /// <summary>Dias antes do prazo de envio em que o chip fica "perto" (componentes-f1.md: 3, pode virar configuração).</summary>
    public const int DiasDePrazoPerto = 3;

    /// <summary>O limite do TISS para o numeroGuiaOperadora (o mesmo do domínio, em Guia.Baixar).</summary>
    public const int LimiteDoNumeroNoPortal = 20;

    /// <summary>
    /// Os totais do motor. O rascunho ainda não tem preço gravado (o motor grava os preços ao marcar pronta): o valor do chip
    /// Rascunho é a soma da conferência de cada rascunho (preço da tabela vigente na data do atendimento), a mesma da linha.
    /// </summary>
    public async Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        var totais = await consultas.TotaisPorSituacaoAsync(filtro, ct);
        var rascunhos = await ConferenciasDosRascunhosAsync(filtro, ct);
        return totais.Select(t => t.Situacao == SituacaoDaGuia.Rascunho ? t with { Valor = rascunhos.Sum(c => c.Valor) } : t).ToList();
    }

    private async Task<List<ConferenciaDaGuia>> ConferenciasDosRascunhosAsync(FiltroDeGuias filtro, CancellationToken ct) =>
        (await RascunhosConferidosAsync(filtro, ct)).Select(r => r.Conferencia).ToList();

    /// <summary>Cada rascunho do filtro (na ordem da lista) com a conferência do motor.</summary>
    private async Task<List<(LinhaDaGuia Linha, ConferenciaDaGuia Conferencia)>> RascunhosConferidosAsync(FiltroDeGuias filtro, CancellationToken ct)
    {
        var conferidos = new List<(LinhaDaGuia, ConferenciaDaGuia)>();
        for (var pagina = 1; ; pagina++)
        {
            var lista = await consultas.ListarGuiasAsync(filtro with { Situacao = SituacaoDaGuia.Rascunho, Pagina = pagina, TamanhoDaPagina = 100 }, ct);
            foreach (var l in lista.Pagina.Itens)
            {
                var c = await servico.ConferirAsync(l.GuiaId, ct);
                if (c.Sucesso && c.Valor is not null) conferidos.Add((l, c.Valor));
            }

            if (pagina * 100 >= lista.Pagina.Total) return conferidos;
        }
    }

    public async Task<int> RascunhosComPendenciaAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        return (await ConferenciasDosRascunhosAsync(filtro, ct)).Count(c => !c.PodeFicarPronta);
    }

    public async Task<ListaDeGuiasNaTela> ListarAsync(FiltroDeGuias filtro, bool soComPendencia = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (soComPendencia)
        {
            // O motor não filtra por pendência (a conferência é calculada, não gravada): os rascunhos do filtro, conferidos um a um.
            var comPendencia = (await RascunhosConferidosAsync(filtro, ct)).Where(r => !r.Conferencia.PodeFicarPronta).ToList();
            var tamanho = Math.Max(1, filtro.TamanhoDaPagina);
            var numero = Math.Max(1, filtro.Pagina);
            var pagina = comPendencia.Skip((numero - 1) * tamanho).Take(tamanho)
                .Select(r => Montar(r.Linha with { Valor = r.Conferencia.Valor }, r.Conferencia.Pendencias, null, relogio.Hoje)).ToList();
            var todas = (await consultas.ListarGuiasAsync(new FiltroDeGuias(TamanhoDaPagina: 1), ct)).Pagina.Total;
            return new ListaDeGuiasNaTela(pagina, comPendencia.Count, numero, tamanho, comPendencia.Sum(r => r.Conferencia.Valor), todas);
        }

        var lista = await consultas.ListarGuiasAsync(filtro, ct);
        var itens = new List<GuiaNaLista>(lista.Pagina.Itens.Count);
        foreach (var l in lista.Pagina.Itens)
        {
            IReadOnlyList<string> pendencias = [];
            var linha = l;
            if (l.Situacao == SituacaoDaGuia.Rascunho && (await servico.ConferirAsync(l.GuiaId, ct)) is { Sucesso: true, Valor: { } conferencia })
            {
                pendencias = conferencia.Pendencias;
                linha = l with { Valor = conferencia.Valor };   // o rascunho vale o preço da tabela (o motor só grava o preço ao marcar pronta)
            }

            DateOnly? vence = null;
            if (l.Situacao == SituacaoDaGuia.Baixada && (await consultas.ObterGuiaAsync(l.GuiaId, ct))?.TituloId is { } tituloId)
            {
                vence = (await financeiro.ObterTituloAsync(tituloId, ct))?.Parcelas.Where(p => p.Valor > p.ValorBaixado).Select(p => (DateOnly?)p.Vencimento).FirstOrDefault();
            }

            itens.Add(Montar(linha, pendencias, vence, relogio.Hoje));
        }

        var naClinica = filtro == new FiltroDeGuias(Pagina: filtro.Pagina, TamanhoDaPagina: filtro.TamanhoDaPagina)
            ? lista.Pagina.Total
            : (await consultas.ListarGuiasAsync(new FiltroDeGuias(TamanhoDaPagina: 1), ct)).Pagina.Total;
        // O total do filtro com os rascunhos pelo preço da tabela (como nas linhas e no chip Rascunho).
        var valorDoFiltro = lista.ValorDoFiltro;
        if (filtro.Situacao is null or SituacaoDaGuia.Rascunho)
        {
            var doMotor = (await consultas.TotaisPorSituacaoAsync(filtro, ct)).Where(t => t.Situacao == SituacaoDaGuia.Rascunho).Sum(t => t.Valor);
            valorDoFiltro += (await ConferenciasDosRascunhosAsync(filtro, ct)).Sum(c => c.Valor) - doMotor;
        }

        return new ListaDeGuiasNaTela(itens, lista.Pagina.Total, lista.Pagina.NumeroDaPagina, lista.Pagina.TamanhoDaPagina, valorDoFiltro, naClinica);
    }

    /// <summary>Tom e texto do prazo e a ação da linha: tradução direta da situação, das pendências e do prazo do motor.</summary>
    public static GuiaNaLista Montar(LinhaDaGuia l, IReadOnlyList<string> pendencias, DateOnly? venceEm, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(l);
        var comPrazo = l.Situacao is SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta;
        var tom = !comPrazo ? TomDoPrazo.Nenhum
            : l.PrazoDeEnvioVencido ? TomDoPrazo.Vencido
            : l.PrazoDeEnvio.DayNumber - hoje.DayNumber <= DiasDePrazoPerto ? TomDoPrazo.Perto
            : TomDoPrazo.Longe;
        string? texto = tom switch
        {
            TomDoPrazo.Nenhum => null,
            TomDoPrazo.Vencido => $"prazo de envio venceu em {l.PrazoDeEnvio:dd/MM}",
            _ when l.DiasSemBaixa is { } d => d == 0 ? $"baixar até {l.PrazoDeEnvio:dd/MM}" : $"há {Formato.Quantos(d, "dia", "dias")} sem baixa",
            _ => $"baixar até {l.PrazoDeEnvio:dd/MM}"
        };
        var acao = l.Situacao switch
        {
            SituacaoDaGuia.Rascunho => pendencias.Count > 0 ? AcaoDaGuia.Resolver : AcaoDaGuia.MarcarPronta,
            SituacaoDaGuia.Pronta => AcaoDaGuia.Baixar,
            SituacaoDaGuia.Baixada => AcaoDaGuia.RegistrarPagamento,
            _ => AcaoDaGuia.Nenhuma
        };
        return new GuiaNaLista(l, pendencias, tom, texto, venceEm, acao);
    }

    public Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default) => consultas.ObterGuiaAsync(guiaId, ct);

    public Task<IReadOnlyList<ItemDeConvenio>> ConveniosAsync(CancellationToken ct = default) => consultas.ListarConveniosAsync(false, ct);

    public async Task<IReadOnlyList<string?>> ConferirNumerosAsync(IReadOnlyList<NumeroAConferir> numeros, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numeros);
        var convenioDe = new Dictionary<Guid, Guid>();
        foreach (var id in numeros.Select(n => n.GuiaId).Distinct())
        {
            if (await consultas.ObterGuiaAsync(id, ct) is { } g) convenioDe[id] = g.ConvenioId;
        }

        var dicas = new string?[numeros.Count];
        for (var i = 0; i < numeros.Count; i++)
        {
            var numero = (numeros[i].Numero ?? string.Empty).Trim();
            var convenio = convenioDe.GetValueOrDefault(numeros[i].GuiaId);
            if (numero.Length == 0) { dicas[i] = "Vazio"; continue; }
            if (numero.Length > LimiteDoNumeroNoPortal) { dicas[i] = $"Passa de {LimiteDoNumeroNoPortal} caracteres"; continue; }
            var antes = Enumerable.Range(0, i).FirstOrDefault(j => (numeros[j].Numero ?? string.Empty).Trim() == numero && convenioDe.GetValueOrDefault(numeros[j].GuiaId) == convenio, -1);
            if (antes >= 0) { dicas[i] = $"Repetido na linha {antes + 1}"; continue; }
            var achadas = await consultas.ListarGuiasAsync(new FiltroDeGuias(ConvenioId: convenio, Busca: numero, TamanhoDaPagina: 50), ct);
            var outra = achadas.Pagina.Itens.FirstOrDefault(g => g.GuiaId != numeros[i].GuiaId && string.Equals(g.NumeroNoPortal, numero, StringComparison.OrdinalIgnoreCase));
            if (outra is not null) dicas[i] = $"Já está na guia {outra.Numero}";
        }

        return dicas;
    }

    public async Task<ResultadoDaAcao> BaixarAsync(DateOnly data, IReadOnlyList<NumeroAConferir> guias, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(guias);
        var detalhes = new List<DetalheDaGuia>();
        foreach (var b in guias)
        {
            if (await consultas.ObterGuiaAsync(b.GuiaId, ct) is { } d) detalhes.Add(d);
        }

        var r = await servico.BaixarAsync(new LoteDeBaixa(data, guias.Select(b => new BaixaDeGuia(b.GuiaId, (b.Numero ?? string.Empty).Trim())).ToList()), ct);
        if (!r.Sucesso || r.Valor is null)
        {
            return ResultadoDaAcao.Recusado($"Falha ao baixar. Nenhuma guia foi baixada. {r.Mensagem}".TrimEnd());
        }

        return ResultadoDaAcao.Feito(MensagemDaBaixa(r.Valor, detalhes));
    }

    /// <summary>"Guia 1231 baixada · + R$ … no recebível de {convênio} · competência 11/2026" (ux-texto-f1.md; sem Desfazer).</summary>
    public static string MensagemDaBaixa(ResumoDaBaixa resumo, IReadOnlyList<DetalheDaGuia> detalhes)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        ArgumentNullException.ThrowIfNull(detalhes);
        var cabeca = resumo.Guias == 1 && detalhes.Count == 1 ? $"Guia {detalhes[0].Numero} baixada" : $"{resumo.Guias} guias baixadas";
        var convenios = detalhes.Select(d => d.Convenio).Distinct().ToList();
        var onde = convenios.Count == 1 ? $"no recebível de {convenios[0]}" : $"nos recebíveis de {convenios.Count} convênios";
        var competencias = detalhes.Select(d => d.Competencia).Distinct().Order().Select(c => c.ToString("MM/yyyy", CultureInfo.InvariantCulture)).ToList();
        var comp = competencias.Count == 0 ? string.Empty : $" · competência {string.Join(", ", competencias)}";
        return $"{cabeca} · + {Formato.Dinheiro(resumo.Valor)} {onde}{comp}";
    }

    public async Task<ResultadoDaAcao> CorrigirNumeroAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default)
    {
        var faltando = Traducao.Faltando((string.IsNullOrWhiteSpace(motivo), "Motivo", "Diga por que o número muda."));
        if (faltando is not null) return faltando;
        return Traducao.Acao(await servico.CorrigirNumeroDoPortalAsync(guiaId, (novoNumero ?? string.Empty).Trim(), motivo.Trim(), ct), "Número do portal corrigido.",
            new Dictionary<string, string> { ["numeroNoPortal"] = "Numero", ["motivo"] = "Motivo" });
    }

    public async Task<ResultadoDaAcao> MarcarProntaAsync(Guid guiaId, CancellationToken ct = default)
    {
        var r = await servico.MarcarProntaAsync(guiaId, ct);
        if (r.Sucesso) return ResultadoDaAcao.Feito("Guia pronta para baixar.", guiaId);
        return ResultadoDaAcao.Recusado(r.Mensagem ?? "A guia não ficou pronta.");
    }

    public async Task<ResultadoDaAcao> RegistrarPagamentoAsync(Guid guiaId, decimal valorPago, DateOnly data, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarRetornoAsync(guiaId, valorPago, null, data, ct), "Pagamento da operadora registrado.",
            new Dictionary<string, string> { ["valorPago"] = "Valor", ["data"] = "Data" });

    public Task<IReadOnlyList<OpcaoDeLista>> PacientesAsync(string? busca, CancellationToken ct = default) =>
        contrapartes.BuscarOpcoesAsync(busca, TipoDeContraparte.Paciente, ct);

    public async Task<DetalheDaGuia?> UltimaGuiaAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var paciente = await contrapartes.ObterAsync(pacienteId, ct);
        if (paciente is null) return null;
        var achadas = await consultas.ListarGuiasAsync(new FiltroDeGuias(Busca: paciente.Nome, TamanhoDaPagina: 50), ct);
        foreach (var l in achadas.Pagina.Itens.Where(g => g.Situacao != SituacaoDaGuia.Cancelada).OrderByDescending(g => g.DataDoAtendimento).ThenByDescending(g => g.Numero))
        {
            if (await consultas.ObterGuiaAsync(l.GuiaId, ct) is { } d && d.PacienteId == pacienteId) return d;
        }

        return null;
    }

    public async Task<IReadOnlyList<ProcedimentoDoConvenio>> ProcedimentosAsync(Guid convenioId, CancellationToken ct = default) =>
        (await consultas.ObterConvenioAsync(convenioId, ct))?.Tabela.Where(t => t.VigenteHoje).Select(t => new ProcedimentoDoConvenio(t.CodigoTuss, t.Descricao, t.Valor)).ToList()
        ?? [];

    public async Task<ResultadoDaAcao> CriarAsync(DadosDaGuia dados, CancellationToken ct = default)
    {
        var r = await servico.CriarAsync(dados, ct);
        return r.Sucesso ? ResultadoDaAcao.Feito("Rascunho criado.", r.Valor) : Traducao.Acao(r, string.Empty);
    }

    public async Task<ResultadoDaAcao> EditarAsync(Guid guiaId, DadosDaGuia dados, CancellationToken ct = default) =>
        Traducao.Acao(await servico.EditarAsync(guiaId, dados, ct), "Rascunho salvo.");

    public async Task<ConferenciaDaGuia?> ConferirAsync(Guid guiaId, CancellationToken ct = default)
    {
        var r = await servico.ConferirAsync(guiaId, ct);
        return r.Sucesso ? r.Valor : null;
    }

    public async Task<ResultadoDaAcao> CancelarAsync(Guid guiaId, string motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.CancelarAsync(guiaId, motivo, ct), "Guia cancelada.");
}
