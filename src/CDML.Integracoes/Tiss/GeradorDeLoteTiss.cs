using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Tiss;

/// <summary>
/// Gera o lote de guias TISS 4.03.00 (ENVIO_LOTE_GUIAS) a partir do <see cref="LoteParaTiss"/>.
/// <para>Arquivo em ISO-8859-1, sem indentação (nenhum espaço entre tags: o hash é o mesmo para quem o recalcular com ou
/// sem os espaços). Hash: MD5, em hexadecimal minúsculo, da concatenação do conteúdo de todas as tags do cabeçalho e do
/// corpo, na ordem do arquivo, sem os nomes das tags e sem o epílogo, com o texto em ISO-8859-1 (Componente
/// Organizacional, item 148).</para>
/// <para>Um tipo de guia por lote é garantido pelo tipo do lote (<see cref="LoteDeConsultasTiss"/> ou
/// <see cref="LoteDeSpSadtTiss"/>). Antes de gerar, confere o que o XSD não consegue dizer bem (até 100 guias, número de
/// guia repetido, caractere fora do ISO-8859-1); depois de gerar, valida o arquivo contra os XSD oficiais. Com qualquer
/// falha, <see cref="LoteTissGerado.Valido"/> é falso e o arquivo não deve ser enviado.</para>
/// </summary>
public sealed class GeradorDeLoteTiss : IGeradorDeLoteTiss
{
    private const int MaximoDeGuias = 100;
    private static readonly XNamespace Ans = ValidadorTiss.Namespace;
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    public IReadOnlyList<string> VersoesSuportadas => ValidadorTiss.Versoes;

    public IReadOnlyList<FalhaTiss> Validar(Stream xml, string versao) => ValidadorTiss.Validar(xml, versao);

    /// <summary>
    /// Gera na versão pedida (a do cadastro do convênio). Hoje só a 4.03.00 existe; versão nova que mude a estrutura das
    /// guias ganha o seu próprio montador aqui, escolhido pela versão.
    /// </summary>
    public LoteTissGerado Gerar(LoteParaTiss lote, string versao)
    {
        ArgumentNullException.ThrowIfNull(lote);
        if (!ValidadorTiss.Suporta(versao))
        {
            return new LoteTissGerado(versao, NomeDoArquivo(lote), string.Empty, [], string.Empty, [ValidadorTiss.VersaoNaoSuportada(versao)]);
        }

        var falhas = ConferirAntes(lote);
        if (falhas.Count > 0)
        {
            return new LoteTissGerado(versao, NomeDoArquivo(lote), string.Empty, [], string.Empty, falhas);
        }

        var textos = new List<FalhaTiss>();
        var cabecalho = Cabecalho(lote, versao, textos);
        var guias = lote switch
        {
            LoteDeConsultasTiss c => c.Guias.Select(g => Consulta(g, lote, textos)),
            LoteDeSpSadtTiss s => s.Guias.Select(g => SpSadt(g, lote, textos)),
            _ => throw new ArgumentException("Tipo de lote TISS desconhecido.", nameof(lote)),
        };
        var corpo = new XElement(Ans + "prestadorParaOperadora",
            new XElement(Ans + "loteGuias",
                E("numeroLote", lote.NumeroLote, textos),
                new XElement(Ans + "guiasTISS", guias.ToList())));

        if (textos.Count > 0)
        {
            return new LoteTissGerado(versao, NomeDoArquivo(lote), string.Empty, [], string.Empty, textos);
        }

        var hash = CalcularHash(cabecalho, corpo);
        var documento = new XDocument(
            new XElement(Ans + "mensagemTISS",
                new XAttribute(XNamespace.Xmlns + "ans", Ans.NamespaceName),
                cabecalho, corpo,
                new XElement(Ans + "epilogo", new XElement(Ans + "hash", hash))));

        var bytes = Escrever(documento);
        using var leitura = new MemoryStream(bytes, writable: false);
        var validacao = ValidadorTiss.Validar(leitura, versao);
        return new LoteTissGerado(versao, NomeDoArquivo(lote), Encoding.Latin1.GetString(bytes), bytes, hash, validacao);
    }

