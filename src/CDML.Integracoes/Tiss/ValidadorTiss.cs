using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Tiss;

/// <summary>
/// Os XSD oficiais da versão, carregados uma vez dos recursos embutidos (sem rede: o DTD externo do xmldsig não é buscado)
/// e a validação de um XML contra eles, com cada falha na linha, no caminho da tag e numa frase em português.
/// </summary>
internal static partial class ValidadorTiss
{
    /// <summary>A versão mais nova disponível: a que vale quando o arquivo lido não diz a dele.</summary>
    public const string VersaoAtual = "4.03.00";
    public const string Namespace = "http://www.ans.gov.br/padroes/tiss/schemas";

    /// <summary>Versão → XSD raiz, embutido como tiss/&lt;versão&gt;/&lt;arquivo&gt;. Versão nova entra aqui e no .csproj.</summary>
    private static readonly Dictionary<string, string> Raizes = new(StringComparer.Ordinal) { ["4.03.00"] = "tissV4_03_00.xsd" };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<XmlSchemaSet>> Esquemas = new(StringComparer.Ordinal);

    public static IReadOnlyList<string> Versoes { get; } = Raizes.Keys.Order(StringComparer.Ordinal).ToList();

    public static bool Suporta(string? versao) => versao is not null && Raizes.ContainsKey(versao);

    public static FalhaTiss VersaoNaoSuportada(string? versao) => new(0, 0, "Padrao",
        $"A versão {versao} do padrão TISS não está disponível no sistema. Versões disponíveis: {string.Join(", ", Versoes)}. Confira a versão no cadastro do convênio.");

    /// <summary>Os rótulos de algumas tags, para a frase; o resto vai com o nome TISS da tag, que é o que o suporte da operadora usa.</summary>
    private static readonly Dictionary<string, string> Rotulos = new(StringComparer.Ordinal)
    {
        ["numeroCarteira"] = "número da carteira",
        ["numeroGuiaPrestador"] = "número da guia do prestador",
        ["numeroGuiaOperadora"] = "número da guia na operadora",
        ["registroANS"] = "registro ANS da operadora",
        ["CNES"] = "CNES",
        ["CBOS"] = "CBO do profissional",
        ["conselhoProfissional"] = "conselho profissional",
        ["numeroConselhoProfissional"] = "número no conselho",
        ["UF"] = "UF do conselho",
        ["codigoProcedimento"] = "código do procedimento",
        ["codigoTabela"] = "tabela do procedimento",
        ["valorProcedimento"] = "valor do procedimento",
        ["valorUnitario"] = "valor unitário",
        ["valorTotal"] = "valor total",
        ["dataAtendimento"] = "data do atendimento",
        ["tipoConsulta"] = "tipo de consulta",
        ["tipoAtendimento"] = "tipo de atendimento",
        ["numeroLote"] = "número do lote",
        ["sequencialTransacao"] = "sequencial da transação",
        ["codigoPrestadorNaOperadora"] = "código do prestador na operadora",
        ["cnpjContratado"] = "CNPJ do contratado",
        ["CNPJ"] = "CNPJ",
        ["hash"] = "hash",
    };

    public static IReadOnlyList<FalhaTiss> Validar(Stream xml, string versao)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (!Suporta(versao)) return [VersaoNaoSuportada(versao)];
        var falhas = new List<FalhaTiss>();
        var caminho = new List<string>();
        var contagem = new Dictionary<string, int>(StringComparer.Ordinal);
        var configuracao = new XmlReaderSettings
        {
            ValidationType = ValidationType.Schema,
            Schemas = Esquemas.GetOrAdd(versao, v => new Lazy<XmlSchemaSet>(() => Carregar(v), LazyThreadSafetyMode.ExecutionAndPublication)).Value,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ValidationFlags = XmlSchemaValidationFlags.ReportValidationWarnings,
        };

