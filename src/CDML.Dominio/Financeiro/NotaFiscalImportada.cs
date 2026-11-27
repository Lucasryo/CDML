namespace CDML.Dominio.Financeiro;

/// <summary>NF-e (modelo 55) ou NFS-e importada do XML ou do PDF.</summary>
public enum TipoDaNotaImportada
{
    NFe = 1,
    NFSe = 2,

    /// <summary>Rodada v86: o PDF sem texto (escaneado) não diz se é NF-e ou NFS-e. O XML, se chegar, completa.</summary>
    NaoIdentificada = 3,
}

/// <summary>Compra: a clínica é destinatária/tomadora (conta a pagar). Emitida: a clínica é emitente/prestadora (conta a receber).</summary>
public enum DirecaoDaNotaImportada
{
    Compra = 1,
    Emitida = 2,
}

/// <summary>
/// Uma nota fiscal importada do XML (rodada v84) ou só do PDF (rodada v86, sem o XML: <see cref="SoDoPdf"/>): a chave (de acesso, ou "nfse:CNPJ:número") é ÚNICA no banco, então a mesma nota nunca
/// entra duas vezes. Fica ligada à conta (título) que ela criou ou à que já existia, com o XML e o PDF anexados. Não se apaga.
/// </summary>
public sealed class NotaFiscalImportada
{
    public const int ChaveMaxima = 80;

    private NotaFiscalImportada()
    {
        Chave = string.Empty;
        Numero = string.Empty;
        EmitenteDocumento = string.Empty;
        EmitenteNome = string.Empty;
        ImportadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoDaNotaImportada Tipo { get; private set; }

    public DirecaoDaNotaImportada Direcao { get; private set; }

    public string Chave { get; private set; }

    public string Numero { get; private set; }

    public string? Serie { get; private set; }

    public DateOnly Emissao { get; private set; }

    public decimal Valor { get; private set; }

    public string EmitenteDocumento { get; private set; }

    public string EmitenteNome { get; private set; }

    public string? DestinatarioDocumento { get; private set; }

    public string? DestinatarioNome { get; private set; }

    public Guid TituloId { get; private set; }

    public Guid? XmlAnexoId { get; private set; }

    public Guid? PdfAnexoId { get; private set; }

    public DateTimeOffset ImportadaEm { get; private set; }

    public string ImportadaPorNome { get; private set; }

    public static NotaFiscalImportada Registrar(TipoDaNotaImportada tipo, DirecaoDaNotaImportada direcao, string chave, string numero, string? serie, DateOnly emissao,
        decimal valor, string emitenteDocumento, string emitenteNome, string? destinatarioDocumento, string? destinatarioNome, Guid tituloId, Autor autor,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(chave) || chave.Length > ChaveMaxima)
        {
            throw new RegraVioladaException("A nota não tem uma chave válida.", "chave");
        }

        if (valor <= 0)
        {
            throw new RegraVioladaException("A nota tem valor zero: não vira conta.", "valor");
        }

        static string Corte(string s, int max) => s.Length > max ? s[..max] : s;
        return new NotaFiscalImportada
        {
            Id = Guid.NewGuid(),
            Tipo = tipo,
            Direcao = direcao,
            Chave = chave,
            Numero = Corte(numero, 20),
            Serie = serie is null ? null : Corte(serie, 10),
            Emissao = emissao,
            Valor = valor,
            EmitenteDocumento = emitenteDocumento,
            EmitenteNome = Corte(emitenteNome, 200),
            DestinatarioDocumento = destinatarioDocumento,
            DestinatarioNome = destinatarioNome is null ? null : Corte(destinatarioNome, 200),
            TituloId = tituloId,
            ImportadaEm = agora,
            ImportadaPorNome = autor.Nome,
        };
    }

    /// <summary>A nota entrou só pelo PDF (sem o XML).</summary>
    public bool SoDoPdf => XmlAnexoId is null;

    /// <summary>
    /// Rodada v86: a nota entrou só pelo PDF e agora chegou o XML. Os dados da nota passam a ser os do XML (a fonte fiscal) e o XML é
    /// anexado; a conta não muda sozinha (dinheiro se corrige na conta, com trilha): quem chama compara e avisa.
    /// </summary>
    public void CompletarComXml(TipoDaNotaImportada tipo, string chave, string numero, string? serie, DateOnly emissao, decimal valor,
        string emitenteDocumento, string emitenteNome, string? destinatarioDocumento, string? destinatarioNome, Guid xmlAnexoId)
    {
        if (!SoDoPdf)
        {
            throw new RegraVioladaException("Esta nota já tem o XML.", "chave");
        }

        if (string.IsNullOrWhiteSpace(chave) || chave.Length > ChaveMaxima)
        {
            throw new RegraVioladaException("A nota não tem uma chave válida.", "chave");
        }

        if (valor <= 0)
        {
            throw new RegraVioladaException("A nota tem valor zero: não vira conta.", "valor");
        }

        static string Corte(string s, int max) => s.Length > max ? s[..max] : s;
        Tipo = tipo;
        Chave = chave;
        Numero = Corte(numero, 20);
        Serie = serie is null ? null : Corte(serie, 10);
        Emissao = emissao;
        Valor = valor;
        EmitenteDocumento = emitenteDocumento;
        EmitenteNome = Corte(emitenteNome, 200);
        DestinatarioDocumento = destinatarioDocumento;
        DestinatarioNome = destinatarioNome is null ? null : Corte(destinatarioNome, 200);
        XmlAnexoId = xmlAnexoId;
    }

    public void Anexar(Guid? xmlAnexoId, Guid? pdfAnexoId)
    {
        XmlAnexoId ??= xmlAnexoId;
        PdfAnexoId ??= pdfAnexoId;
    }
}