    /// <summary>
    /// O hash do padrão: o conteúdo de todas as tags (os valores, sem os nomes) de cabeçalho e corpo, na ordem do arquivo,
    /// em ISO-8859-1, passado pelo MD5. Espaço entre tags não entra (este gerador nem escreve).
    /// </summary>
    public static string CalcularHash(params XElement[] partes)
    {
        ArgumentNullException.ThrowIfNull(partes);
        XNamespace ds = "http://www.w3.org/2000/09/xmldsig#";
        var conteudo = new StringBuilder();
        foreach (var parte in partes)
        {
            // Entram os textos das tags sem tags filhas, na ordem do arquivo; ficam de fora a assinatura digital
            // (ds:Signature, em qualquer nível) e o espaço entre tags (a mesma leitura do tools/tiss/validar.py).
            foreach (var folha in parte.DescendantsAndSelf().Where(e => !e.HasElements && e.Name.Namespace != ds && !e.Ancestors().Any(a => a.Name == ds + "Signature")))
            {
                conteudo.Append(string.Concat(folha.Nodes().OfType<XText>().Select(t => t.Value)));
            }
        }

#pragma warning disable CA5351 // MD5 é o que o padrão TISS exige no epílogo; não é uso criptográfico de segurança.
        var md5 = MD5.HashData(Encoding.Latin1.GetBytes(conteudo.ToString()));
#pragma warning restore CA5351
        return Convert.ToHexString(md5).ToLowerInvariant();
    }

    private static List<FalhaTiss> ConferirAntes(LoteParaTiss lote)
    {
        var falhas = new List<FalhaTiss>();
        void Falha(string frase, string? campo = null) => falhas.Add(new FalhaTiss(0, 0, campo, frase));

        if (string.IsNullOrWhiteSpace(lote.NumeroLote)) Falha("O lote está sem número.", "numeroLote");
        if (string.IsNullOrWhiteSpace(lote.SequencialTransacao)) Falha("O lote está sem o sequencial da transação.", "sequencialTransacao");
        var numeros = lote switch
        {
            LoteDeConsultasTiss c => (c.Guias ?? []).Select(g => g.NumeroGuiaPrestador).ToList(),
            LoteDeSpSadtTiss s => (s.Guias ?? []).Select(g => g.NumeroGuiaPrestador).ToList(),
            _ => [],
        };
        if (numeros.Count == 0) Falha("O lote está sem guias.", "guiasTISS");
        if (numeros.Count > MaximoDeGuias) Falha($"O padrão aceita até {MaximoDeGuias} guias por lote; este tem {numeros.Count}. Divida em mais de um lote.", "guiasTISS");
        foreach (var repetido in numeros.GroupBy(n => n, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key))
        {
            Falha($"A guia {repetido} aparece mais de uma vez no lote.", "numeroGuiaPrestador");
        }

        foreach (var guia in (lote as LoteDeSpSadtTiss)?.Guias ?? [])
        {
            if (guia.Procedimentos is not { Count: > 0 }) Falha($"A guia {guia.NumeroGuiaPrestador} está sem procedimentos executados.", "procedimentosExecutados");
            foreach (var seq in (guia.Procedimentos ?? []).GroupBy(p => p.Sequencial).Where(g => g.Count() > 1).Select(g => g.Key))
            {
                Falha($"A guia {guia.NumeroGuiaPrestador} tem dois itens com o sequencial {seq}.", "sequencialItem");
            }
        }

        return falhas;
    }

    private static XElement Cabecalho(LoteParaTiss lote, string versao, List<FalhaTiss> textos)
    {
        var quando = lote.GeradoEm.ToOffset(Brasilia);
        var id = lote.Prestador.Identificacao;
        var origem = id.Tipo switch
        {
            TipoDeIdentificacaoTiss.Cnpj => E("CNPJ", id.Valor, textos),
            TipoDeIdentificacaoTiss.Cpf => E("CPF", id.Valor, textos),
            _ => E("codigoPrestadorNaOperadora", id.Valor, textos),
        };
        return new XElement(Ans + "cabecalho",
            new XElement(Ans + "identificacaoTransacao",
                E("tipoTransacao", "ENVIO_LOTE_GUIAS", textos),
                E("sequencialTransacao", lote.SequencialTransacao, textos),
                E("dataRegistroTransacao", Data(DateOnly.FromDateTime(quando.DateTime)), textos),
                E("horaRegistroTransacao", quando.ToString("HH:mm:ss", CultureInfo.InvariantCulture), textos)),
            new XElement(Ans + "origem", new XElement(Ans + "identificacaoPrestador", origem)),
            new XElement(Ans + "destino", E("registroANS", lote.Operadora.RegistroAns, textos)),
            E("Padrao", versao, textos));
    }

