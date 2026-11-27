using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Notas;

/// <summary>Uma nota fiscal lida do XML, sem banco: o que a prévia precisa para decidir e o que a importação grava.</summary>
public sealed record NotaLida(
    TipoDeNota Tipo,
    string Chave,
    string Numero,
    string? Serie,
    DateOnly Emissao,
    decimal Valor,
    string EmitenteDocumento,
    string EmitenteNome,
    string? DestinatarioDocumento,
    string? DestinatarioNome,
    IReadOnlyList<DuplicataDaNota> Duplicatas,
    bool Cancelada);

/// <summary>Um arquivo do lote já aberto: o nome que a tela mostra ("lote.zip › nota.xml") e o conteúdo.</summary>
public sealed record ArquivoDoLote(string Nome, byte[] Conteudo)
{
    public bool Xml => Nome.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);

    public bool Pdf => Nome.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// A leitura de NF-e (modelo 55) e NFS-e (padrão nacional/ADN e ABRASF), num lugar só e sem banco. Segura por construção:
/// <list type="bullet">
/// <item>XML sem DTD nem entidade externa (XXE), sem resolver de URL, com limite de caracteres.</item>
/// <item>Zip lido em memória: o nome da entrada só vira rótulo (nada vai para o disco, então não há "zip slip"); limite de entradas,
/// de tamanho por entrada e no total, e de razão de compressão (bomba).</item>
/// </list>
/// Os nomes dos elementos são lidos pelo nome local (o namespace muda entre versões e municípios).
/// </summary>
public static class LeitorDeNotaFiscal
{
    public const int XmlMaximo = 2 * 1024 * 1024;
    public const int PdfMaximo = 10 * 1024 * 1024;
    public const int ZipMaximo = 50 * 1024 * 1024;
    public const long LoteMaximo = 50L * 1024 * 1024;
    public const int ArquivosNoLoteMaximo = 200;
    public const int EntradasNoZipMaximo = 500;
    public const int RazaoDeCompressaoMaxima = 100;

    /// <summary>
    /// Abre o lote: os XML e PDF soltos e os de dentro dos .zip (um nível). Devolve os arquivos e as recusas (arquivo, motivo). Lança
    /// <see cref="RegraVioladaException"/> quando o LOTE passa do limite (nada é lido).
    /// </summary>
    public static (List<ArquivoDoLote> Arquivos, List<(string Arquivo, string Motivo)> Recusados) AbrirLote(IReadOnlyList<ArquivoEnviado> enviados)
    {
        ArgumentNullException.ThrowIfNull(enviados);
        var arquivos = new List<ArquivoDoLote>();
        var recusados = new List<(string, string)>();
        long total = 0;
        void Somar(long n)
        {
            total += n;
            if (total > LoteMaximo)
            {
                throw new RegraVioladaException($"O lote passa de {LoteMaximo / (1024 * 1024)} MB: envie em partes menores.", "arquivos");
            }
        }

        foreach (var e in enviados)
        {
            var nome = string.IsNullOrWhiteSpace(e.Nome) ? "arquivo" : Path.GetFileName(e.Nome.Replace('\\', '/'));
            var conteudo = e.Conteudo ?? [];
            if (nome.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                if (conteudo.Length > ZipMaximo)
                {
                    recusados.Add((nome, $"O zip passa de {ZipMaximo / (1024 * 1024)} MB."));
                    continue;
                }

                Somar(0);
                try
                {
                    foreach (var dentro in AbrirZip(nome, conteudo, recusados, Somar))
                    {
                        arquivos.Add(dentro);
                    }
                }
                catch (InvalidDataException)
                {
                    recusados.Add((nome, "Não é um zip válido (ou está corrompido)."));
                }
            }
            else
            {
                if (Recusa(nome, conteudo.Length) is { } motivo)
                {
                    recusados.Add((nome, motivo));
                    continue;
                }

                Somar(conteudo.Length);
                arquivos.Add(new ArquivoDoLote(nome, conteudo));
            }

            if (arquivos.Count > ArquivosNoLoteMaximo)
            {
                throw new RegraVioladaException($"O lote passa de {ArquivosNoLoteMaximo} arquivos: envie em partes menores.", "arquivos");
            }
        }

        return (arquivos, recusados);
    }

