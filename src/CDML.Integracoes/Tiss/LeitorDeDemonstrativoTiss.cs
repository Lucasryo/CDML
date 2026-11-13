using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Tiss;

/// <summary>
/// Lê o XML TISS de retorno da operadora: demonstrativo de análise de conta (guia a guia e item a item, com as glosas) ou
/// demonstrativo de pagamento (por data, lote e guia). Tolerante: valida contra os XSD e devolve as falhas, mas lê o que
/// der, porque a conciliação não pode depender de um arquivo perfeito. Nunca lança exceção por arquivo ruim.
/// O hash do epílogo é recalculado (conteúdo das tags de cabeçalho e corpo, sem espaço entre tags, MD5 em ISO-8859-1) e
/// comparado sem diferenciar maiúsculas.
/// </summary>
public sealed class LeitorDeDemonstrativoTiss : ILeitorDeDemonstrativoTiss
{
    private static readonly XNamespace Ans = ValidadorTiss.Namespace;

    public DemonstrativoTissLido Ler(Stream xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        byte[] bytes;
        using (var memoria = new MemoryStream())
        {
            xml.CopyTo(memoria);
            bytes = memoria.ToArray();
        }

        if (bytes.Length == 0) return Vazio([new FalhaTiss(0, 0, null, "O arquivo está vazio.")]);

        var falhas = new List<FalhaTiss>();
        using (var validacao = new MemoryStream(bytes, writable: false))
        {
            falhas.AddRange(ValidadorTiss.Validar(validacao));
        }

        XDocument documento;
        try
        {
            using var leitura = new MemoryStream(bytes, writable: false);
            documento = XDocument.Load(XmlReader.Create(leitura, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }), LoadOptions.SetLineInfo);
        }
        catch (XmlException)
        {
            return Vazio(falhas); // a falha de XML mal formado já veio do validador, com a linha
        }

        var raiz = documento.Root;
        if (raiz is null || raiz.Name != Ans + "mensagemTISS")
        {
            return Vazio(falhas.Count > 0 ? falhas : [new FalhaTiss(1, 1, null, "Este arquivo não é uma mensagem TISS.")]);
        }

        var versao = Texto(raiz.Element(Ans + "cabecalho")?.Element(Ans + "Padrao"));
        if (versao is not null && versao != ValidadorTiss.Versao)
        {
            falhas.Insert(0, new FalhaTiss(0, 0, "Padrao", $"O arquivo está na versão {versao} do padrão TISS; a conferência foi feita com os esquemas da {ValidadorTiss.Versao}. Os valores foram lidos mesmo assim: confira as diferenças."));
        }

        var hashConfere = ConferirHash(raiz);
        if (!hashConfere)
        {
            falhas.Add(new FalhaTiss(0, 0, "hash", "O hash do arquivo não confere com o conteúdo: o arquivo pode ter sido alterado depois de gerado. Os valores foram lidos; confira com a operadora antes de baixar."));
        }

        var analises = raiz.Descendants(Ans + "demonstrativoAnaliseConta").ToList();
        var pagamento = raiz.Descendants(Ans + "demonstrativoPagamento").FirstOrDefault();
        try
        {
            if (analises.Count > 0) return LerAnalises(analises, versao, falhas, hashConfere);
            if (pagamento is not null) return LerPagamento(pagamento, versao, falhas, hashConfere);
        }
        catch (FormatException ex)
        {
            falhas.Add(new FalhaTiss(0, 0, null, "Um valor ou data do demonstrativo não pôde ser lido: o arquivo não segue o padrão. Peça à operadora o arquivo de novo.", ex.Message));
            return Vazio(falhas);
        }