        XmlReader? leitor = null;
        var raizConferida = false;
        configuracao.ValidationEventHandler += (_, e) =>
        {
            var campo = caminho.Count > 0 ? caminho[^1] : null;
            falhas.Add(new FalhaTiss(e.Exception.LineNumber, e.Exception.LinePosition, Campo(campo), Frase(e.Message, caminho), e.Message));
        };

        try
        {
            using (leitor = XmlReader.Create(xml, configuracao))
            {
                while (leitor.Read())
                {
                    if (leitor.NodeType == XmlNodeType.Element)
                    {
                        if (!raizConferida)
                        {
                            raizConferida = true;
                            if (leitor.LocalName != "mensagemTISS" || leitor.NamespaceURI != Namespace)
                            {
                                var linha = (IXmlLineInfo)leitor;
                                falhas.Clear();
                                falhas.Add(new FalhaTiss(linha.LineNumber, linha.LinePosition, leitor.LocalName,
                                    "Este arquivo não é uma mensagem TISS (a primeira tag deveria ser mensagemTISS, no namespace da ANS)."));
                                break;
                            }
                        }

                        var nome = leitor.LocalName;
                        if (nome is "guiaConsulta" or "guiaSP-SADT" or "relacaoGuias" or "guiasDoLote" or "detalhesGuia" or "procedimentoExecutado")
                        {
                            contagem[nome] = contagem.GetValueOrDefault(nome) + 1;
                            nome = $"{nome}[{contagem[nome]}]";
                        }

                        if (!leitor.IsEmptyElement) caminho.Add(nome);
                    }
                    else if (leitor.NodeType == XmlNodeType.EndElement && caminho.Count > 0)
                    {
                        var saiu = caminho[^1];
                        caminho.RemoveAt(caminho.Count - 1);
                        // Ao sair de uma guia, os itens dela recomeçam a contar.
                        if (saiu.StartsWith("guia", StringComparison.Ordinal) || saiu.StartsWith("relacaoGuias", StringComparison.Ordinal))
                        {
                            contagem.Remove("procedimentoExecutado");
                            contagem.Remove("detalhesGuia");
                        }
                    }
                }
            }
        }
        catch (XmlException ex)
        {
            falhas.Add(new FalhaTiss(ex.LineNumber, ex.LinePosition, null,
                "O arquivo não é um XML bem formado (tag aberta sem fechar, caractere inválido ou arquivo cortado). Gere ou baixe o arquivo de novo.", ex.Message));
            return falhas;
        }

        if (raizConferida && !falhas.Any(f => f.Frase.StartsWith("Este arquivo não é uma mensagem TISS", StringComparison.Ordinal)) && xml.CanSeek)
        {
            xml.Position = 0;
            if (ConferirHash(xml) is { } falhaDoHash) falhas.Add(falhaDoHash);
        }

