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
/// As guias sobre IServicoDeGuias, IConsultasDoFaturamento e IServicoDeCadastrosDoFaturamento. Só junta leituras e traduz: a conferência, o formato do número
/// no portal, o tudo-ou-nada do lote e os totais são do motor.
/// </summary>
public sealed class GuiasSobreOMotor(
    IServicoDeGuias servico,
    IConsultasDoFaturamento consultas,
    IConsultasDoFinanceiro financeiro,
    IServicoDeContrapartes contrapartes,
    IServicoDeCadastrosDoFaturamento cadastros,
    IRelogio relogio) : IGuiasNaTela
{
    /// <summary>Dias antes do prazo de envio em que o chip fica "perto" (3 dias; pode virar configuração).</summary>
    public const int DiasDePrazoPerto = CDML.Dominio.Faturamento.RegraDoPrazoDeEnvio.DiasDeAviso;

    /// <summary>O limite do TISS para o numeroGuiaOperadora (o mesmo do domínio, em Guia.Baixar).</summary>
    public const int LimiteDoNumeroNoPortal = 20;

    public Task<IReadOnlyList<TotalPorSituacaoDaGuia>> TotaisAsync(FiltroDeGuias filtro, CancellationToken ct = default) =>
        consultas.TotaisPorSituacaoAsync(filtro, ct);

    public async Task<int> RascunhosComPendenciaAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        return (await consultas.ListarGuiasAsync(filtro with { Situacao = SituacaoDaGuia.Rascunho, SoComPendencia = true, Pagina = 1, TamanhoDaPagina = 1 }, ct)).Pagina.Total;
    }

    /// <summary>
    /// A página do motor. Só as linhas da página com pendência (LinhaDaGuia.QuantidadeDePendencias) são conferidas, para a tela
    /// mostrar a primeira frase; o valor do rascunho, o filtro de pendência e os totais vêm prontos do motor.
    /// </summary>
    public async Task<ListaDeGuiasNaTela> ListarAsync(FiltroDeGuias filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var lista = await consultas.ListarGuiasAsync(filtro, ct);
        var itens = new List<GuiaNaLista>(lista.Pagina.Itens.Count);
        foreach (var l in lista.Pagina.Itens)
        {
            IReadOnlyList<string> pendencias = [];
            if (l.QuantidadeDePendencias > 0 && (await servico.ConferirAsync(l.GuiaId, ct)) is { Sucesso: true, Valor: { } conferencia }) pendencias = conferencia.Pendencias;

            DateOnly? vence = null;
            if (l.Situacao == SituacaoDaGuia.Baixada && (await consultas.ObterGuiaAsync(l.GuiaId, ct))?.TituloId is { } tituloId)
            {
                vence = (await financeiro.ObterTituloAsync(tituloId, ct))?.Parcelas.Where(p => p.Valor > p.ValorBaixado).Select(p => (DateOnly?)p.Vencimento).FirstOrDefault();
            }

            itens.Add(Montar(l, pendencias, vence, relogio.Hoje));
        }

        var naClinica = filtro == new FiltroDeGuias(Pagina: filtro.Pagina, TamanhoDaPagina: filtro.TamanhoDaPagina)
            ? lista.Pagina.Total
            : (await consultas.ListarGuiasAsync(new FiltroDeGuias(TamanhoDaPagina: 1), ct)).Pagina.Total;
        return new ListaDeGuiasNaTela(itens, lista.Pagina.Total, lista.Pagina.NumeroDaPagina, lista.Pagina.TamanhoDaPagina, lista.ValorDoFiltro, naClinica);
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
            // Perto do prazo (a mesma regra do aviso): quantos dias faltam, para a pessoa saber qual guia baixar primeiro.
            TomDoPrazo.Perto => l.PrazoDeEnvio.DayNumber == hoje.DayNumber ? "vence hoje" : $"vence em {Formato.Quantos(l.PrazoDeEnvio.DayNumber - hoje.DayNumber, "dia", "dias")}",
            _ when l.DiasSemBaixa is { } d => d == 0 ? $"registrar até {l.PrazoDeEnvio:dd/MM}" : $"há {Formato.Quantos(d, "dia", "dias")} sem registrar",
            _ => $"registrar até {l.PrazoDeEnvio:dd/MM}"
        };
        var acao = l.Situacao switch
        {
            SituacaoDaGuia.Rascunho => pendencias.Count > 0 || l.QuantidadeDePendencias > 0 ? AcaoDaGuia.Resolver : AcaoDaGuia.MarcarPronta,
            SituacaoDaGuia.Pronta => AcaoDaGuia.Baixar,
            SituacaoDaGuia.Baixada => AcaoDaGuia.RegistrarPagamento,
            _ => AcaoDaGuia.Nenhuma
        };
        return new GuiaNaLista(l, pendencias, tom, texto, venceEm, acao);
    }

    public Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default) => consultas.ObterGuiaAsync(guiaId, ct);

    /// <summary>Só as operadoras ANS: cartão ou assistência (v92) não gera guia TISS e não aparece no faturamento.</summary>
    public async Task<IReadOnlyList<ItemDeConvenio>> ConveniosAsync(CancellationToken ct = default) =>
        (await consultas.ListarConveniosAsync(false, ct)).Where(c => c.EhOperadoraAns).ToList();

    /// <summary>
    /// A dica de cada número é a do motor (ConferirNumeroDoPortalAsync: vazio, mais de 20, já em outra guia do convênio). A
    /// repetição dentro do próprio lote (ainda não gravado) é comparada aqui; o motor a recusa de novo ao baixar.
    /// </summary>
    public async Task<IReadOnlyList<string?>> ConferirNumerosAsync(IReadOnlyList<NumeroAConferir> numeros, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(numeros);
        var convenioDe = new Dictionary<Guid, Guid>();
        if (numeros.Count > 1)
        {
            foreach (var id in numeros.Select(n => n.GuiaId).Distinct())
            {
                if (await consultas.ObterGuiaAsync(id, ct) is { } g) convenioDe[id] = g.ConvenioId;
            }
        }

        var dicas = new string?[numeros.Count];
        for (var i = 0; i < numeros.Count; i++)
        {
            var numero = (numeros[i].Numero ?? string.Empty).Trim();
            var convenio = convenioDe.GetValueOrDefault(numeros[i].GuiaId);
            var antes = numero.Length == 0 ? -1
                : Enumerable.Range(0, i).FirstOrDefault(j => (numeros[j].Numero ?? string.Empty).Trim() == numero && convenioDe.GetValueOrDefault(numeros[j].GuiaId) == convenio, -1);
            dicas[i] = antes >= 0 ? $"Repetido na linha {antes + 1}" : await servico.ConferirNumeroDoPortalAsync(numeros[i].GuiaId, numero, ct);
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
            return ResultadoDaAcao.Recusado($"Falha ao registrar. Nenhuma guia foi registrada. {r.Mensagem}".TrimEnd());
        }

        return ResultadoDaAcao.Feito(MensagemDaBaixa(r.Valor, detalhes), valor: r.Valor.Valor);
    }

    /// <summary>"Guia 1231 baixada · + R$ … no recebível de {convênio} · competência 11/2026" (ux-texto-f1.md; sem Desfazer).</summary>
    public static string MensagemDaBaixa(ResumoDaBaixa resumo, IReadOnlyList<DetalheDaGuia> detalhes)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        ArgumentNullException.ThrowIfNull(detalhes);
        var cabeca = resumo.Guias == 1 && detalhes.Count == 1 ? $"Guia {detalhes[0].Numero} registrada" : $"{resumo.Guias} guias registradas";
        var convenios = detalhes.Select(d => d.Convenio).Distinct().ToList();
        var onde = convenios.Count == 1 ? $"no recebível de {convenios[0]}" : $"nos recebíveis de {convenios.Count} convênios";
        var competencias = detalhes.Select(d => d.Competencia).Distinct().Order().Select(c => c.ToString("MM/yyyy", CultureInfo.InvariantCulture)).ToList();
        var comp = competencias.Count == 0 ? string.Empty : $" · mês {string.Join(", ", competencias)}";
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
        if (r.Sucesso) return ResultadoDaAcao.Feito("Guia pronta para registrar.", guiaId);
        return ResultadoDaAcao.Recusado(r.Mensagem ?? "A guia não ficou pronta.");
    }

    public async Task<ResultadoDaAcao> RegistrarPagamentoAsync(Guid guiaId, decimal valorPago, DateOnly data, string? motivoDaGlosa = null, CancellationToken ct = default)
    {
        var r = await servico.RegistrarRetornoAsync(guiaId, valorPago, string.IsNullOrWhiteSpace(motivoDaGlosa) ? null : motivoDaGlosa.Trim(), data, ct);
        var glosada = r.Sucesso && (await consultas.ObterGuiaAsync(guiaId, ct)) is { Situacao: SituacaoDaGuia.EmRecurso } g ? g.ValorGlosado : null;
        return Traducao.Acao(r, MensagemDoRetorno(glosada), new Dictionary<string, string> { ["valorPago"] = "Valor", ["data"] = "Data", ["motivoDaGlosa"] = "MotivoDaGlosa" });
    }

    /// <summary>O que a tela diz depois do retorno: pago inteiro, ou glosa (com o valor) que foi para recurso.</summary>
    public static string MensagemDoRetorno(decimal? valorGlosado) =>
        valorGlosado is { } glosa ? $"Glosa de {Formato.Dinheiro(glosa)} registrada: a guia foi para recurso." : "Pagamento da operadora registrado.";

    public Task<IReadOnlyList<OpcaoDeLista>> PacientesAsync(string? busca, CancellationToken ct = default) =>
        contrapartes.BuscarOpcoesAsync(busca, TipoDeContraparte.Paciente, ct);

    public Task<PreenchimentoDaGuia?> PreencherAsync(Guid pacienteId, Guid? convenioId, Guid? profissionalId, CancellationToken ct = default) =>
        cadastros.PreencherNovaGuiaAsync(pacienteId, convenioId, profissionalId, ct);

    public Task<IReadOnlyList<ItemDeProfissional>> ProfissionaisAsync(CancellationToken ct = default) => cadastros.ListarProfissionaisAsync(false, ct);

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