    private static XElement Contratado(IdentificacaoTiss id, List<FalhaTiss> textos) => id.Tipo switch
    {
        TipoDeIdentificacaoTiss.Cnpj => E("cnpjContratado", id.Valor, textos),
        TipoDeIdentificacaoTiss.Cpf => E("cpfContratado", id.Valor, textos),
        _ => E("codigoPrestadorNaOperadora", id.Valor, textos),
    };

    private static XElement Beneficiario(BeneficiarioTiss b, List<FalhaTiss> textos) =>
        new(Ans + "dadosBeneficiario", E("numeroCarteira", b.NumeroCarteira, textos), E("atendimentoRN", b.AtendimentoRecemNascido ? "S" : "N", textos));

    private static IEnumerable<XElement> Profissional(ProfissionalTiss p, List<FalhaTiss> textos)
    {
        if (!string.IsNullOrWhiteSpace(p.Nome)) yield return E("nomeProfissional", p.Nome, textos);
        yield return E("conselhoProfissional", p.Conselho, textos);
        yield return E("numeroConselhoProfissional", p.NumeroNoConselho, textos);
        yield return E("UF", p.Uf, textos);
        yield return E("CBOS", p.Cbos, textos);
    }

    private static XElement Consulta(GuiaConsultaTiss g, LoteParaTiss lote, List<FalhaTiss> textos) =>
        new(Ans + "guiaConsulta",
            new XElement(Ans + "cabecalhoConsulta", E("registroANS", lote.Operadora.RegistroAns, textos), E("numeroGuiaPrestador", g.NumeroGuiaPrestador, textos)),
            Opcional("numeroGuiaOperadora", g.NumeroGuiaOperadora, textos),
            Beneficiario(g.Beneficiario, textos),
            new XElement(Ans + "contratadoExecutante", Contratado(lote.Prestador.Identificacao, textos), E("CNES", lote.Prestador.Cnes, textos)),
            new XElement(Ans + "profissionalExecutante", Profissional(g.Executante, textos)),
            E("indicacaoAcidente", g.IndicacaoAcidente, textos),
            new XElement(Ans + "dadosAtendimento",
                E("regimeAtendimento", g.RegimeAtendimento, textos),
                E("dataAtendimento", Data(g.DataAtendimento), textos),
                E("tipoConsulta", g.TipoConsulta, textos),
                new XElement(Ans + "procedimento",
                    E("codigoTabela", g.Procedimento.CodigoTabela, textos),
                    E("codigoProcedimento", g.Procedimento.Codigo, textos),
                    E("valorProcedimento", Dinheiro(g.Valor), textos))),
            Opcional("observacao", g.Observacao, textos));

