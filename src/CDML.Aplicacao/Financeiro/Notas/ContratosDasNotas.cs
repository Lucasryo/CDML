namespace CDML.Aplicacao.Financeiro.Notas;

// Rodada v84 (dono, 27/11/2026): "importar e exportar notas fiscais de pagamento e cadastro (contas a receber e a pagar) para ficar
// salvo". Contratos combinados com o Design em Shared/CDML/rodada-v84/CONTRATOS.md.

/// <summary>Um arquivo que a pessoa escolheu ou arrastou: XML, PDF ou .zip (com XML e PDF dentro).</summary>
public sealed record ArquivoEnviado(string Nome, byte[] Conteudo);

public enum TipoDeNota
{
    NFe = 1,
    NFSe = 2,

    /// <summary>Rodada v86: o PDF sem texto (escaneado) não diz o tipo; a tela mostra "Nota".</summary>
    NaoIdentificada = 3,
}

/// <summary>Compra: a clínica é destinatária/tomadora (conta a PAGAR). Emitida: a clínica é emitente/prestadora (conta a RECEBER).</summary>
public enum DirecaoDaNota
{
    Compra = 1,
    Emitida = 2,
}

/// <summary>O que a prévia vai fazer com cada nota.</summary>
public enum AcaoDaImportacao
{
    CriarContaAPagar = 1,
    CriarContaAReceber = 2,

    /// <summary>Nota emitida que já tem conta a receber (mesmo tomador e valor, em aberto).</summary>
    LigarAContaExistente = 3,

    /// <summary>A chave já existe: não entra de novo.</summary>
    JaImportada = 4,

    /// <summary>Nota cancelada (protocolo ou evento de cancelamento no lote): não entra.</summary>
    Cancelada = 5,

    /// <summary>Não é NF-e/NFS-e que o sistema lê, não é da clínica ou passou do limite: o motivo diz o porquê.</summary>
    Ilegivel = 6,

    /// <summary>
    /// Rodada v86: o PDF sozinho em que não se achou de quem é a nota (o CNPJ da clínica não aparece como prestador nem como tomador,
    /// ou o PDF não tem texto). Entra quando a escolha diz a direção (<see cref="EscolhaDaNota.Direcao"/>) e o que falta.
    /// </summary>
    Completar = 7,
}

/// <summary>De onde vieram os dados da nota na prévia (rodada v86: o PDF sozinho é aceito, nunca há trava).</summary>
public enum OrigemDaNota
{
    /// <summary>O XML da nota: os dados são os do documento fiscal e não se editam.</summary>
    Xml = 1,

    /// <summary>Só o PDF (DANFSe ou DANFE) com texto: o que foi achado vem em <see cref="NotaNaPrevia.LidosDoPdf"/>; o resto vem em branco.</summary>
    Pdf = 2,

    /// <summary>Só o PDF sem texto (escaneado): tudo em branco para preencher, com o PDF anexado. Sem OCR.</summary>
    PdfSemTexto = 3,
}

/// <summary>Um dado da nota que a prévia mostra e, quando veio do PDF, a pessoa confere e muda.</summary>
public enum CampoDaNota
{
    Chave = 1,
    Numero = 2,
    Serie = 3,
    Emissao = 4,
    Valor = 5,
    ValorBruto = 6,
    Vencimento = 7,

    /// <summary>O CNPJ/CPF e o nome do outro lado (o prestador na compra, o tomador na emitida).</summary>
    Contraparte = 8,

    /// <summary>Compra × emitida, decidida pelo CNPJ da clínica no PDF, como no XML.</summary>
    Direcao = 9,
}

public sealed record DuplicataDaNota(string Numero, DateOnly Vencimento, decimal Valor);