    private static string? Recusa(string nome, long tamanho)
    {
        var xml = nome.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
        var pdf = nome.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        if (!xml && !pdf) return "Só XML, PDF ou zip.";
        if (xml && tamanho > XmlMaximo) return $"O XML passa de {XmlMaximo / (1024 * 1024)} MB.";
        if (pdf && tamanho > PdfMaximo) return $"O PDF passa de {PdfMaximo / (1024 * 1024)} MB.";
        return null;
    }

    private static List<ArquivoDoLote> AbrirZip(string nomeDoZip, byte[] conteudo, List<(string, string)> recusados, Action<long> somar)
    {
        var lista = new List<ArquivoDoLote>();
        using var memoria = new MemoryStream(conteudo, writable: false);
        using var zip = new ZipArchive(memoria, ZipArchiveMode.Read);
        if (zip.Entries.Count > EntradasNoZipMaximo)
        {
            recusados.Add((nomeDoZip, $"O zip tem mais de {EntradasNoZipMaximo} arquivos."));
            return lista;
        }

        foreach (var entrada in zip.Entries)
        {
            if (string.IsNullOrEmpty(entrada.Name)) continue; // pasta
            // Só o nome do arquivo vira rótulo; o caminho dentro do zip nunca é usado (nada vai para o disco).
            var rotulo = $"{nomeDoZip} › {entrada.Name}";
            if (entrada.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                recusados.Add((rotulo, "Zip dentro de zip não é aberto: extraia antes."));
                continue;
            }

            if (Recusa(entrada.Name, entrada.Length) is { } motivo)
            {
                recusados.Add((rotulo, motivo));
                continue;
            }

            if (entrada.CompressedLength > 0 && entrada.Length / entrada.CompressedLength > RazaoDeCompressaoMaxima)
            {
                recusados.Add((rotulo, "Compressão suspeita (bomba de zip): o arquivo não foi aberto."));
                continue;
            }

            var limite = entrada.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? XmlMaximo : PdfMaximo;
            using var origem = entrada.Open();
            using var destino = new MemoryStream();
            var buffer = new byte[81920];
            long lidos = 0;
            int n;
            var estourou = false;
            while ((n = origem.Read(buffer, 0, buffer.Length)) > 0)
            {
                lidos += n;
                if (lidos > limite)
                {
                    estourou = true; // o tamanho declarado mentiu: para de ler na hora
                    break;
                }

                destino.Write(buffer, 0, n);
            }

            if (estourou)
            {
                recusados.Add((rotulo, "O arquivo descompactado passa do limite."));
                continue;
            }

            somar(lidos);
            lista.Add(new ArquivoDoLote(rotulo, destino.ToArray()));
        }

        return lista;
    }

    /// <summary>As configurações de leitura segura: sem DTD, sem resolver externo, com limite de caracteres.</summary>
    public static XmlReaderSettings Configuracao() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = XmlMaximo * 2L,
        MaxCharactersFromEntities = 0,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Carrega o XML com segurança; nulo (com o motivo) se não for XML bem formado ou tiver DTD.</summary>
    public static XDocument? Carregar(byte[] conteudo, out string? motivo)
    {
        motivo = null;
        try
        {
            using var memoria = new MemoryStream(conteudo, writable: false);
            using var leitor = XmlReader.Create(memoria, Configuracao());
            return XDocument.Load(leitor, LoadOptions.None);
        }
        catch (XmlException e) when (e.Message.Contains("DTD", StringComparison.OrdinalIgnoreCase))
        {
            motivo = "O XML tem DTD (proibido por segurança).";
            return null;
        }
        catch (XmlException)
        {
            motivo = "Não é um XML bem formado.";
            return null;
        }
    }