    private static XElement SpSadt(GuiaSpSadtTiss g, LoteParaTiss lote, List<FalhaTiss> textos)
    {
        var solicitante = g.Solicitante ?? lote.Prestador;
        var total = g.Procedimentos.Sum(p => p.ValorTotal);
        return new XElement(Ans + "guiaSP-SADT",
            new XElement(Ans + "cabecalhoGuia",
                E("registroANS", lote.Operadora.RegistroAns, textos),
                E("numeroGuiaPrestador", g.NumeroGuiaPrestador, textos),
                Opcional("guiaPrincipal", g.GuiaPrincipal, textos)),
            g.Autorizacao is { } a
                ? new XElement(Ans + "dadosAutorizacao",
                    Opcional("numeroGuiaOperadora", a.NumeroGuiaOperadora, textos),
                    E("dataAutorizacao", Data(a.Data), textos),
                    Opcional("senha", a.Senha, textos),
                    a.ValidadeDaSenha is { } v ? E("dataValidadeSenha", Data(v), textos) : null)
                : null,
            Beneficiario(g.Beneficiario, textos),
            new XElement(Ans + "dadosSolicitante",
                new XElement(Ans + "contratadoSolicitante", Contratado(solicitante.Identificacao, textos)),
                E("nomeContratadoSolicitante", solicitante.Nome, textos),
                new XElement(Ans + "profissionalSolicitante", Profissional(g.ProfissionalSolicitante, textos))),
            new XElement(Ans + "dadosSolicitacao",
                g.DataSolicitacao is { } ds ? E("dataSolicitacao", Data(ds), textos) : null,
                E("caraterAtendimento", g.CaraterAtendimento, textos),
                Opcional("indicacaoClinica", g.IndicacaoClinica, textos)),
            new XElement(Ans + "dadosExecutante",
                new XElement(Ans + "contratadoExecutante", Contratado(lote.Prestador.Identificacao, textos)),
                E("CNES", lote.Prestador.Cnes, textos)),
            new XElement(Ans + "dadosAtendimento",
                E("tipoAtendimento", g.TipoAtendimento, textos),
                E("indicacaoAcidente", g.IndicacaoAcidente, textos),
                E("regimeAtendimento", g.RegimeAtendimento, textos)),
            new XElement(Ans + "procedimentosExecutados", g.Procedimentos.OrderBy(p => p.Sequencial).Select(p =>
                new XElement(Ans + "procedimentoExecutado",
                    E("sequencialItem", p.Sequencial.ToString(CultureInfo.InvariantCulture), textos),
                    E("dataExecucao", Data(p.Data), textos),
                    new XElement(Ans + "procedimento",
                        E("codigoTabela", p.Procedimento.CodigoTabela, textos),
                        E("codigoProcedimento", p.Procedimento.Codigo, textos),
                        E("descricaoProcedimento", p.Procedimento.Descricao, textos)),
                    E("quantidadeExecutada", p.Quantidade.ToString(CultureInfo.InvariantCulture), textos),
                    E("reducaoAcrescimo", p.ReducaoAcrescimo.ToString("0.00", CultureInfo.InvariantCulture), textos),
                    E("valorUnitario", Dinheiro(p.ValorUnitario), textos),
                    E("valorTotal", Dinheiro(p.ValorTotal), textos)))),
            Opcional("observacao", g.Observacao, textos),
            new XElement(Ans + "valorTotal",
                E("valorProcedimentos", Dinheiro(total), textos),
                E("valorTotalGeral", Dinheiro(total), textos)));
    }

    private static XElement? Opcional(string nome, string? valor, List<FalhaTiss> textos) =>
        string.IsNullOrWhiteSpace(valor) ? null : E(nome, valor, textos);

    /// <summary>
    /// Uma tag com texto. O texto vai como está (aparado), só trocando a pontuação tipográfica comum pelo equivalente do
    /// ISO-8859-1; o que sobrar fora do ISO-8859-1 vira falha, porque mudaria o hash ao ser gravado.
    /// </summary>
    private static XElement E(string nome, string? valor, List<FalhaTiss> textos)
    {
        var texto = Latin1(valor?.Trim() ?? string.Empty);
        if (texto.Any(c => c > 'ÿ'))
        {
            textos.Add(new FalhaTiss(0, 0, nome, $"O campo {nome} tem caractere que o padrão TISS não aceita (fora do ISO-8859-1): \"{texto}\". Troque o caractere e gere de novo."));
        }

        return new XElement(Ans + nome, texto);
    }

    private static string Latin1(string texto)
    {
        if (texto.All(c => c <= 'ÿ')) return texto;
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            sb.Append(c switch
            {
                '–' or '—' or '−' => "-",
                '‘' or '’' => "'",
                '“' or '”' => "\"",
                '…' => "...",
                ' ' => " ",
                _ => c.ToString(),
            });
        }

        return sb.ToString();
    }

    private static string Data(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Dinheiro(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string NomeDoArquivo(LoteParaTiss lote)
    {
        var numero = new string((lote.NumeroLote ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray());
        return $"lote-tiss-{(numero.Length == 0 ? "sem-numero" : numero)}.xml";
    }

    /// <summary>A declaração vai escrita à mão, com "ISO-8859-1" em maiúsculas como nos exemplos da ANS; o resto sem indentação.</summary>
    private static byte[] Escrever(XDocument documento)
    {
        using var memoria = new MemoryStream();
        memoria.Write(Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>"));
        var configuracao = new XmlWriterSettings { Encoding = Encoding.Latin1, Indent = false, OmitXmlDeclaration = true };
        using (var escritor = XmlWriter.Create(memoria, configuracao))
        {
            documento.Save(escritor);
        }

        return memoria.ToArray();
    }
}