/// <summary>Uma nota lida, com o que a prévia propõe. Os textos já vêm prontos para a tela.</summary>
public sealed record NotaNaPrevia(
    string Arquivo,
    string? ArquivoPdf,
    AcaoDaImportacao Acao,
    string? Motivo,
    TipoDeNota? Tipo,
    DirecaoDaNota? Direcao,
    string? Chave,
    string? Numero,
    string? Serie,
    DateOnly? Emissao,
    decimal? Valor,
    string? ContraparteDocumento,
    string? ContraparteNome,
    Guid? ContraparteId,
    IReadOnlyList<DuplicataDaNota> Parcelas,
    Guid? CategoriaSugeridaId,
    string? CategoriaSugerida,
    Guid? ContaExistenteId,
    string? ContaExistente,
    OrigemDaNota Origem = OrigemDaNota.Xml,
    IReadOnlyList<CampoDaNota>? LidosDoPdf = null,
    decimal? ValorBruto = null,
    DateOnly? Vencimento = null)
{
    public bool Entra => Acao is AcaoDaImportacao.CriarContaAPagar or AcaoDaImportacao.CriarContaAReceber or AcaoDaImportacao.LigarAContaExistente
        or AcaoDaImportacao.Completar;

    /// <summary>A chave da nota na escolha (<see cref="EscolhaDaNota.Chave"/>): a chave de acesso ou, sem ela, o nome do arquivo no lote.</summary>
    public string Referencia => string.IsNullOrWhiteSpace(Chave) ? Arquivo : Chave;

    /// <summary>Os dados vieram do PDF (com ou sem texto): a prévia deixa conferir e mudar.</summary>
    public bool DoPdf => Origem is not OrigemDaNota.Xml;

    /// <summary>O vencimento da conta: o lido do PDF ou o da única parcela.</summary>
    public DateOnly? VencimentoDaConta => Vencimento ?? (Parcelas is [var u] ? u.Vencimento : null);
}

public sealed record PreviaDaImportacao(IReadOnlyList<NotaNaPrevia> Notas, int Novas, int Ignoradas, IReadOnlyList<string> Avisos);

/// <summary>
/// O que a pessoa muda na prévia antes de gravar (tudo opcional; sem nada, vale o sugerido). <see cref="Chave"/> é a
/// <see cref="NotaNaPrevia.Referencia"/>. Os dados (direção, quem, valor, datas, número) só valem para a nota lida do PDF: completam e
/// corrigem o que o PDF deu; na nota do XML, o serviço os ignora.
/// </summary>
public sealed record EscolhaDaNota(string Chave, bool Importar = true, Guid? CategoriaId = null, bool LigarAContaExistente = true,
    DirecaoDaNota? Direcao = null, string? ContraparteDocumento = null, string? ContraparteNome = null, decimal? Valor = null,
    DateOnly? Emissao = null, DateOnly? Vencimento = null, string? Numero = null);

public sealed record NotaImportada(string Chave, Guid TituloId, AcaoDaImportacao Acao, bool ContraparteCriada);

/// <summary>Uma nota que a prévia aceitava mas não entrou na gravação (ex.: mês fechado): a frase diz o que fazer.</summary>
public sealed record NotaRecusada(string Chave, string Motivo);

public sealed record ResultadoDaImportacao(IReadOnlyList<NotaImportada> Importadas, int Ignoradas, IReadOnlyList<NotaRecusada> Recusadas);

public sealed record NotaDaConta(Guid NotaId, TipoDeNota Tipo, string Numero, string Chave, DateOnly Emissao, decimal Valor, Guid? XmlAnexoId, Guid? PdfAnexoId);

public enum NotasParaExportar
{
    APagar = 1,
    AReceber = 2,
    Ambas = 3,
}

public sealed record ExportacaoDeNotas(DateOnly De, DateOnly Ate, NotasParaExportar Quais = NotasParaExportar.Ambas);

public interface IServicoDeNotasFiscais
{
    /// <summary>Financeiro.Lancar. Lê tudo e não grava nada. Os mesmos arquivos depois vão para <see cref="ImportarAsync"/>.</summary>
    Task<Resultado<PreviaDaImportacao>> PreverAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct = default);

    /// <summary>
    /// Financeiro.Lancar. Grava as notas novas, cada uma inteira ou nada dela: o fornecedor/tomador cadastrado na hora, a conta com as
    /// parcelas, o XML e o PDF anexados à conta e a nota com a chave única. Reimportar a mesma chave nunca duplica.
    /// </summary>
    Task<Resultado<ResultadoDaImportacao>> ImportarAsync(IReadOnlyList<ArquivoEnviado> arquivos, IReadOnlyList<EscolhaDaNota>? escolhas = null,
        CancellationToken ct = default);

    /// <summary>Financeiro.Ver. As notas de uma conta (para baixar o XML e o PDF no detalhe).</summary>
    Task<IReadOnlyList<NotaDaConta>> DaContaAsync(Guid tituloId, CancellationToken ct = default);

    /// <summary>
    /// Financeiro.Exportar. O .zip para o contador: o XML e o PDF das notas do período (pela emissão) e "notas.csv" (data, tipo, número,
    /// série, chave, CNPJ/CPF, nome, valor, situação da conta). As NFS-e que a clínica emitiu pelo sistema entram só no CSV.
    /// </summary>
    Task<Resultado<ArquivoGerado>> ExportarAsync(ExportacaoDeNotas pedido, CancellationToken ct = default);
}