    /// <summary>
    /// O evento de cancelamento de NF-e (procEventoNFe, tpEvento 110111) ou de NFS-e (pedRegEvento e101101 / NfseCancelamento): a
    /// chave cancelada; nulo se o XML não é um cancelamento.
    /// </summary>
    public static string? ChaveCancelada(XDocument xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var tpEvento = Texto(xml.Root, "tpEvento");
        if (tpEvento is "110111" && Texto(xml.Root, "chNFe") is { } chNFe) return SoDigitos(chNFe);
        if (tpEvento is "101101" && Texto(xml.Root, "chNFSe") is { } chNFSe) return SoDigitos(chNFSe);
        return null;
    }

    /// <summary>A nota do XML; nulo (com o motivo) quando não é NF-e modelo 55 nem NFS-e que o sistema lê.</summary>
    public static NotaLida? Ler(XDocument xml, out string? motivo)
    {
        ArgumentNullException.ThrowIfNull(xml);
        motivo = null;
        var raiz = xml.Root!;
        if (Primeiro(raiz, "infNFe") is { } infNFe) return LerNFe(raiz, infNFe, out motivo);
        if (Primeiro(raiz, "infNFSe") is { } infNFSe) return LerNFSeNacional(raiz, infNFSe, out motivo);
        if (Primeiro(raiz, "InfNfse") is { } infAbrasf) return LerNFSeAbrasf(raiz, infAbrasf, out motivo);
        motivo = "Não é NF-e nem NFS-e (o XML não tem infNFe, infNFSe nem InfNfse).";
        return null;
    }

    private static NotaLida? LerNFe(XElement raiz, XElement inf, out string? motivo)
    {
        motivo = null;
        var ide = Primeiro(inf, "ide");
        if (Texto(ide, "mod") is { } mod && mod != "55")
        {
            motivo = $"NF-e modelo {mod}: só o modelo 55 é importado.";
            return null;
        }

        var chave = SoDigitos(Texto(Primeiro(raiz, "infProt"), "chNFe") ?? (string?)inf.Attribute("Id"));
        if (chave.Length != 44)
        {
            motivo = "A NF-e não tem a chave de acesso de 44 dígitos.";
            return null;
        }

        var emit = Primeiro(inf, "emit");
        var dest = Primeiro(inf, "dest");
        var emissao = Data(Texto(ide, "dhEmi") ?? Texto(ide, "dEmi"));
        var valor = Valor(Texto(Primeiro(inf, "ICMSTot"), "vNF"));
        var emitDoc = Documento(emit);
        if (emissao is null || valor is null || emitDoc is null)
        {
            motivo = "A NF-e não tem a data de emissão, o valor total (vNF) ou o CNPJ/CPF do emitente.";
            return null;
        }

        var duplicatas = Todos(Primeiro(inf, "cobr"), "dup")
            .Select(d => (Numero: Texto(d, "nDup") ?? string.Empty, Venc: Data(Texto(d, "dVenc")), Valor: Valor(Texto(d, "vDup"))))
            .Where(d => d.Venc is not null && d.Valor is > 0m)
            .Select(d => new DuplicataDaNota(d.Numero, d.Venc!.Value, d.Valor!.Value)).ToList();
        var cStat = Texto(Primeiro(raiz, "infProt"), "cStat");
        return new NotaLida(TipoDeNota.NFe, chave, Texto(ide, "nNF") ?? string.Empty, Texto(ide, "serie"), emissao.Value, valor.Value, emitDoc,
            Texto(emit, "xNome") ?? emitDoc, Documento(dest), Texto(dest, "xNome"), duplicatas, cStat is "101" or "151" or "135" or "155");
    }