        falhas.Add(new FalhaTiss(0, 0, null, "O arquivo é uma mensagem TISS, mas não traz demonstrativo de análise de conta nem de pagamento."));
        return Vazio(falhas) with { Versao = versao, HashConfere = hashConfere };
    }

    private static DemonstrativoTissLido LerAnalises(List<XElement> analises, string? versao, List<FalhaTiss> falhas, bool hashConfere)
    {
        var cab = analises[0].Element(Ans + "cabecalhoDemonstrativo");
        var guias = new List<GuiaDemonstrada>();
        foreach (var analise in analises)
        {
            foreach (var protocolo in analise.Descendants(Ans + "dadosProtocolo"))
            {
                var lote = Texto(protocolo.Element(Ans + "numeroLotePrestador")) ?? string.Empty;
                var numeroProtocolo = Texto(protocolo.Element(Ans + "numeroProtocolo"));
                foreach (var g in protocolo.Elements(Ans + "relacaoGuias"))
                {
                    var itens = g.Elements(Ans + "detalhesGuia").Select(Item).ToList();
                    var glosasDaGuia = g.Elements(Ans + "motivoGlosaGuia").Select(m => new GlosaTiss(Texto(m.Element(Ans + "codigoGlosa")) ?? string.Empty, null, Texto(m.Element(Ans + "descricaoGlosa")))).ToList();
                    var glosado = Valor(g.Element(Ans + "valorGlosaGuia")) ?? itens.Sum(i => i.ValorGlosado);
                    guias.Add(new GuiaDemonstrada(
                        lote,
                        numeroProtocolo,
                        Texto(g.Element(Ans + "numeroGuiaPrestador")) ?? string.Empty,
                        Texto(g.Element(Ans + "numeroGuiaOperadora")),
                        Texto(g.Element(Ans + "numeroCarteira")),
                        Valor(g.Element(Ans + "valorInformadoGuia")),
                        Valor(g.Element(Ans + "valorProcessadoGuia")) ?? 0m,
                        Valor(g.Element(Ans + "valorLiberadoGuia")) ?? 0m,
                        glosado,
                        glosasDaGuia,
                        itens,
                        Situacao: Texto(g.Element(Ans + "situacaoGuia"))));
                }
            }
        }

        return new DemonstrativoTissLido(TipoDeDemonstrativoTiss.AnaliseDeConta, versao,
            Texto(cab?.Element(Ans + "registroANS")), Texto(cab?.Element(Ans + "numeroDemonstrativo")),
            Texto(cab?.Element(Ans + "nomeOperadora")), Data(cab?.Element(Ans + "dataEmissao")),
            guias, [], falhas, hashConfere);
    }

    private static ItemDemonstrado Item(XElement d)
    {
        var procedimento = d.Element(Ans + "procedimento");
        var glosas = d.Elements(Ans + "relacaoGlosa")
            .Select(r => new GlosaTiss(Texto(r.Element(Ans + "tipoGlosa")) ?? string.Empty, Valor(r.Element(Ans + "valorGlosa"))))
            .ToList();
        return new ItemDemonstrado(
            int.TryParse(Texto(d.Element(Ans + "sequencialItem")), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seq) ? seq : 0,
            Data(d.Element(Ans + "dataRealizacao")),
            Texto(procedimento?.Element(Ans + "codigoTabela")) ?? string.Empty,
            Texto(procedimento?.Element(Ans + "codigoProcedimento")) ?? string.Empty,
            Texto(procedimento?.Element(Ans + "descricaoProcedimento")),
            Valor(d.Element(Ans + "qtdExecutada")) ?? 0m,
            Valor(d.Element(Ans + "valorInformado")) ?? 0m,
            Valor(d.Element(Ans + "valorProcessado")) ?? 0m,
            Valor(d.Element(Ans + "valorLiberado")) ?? 0m,
            glosas.Sum(g => g.Valor ?? 0m),
            glosas);
    }

    private static DemonstrativoTissLido LerPagamento(XElement pagamento, string? versao, List<FalhaTiss> falhas, bool hashConfere)
    {
        var cab = pagamento.Element(Ans + "cabecalhoDemonstrativo");
        var guias = new List<GuiaDemonstrada>();
        var pagamentos = new List<PagamentoDemonstrado>();
        foreach (var porData in pagamento.Descendants(Ans + "pagamentosPorData"))
        {
            var dados = porData.Element(Ans + "dadosPagamento");
            var data = Data(dados?.Element(Ans + "dataPagamento"));
            foreach (var protocolo in porData.Descendants(Ans + "relacaoProtocolos"))
            {
                var lote = Texto(protocolo.Element(Ans + "numeroLote")) ?? string.Empty;
                var numeroProtocolo = Texto(protocolo.Element(Ans + "numeroProtocolo"));
                foreach (var g in protocolo.Elements(Ans + "guiasDoLote"))
                {
                    guias.Add(new GuiaDemonstrada(
                        lote,
                        numeroProtocolo,
                        Texto(g.Element(Ans + "numeroGuiaPrestador")) ?? string.Empty,
                        Texto(g.Element(Ans + "numeroGuiaOperadora")),
                        null,
                        null,
                        Valor(g.Element(Ans + "valorProcessadoGuia")) ?? 0m,
                        Valor(g.Element(Ans + "valorLiberadoGuia")) ?? 0m,
                        Valor(g.Element(Ans + "valorGlosaGuia")) ?? 0m,
                        [],
                        [],
                        data));
                }
            }

            var brutos = porData.Element(Ans + "totaisBrutosPorData");
            var liquidos = porData.Element(Ans + "totaisLiquidosPorData");
            if (data is { } d)
            {
                pagamentos.Add(new PagamentoDemonstrado(
                    d,
                    Texto(dados?.Element(Ans + "formaPagamento")) ?? string.Empty,
                    Texto(dados?.Element(Ans + "banco")),
                    Texto(dados?.Element(Ans + "agencia")),
                    Texto(dados?.Element(Ans + "nrContaCheque")),
                    Valor(brutos?.Element(Ans + "totaLiberadoPorData")) ?? 0m, // "totaLiberado": assim, sem o "l", no padrão
                    Valor(brutos?.Element(Ans + "totalGlosaPorData")) ?? 0m,
                    Valor(liquidos?.Element(Ans + "totalDebitosPorData")) ?? 0m,
                    Valor(liquidos?.Element(Ans + "totalCreditosPorData")) ?? 0m,
                    Valor(liquidos?.Element(Ans + "liquidoPorData")) ?? 0m));
            }
        }

        return new DemonstrativoTissLido(TipoDeDemonstrativoTiss.Pagamento, versao,
            Texto(cab?.Element(Ans + "registroANS")), Texto(cab?.Element(Ans + "numeroDemonstrativo")),
            Texto(cab?.Element(Ans + "nomeOperadora")), Data(cab?.Element(Ans + "dataEmissao")),
            guias, pagamentos, falhas, hashConfere);
    }

    private static bool ConferirHash(XElement raiz)
    {
        var informado = Texto(raiz.Element(Ans + "epilogo")?.Element(Ans + "hash"));
        var cabecalho = raiz.Element(Ans + "cabecalho");
        var corpo = raiz.Element(Ans + "operadoraParaPrestador") ?? raiz.Element(Ans + "prestadorParaOperadora");
        if (informado is null || cabecalho is null || corpo is null) return false;
        return string.Equals(GeradorDeLoteTiss.CalcularHash(cabecalho, corpo), informado, StringComparison.OrdinalIgnoreCase);
    }

    private static string? Texto(XElement? e) => string.IsNullOrWhiteSpace(e?.Value) ? null : e.Value.Trim();

    private static decimal? Valor(XElement? e) =>
        Texto(e) is { } t ? decimal.Parse(t, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : null;

    private static DateOnly? Data(XElement? e) =>
        Texto(e) is { } t ? DateOnly.FromDateTime(XmlConvert.ToDateTime(t, XmlDateTimeSerializationMode.Unspecified)) : null;

    private static DemonstrativoTissLido Vazio(IReadOnlyList<FalhaTiss> falhas) =>
        new(TipoDeDemonstrativoTiss.Nenhum, null, null, null, null, null, [], [], falhas, false);
}