        return falhas;
    }

    /// <summary>Recalcula o hash do epílogo (mesma regra do gerador) e compara sem diferenciar maiúsculas. Nulo quando confere.</summary>
    internal static FalhaTiss? ConferirHash(Stream xml)
    {
        var documento = System.Xml.Linq.XDocument.Load(XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }),
            System.Xml.Linq.LoadOptions.SetLineInfo);
        System.Xml.Linq.XNamespace ans = Namespace;
        var raiz = documento.Root!;
        var elementoDoHash = raiz.Element(ans + "epilogo")?.Element(ans + "hash");
        var cabecalho = raiz.Element(ans + "cabecalho");
        var corpo = raiz.Element(ans + "operadoraParaPrestador") ?? raiz.Element(ans + "prestadorParaOperadora");
        var informado = elementoDoHash?.Value.Trim();
        if (string.IsNullOrEmpty(informado) || cabecalho is null || corpo is null)
        {
            return new FalhaTiss(0, 0, "hash", "O arquivo está sem o hash no epílogo: a operadora recusa (glosa 5014). Gere o arquivo de novo pelo sistema.");
        }

        if (string.Equals(GeradorDeLoteTiss.CalcularHash(cabecalho, corpo), informado, StringComparison.OrdinalIgnoreCase)) return null;
        var linha = (IXmlLineInfo)elementoDoHash!;
        return new FalhaTiss(linha.LineNumber, linha.LinePosition, "hash",
            "O hash do epílogo não confere com o conteúdo: o arquivo foi alterado depois de gerado. A operadora recusa (glosa 5014); gere o arquivo de novo pelo sistema.");
    }

    private static XmlSchemaSet Carregar(string versao)
    {
        var resolvedor = new ResolvedorDeRecursos(versao);
        var conjunto = new XmlSchemaSet { XmlResolver = resolvedor };
        var configuracao = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = resolvedor };
        var arquivoRaiz = Raizes[versao];
        using var raiz = XmlReader.Create(resolvedor.Abrir(arquivoRaiz), configuracao, resolvedor.Base + arquivoRaiz);
        conjunto.Add(Namespace, raiz);
        conjunto.Compile();
        return conjunto;
    }

    private static string? Campo(string? passo) => passo is null ? null : Regex.Replace(passo, @"\[\d+\]$", string.Empty);

    /// <summary>Traduz a mensagem do validador do .NET (em inglês) numa frase que diz o que corrigir.</summary>
    internal static string Frase(string mensagem, IReadOnlyList<string> caminho)
    {
        var limpa = mensagem.Replace(Namespace + ":", string.Empty, StringComparison.Ordinal);
        var onde = Onde(caminho);

        var m = ValorInvalido().Match(limpa);
        if (m.Success)
        {
            var campo = Rotulo(m.Groups["campo"].Value);
            var valor = m.Groups["valor"].Value;
            var motivo = m.Groups["motivo"].Value;
            var porque = motivo switch
            {
                _ when motivo.Contains("Enumeration", StringComparison.Ordinal) => "o código não está na tabela do padrão TISS",
                _ when motivo.Contains("Pattern", StringComparison.Ordinal) => "o formato não é o que o padrão pede",
                _ when motivo.Contains("MaxLength", StringComparison.Ordinal) => "o texto passa do tamanho máximo",
                _ when motivo.Contains("MinLength", StringComparison.Ordinal) => "o campo não pode ficar vazio",
                _ when motivo.Contains("TotalDigits", StringComparison.Ordinal) || motivo.Contains("FractionDigits", StringComparison.Ordinal) => "o número tem dígitos demais",
                _ => "o valor não serve para este campo",
            };
            return valor.Length == 0
                ? $"{onde}{Maiuscula(campo)} está vazio: preencha antes de gerar o lote."
                : $"{onde}{Maiuscula(campo)} com \"{valor}\": {porque}.";
        }

        m = Incompleto().Match(limpa);
        if (m.Success)
        {
            return $"{onde}Falta {Esperados(m.Groups["esperado"].Value)} em {Rotulo(m.Groups["pai"].Value)}.";
        }

        m = FilhoInvalido().Match(limpa);
        if (m.Success && m.Groups["pai"].Value == "guiasTISS" && m.Groups["filho"].Value.StartsWith("guia", StringComparison.Ordinal))
        {
            return $"Um lote TISS leva um tipo de guia só: a {m.Groups["filho"].Value} não pode vir junto com as guias de outro tipo deste lote. Separe em lotes diferentes.";
        }

        if (m.Success)
        {
            var esperado = m.Groups["esperado"].Success && m.Groups["esperado"].Value.Length > 0 ? $" Era esperado: {Esperados(m.Groups["esperado"].Value)}." : string.Empty;
            return $"{onde}{Maiuscula(Rotulo(m.Groups["filho"].Value))} está fora do lugar ou sobrando em {Rotulo(m.Groups["pai"].Value)}.{esperado}";
        }

        m = TextoNaoPermitido().Match(limpa);
        if (m.Success)
        {
            return $"{onde}{Maiuscula(Rotulo(m.Groups["campo"].Value))} não aceita texto solto.";
        }

        m = RaizDesconhecida().Match(limpa);
        if (m.Success)
        {
            return "Este arquivo não é uma mensagem TISS (a primeira tag deveria ser mensagemTISS, no namespace da ANS).";
        }

        return $"{onde}O arquivo não segue o padrão TISS neste ponto.";
    }

    private static string Onde(IReadOnlyList<string> caminho)
    {
        var guia = caminho.LastOrDefault(p => p.StartsWith("guia", StringComparison.Ordinal) && p.Contains('[', StringComparison.Ordinal))
                   ?? caminho.LastOrDefault(p => p.StartsWith("relacaoGuias[", StringComparison.Ordinal));
        if (guia is null) return string.Empty;
        var numero = Regex.Match(guia, @"\[(\d+)\]").Groups[1].Value;
        var item = caminho.LastOrDefault(p => p.StartsWith("procedimentoExecutado[", StringComparison.Ordinal) || p.StartsWith("detalhesGuia[", StringComparison.Ordinal));
        var noItem = item is null ? string.Empty : $", item {Regex.Match(item, @"\[(\d+)\]").Groups[1].Value}";
        return $"Guia {numero} do arquivo{noItem}: ";
    }

    private static string Esperados(string lista)
    {
        var nomes = lista.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(n => Rotulo(n.Replace(Namespace + ":", string.Empty, StringComparison.Ordinal).Trim('\'', '.', ' ')))
            .Distinct()
            .ToList();
        return nomes.Count switch
        {
            0 => "um campo obrigatório",
            1 => nomes[0],
            _ => string.Join(", ", nomes.Take(nomes.Count - 1)) + " ou " + nomes[^1],
        };
    }

    private static string Rotulo(string tag) => Rotulos.TryGetValue(tag, out var r) ? r : tag;

    /// <summary>Só o rótulo em português ganha maiúscula; nome de tag TISS fica como no padrão (guiaSP-SADT, CBOS).</summary>
    private static string Maiuscula(string texto) =>
        texto.Length == 0 || !Rotulos.ContainsValue(texto) ? texto : char.ToUpperInvariant(texto[0]) + texto[1..];

    [GeneratedRegex(@"The '(?<campo>[^']+)' element is invalid - The value '(?<valor>[^']*)' is invalid according to its datatype '[^']*' - (?<motivo>.*)", RegexOptions.Singleline)]
    private static partial Regex ValorInvalido();

    [GeneratedRegex(@"The element '(?<pai>[^']+)'.* has incomplete content\. List of possible elements expected: '(?<esperado>[^']+)'", RegexOptions.Singleline)]
    private static partial Regex Incompleto();

    [GeneratedRegex(@"The element '(?<pai>[^']+)'.* has invalid child element '(?<filho>[^']+)'.*?(List of possible elements expected: '(?<esperado>[^']+)')?", RegexOptions.Singleline)]
    private static partial Regex FilhoInvalido();

    [GeneratedRegex(@"The element '(?<campo>[^']+)'.* cannot contain text", RegexOptions.Singleline)]
    private static partial Regex TextoNaoPermitido();

    [GeneratedRegex(@"The '(?<campo>[^']+)' element is not declared", RegexOptions.Singleline)]
    private static partial Regex RaizDesconhecida();

    /// <summary>Abre os XSD dos recursos embutidos; o que não for daqui (o DTD da W3C) volta vazio, sem rede.</summary>
    private sealed class ResolvedorDeRecursos(string versao) : XmlResolver
    {
        public string Base { get; } = $"tiss://{versao}/";

        public Stream Abrir(string arquivo) =>
            typeof(ValidadorTiss).Assembly.GetManifestResourceStream($"tiss/{versao}/{arquivo}")
            ?? throw new FileNotFoundException("XSD TISS não embutido no assembly.", arquivo);

        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            var arquivo = Path.GetFileName(absoluteUri.AbsolutePath);
            return Assembly.GetExecutingAssembly().GetManifestResourceStream($"tiss/{versao}/{arquivo}") ?? new MemoryStream();
        }

        public override Uri ResolveUri(Uri? baseUri, string? relativeUri) =>
            baseUri is null || !baseUri.IsAbsoluteUri ? new Uri(new Uri(Base), relativeUri) : new Uri(baseUri, relativeUri);
    }
}