    private static NotaLida? LerNFSeNacional(XElement raiz, XElement inf, out string? motivo)
    {
        motivo = null;
        var chave = SoDigitos((string?)inf.Attribute("Id"));
        var dps = Primeiro(inf, "infDPS");
        var emit = Primeiro(inf, "emit");
        var prestDoc = Documento(emit) ?? Documento(Primeiro(dps, "prest"));
        var toma = Primeiro(dps, "toma");
        var numero = Texto(inf, "nNFSe");
        var emissao = Data(Texto(dps, "dhEmi") ?? Texto(inf, "dhProc"));
        var valor = Valor(Texto(Primeiro(inf, "valores"), "vLiq")) ?? Valor(Texto(Primeiro(dps, "vServPrest"), "vServ"));
        if (prestDoc is null || numero is null || emissao is null || valor is null)
        {
            motivo = "A NFS-e não tem o número, a data, o valor ou o CNPJ do prestador.";
            return null;
        }

        if (chave.Length != 50) chave = $"nfse:{prestDoc}:{SoDigitos(numero)}";
        return new NotaLida(TipoDeNota.NFSe, chave, numero, null, emissao.Value, valor.Value, prestDoc, Texto(emit, "xNome") ?? prestDoc,
            Documento(toma), Texto(toma, "xNome"), [], Texto(inf, "cStat") is "102" or "103");
    }

    private static NotaLida? LerNFSeAbrasf(XElement raiz, XElement inf, out string? motivo)
    {
        motivo = null;
        var prestador = Primeiro(inf, "PrestadorServico") ?? Primeiro(inf, "Prestador");
        var prestDoc = Documento(prestador);
        var tomador = Primeiro(inf, "TomadorServico") ?? Primeiro(inf, "Tomador");
        var numero = Texto(inf, "Numero");
        var emissao = Data(Texto(inf, "DataEmissao"));
        var valores = Primeiro(inf, "Valores");
        var valor = Valor(Texto(valores, "ValorLiquidoNfse")) ?? Valor(Texto(valores, "ValorServicos"));
        if (prestDoc is null || numero is null || emissao is null || valor is null)
        {
            motivo = "A NFS-e (ABRASF) não tem o número, a data, o valor ou o CNPJ do prestador.";
            return null;
        }

        return new NotaLida(TipoDeNota.NFSe, $"nfse:{prestDoc}:{SoDigitos(numero)}", numero, null, emissao.Value, valor.Value, prestDoc,
            Texto(prestador, "RazaoSocial") ?? prestDoc, Documento(tomador), Texto(tomador, "RazaoSocial"), [], Primeiro(raiz, "NfseCancelamento") is not null);
    }

    // ── Peças de leitura, pelo nome local ──

    private static XElement? Primeiro(XElement? e, string nome) => e?.DescendantsAndSelf().FirstOrDefault(x => x.Name.LocalName == nome);

    private static IEnumerable<XElement> Todos(XElement? e, string nome) => e?.Descendants().Where(x => x.Name.LocalName == nome) ?? [];

    private static string? Texto(XElement? e, string nome) => Primeiro(e, nome)?.Value.Trim() is { Length: > 0 } t ? t : null;

    /// <summary>O CNPJ ou o CPF do bloco (só números).</summary>
    private static string? Documento(XElement? e)
    {
        var cnpj = Digitos(Texto(e, "CNPJ") ?? Texto(e, "Cnpj"));
        if (cnpj.Length == 14) return cnpj;
        var cpf = Digitos(Texto(e, "CPF") ?? Texto(e, "Cpf"));
        return cpf.Length == 11 ? cpf : null;
    }

    private static string Digitos(string? s) => DocumentoFiscal.Limpar(s);

    /// <summary>Só os algarismos (a chave de acesso; o "NFe"/"NFS" do atributo Id sai).</summary>
    private static string SoDigitos(string? s) => s is null ? string.Empty : new string(s.Where(char.IsAsciiDigit).ToArray());

    private static DateOnly? Data(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d))
        {
            // "2026-11-20T10:00:00-03:00": a data do documento é a do fuso dele, não a convertida.
            return s.Length >= 10 && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) ? local : DateOnly.FromDateTime(d.DateTime);
        }

        return null;
    }

    private static decimal? Valor(string? s) =>
        decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? Math.Round(v, 2, MidpointRounding.AwayFromZero) : null;
}
