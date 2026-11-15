using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

/// <summary>
/// Onde o lote está. O sistema só GERA o arquivo: a entrega no portal da operadora é feita pela pessoa, que volta e
/// registra a data e o protocolo. "Gerado" nunca quer dizer "enviado".
/// </summary>
public enum SituacaoDoLote
{
    /// <summary>Arquivo gerado e guardado; ainda não foi entregue ao convênio.</summary>
    Gerado = 1,

    /// <summary>A pessoa registrou que entregou o arquivo no portal, com a data e o protocolo.</summary>
    Entregue = 2,

    /// <summary>Cancelado antes da entrega, com motivo: as guias voltam a poder entrar em outro lote.</summary>
    Cancelado = 3
}

/// <summary>
/// Uma guia dentro do lote, como foi no dia da geração. Com <see cref="GuiaId"/>, é única entre os lotes que valem (índice
/// único filtrado por <see cref="CanceladaEm"/> nulo): a mesma guia não vai em dois arquivos para o convênio.
/// </summary>
public sealed class GuiaDoLote
{
    private GuiaDoLote()
    {
    }

    public Guid Id { get; private set; }

    public Guid LoteId { get; private set; }

    public Guid GuiaId { get; private set; }

    /// <summary>O numeroGuiaPrestador que foi no arquivo.</summary>
    public long NumeroDaGuia { get; private set; }

    /// <summary>O valor que foi no arquivo (o valor baixado da guia).</summary>
    public decimal Valor { get; private set; }

    /// <summary>Quando o lote desta linha foi cancelado. Linha cancelada não se apaga, mas deixa a guia livre para outro lote.</summary>
    public DateTimeOffset? CanceladaEm { get; private set; }

    internal static GuiaDoLote De(Guid loteId, Guia guia) => new()
    {
        Id = Guid.NewGuid(),
        LoteId = loteId,
        GuiaId = guia.Id,
        NumeroDaGuia = guia.Numero,
        Valor = guia.ValorBaixado ?? guia.Valor,
    };

    internal void MarcarCancelamento(DateTimeOffset agora) => CanceladaEm = agora;
}

/// <summary>O arquivo XML do lote como o gerador TISS devolveu: guardado byte a byte (o hash é do conteúdo exato).</summary>
public sealed record ArquivoDoLote(string VersaoTiss, string NomeDoArquivo, string Hash, byte[] Conteudo);

/// <summary>
/// O lote de guias para o convênio: guias JÁ BAIXADAS de um convênio, de uma competência e de um tipo de guia, num arquivo
/// XML TISS (docs/decisoes/lote-de-guias.md). É uma etapa depois da baixa e não mexe no recebível. Não se apaga nem se
/// altera: antes da entrega, cancela-se com motivo (as guias ficam livres para um lote novo); depois da entrega, fica como foi.
/// </summary>
public sealed class LoteDeGuias
{
    /// <summary>O padrão TISS aceita até 100 guias num lote (maxOccurs="100" em guiasTISS).</summary>
    public const int MaximoDeGuias = 100;

    /// <summary>numeroLote e sequencialTransacao têm até 12 caracteres no TISS.</summary>
    public const long MaiorNumero = 999_999_999_999;

    private readonly List<GuiaDoLote> _guias = [];

    private LoteDeGuias()
    {
        VersaoTiss = string.Empty;
        NomeDoArquivo = string.Empty;
        Hash = string.Empty;
        Arquivo = [];
        GeradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ConvenioId { get; private set; }

    /// <summary>O numeroLote do TISS: sequencial por convênio (1, 2, 3…). Número usado não volta, nem de lote cancelado.</summary>
    public long Numero { get; private set; }

    /// <summary>O sequencialTransacao do TISS: único entre todas as mensagens que a clínica gera.</summary>
    public long Sequencial { get; private set; }

    /// <summary>Mês dos atendimentos (dia 1).</summary>
    public DateOnly Competencia { get; private set; }

    public TipoDeGuia Tipo { get; private set; }

    public int Quantidade { get; private set; }

    public decimal ValorTotal { get; private set; }

    public string VersaoTiss { get; private set; }

    public string NomeDoArquivo { get; private set; }

    /// <summary>O hash MD5 do epílogo, como foi no arquivo.</summary>
    public string Hash { get; private set; }

    /// <summary>O arquivo XML exato (ISO-8859-1), guardado no mesmo salvamento do lote.</summary>
    public byte[] Arquivo { get; private set; }

    public DateTimeOffset GeradoEm { get; private set; }

    public Guid? GeradoPorId { get; private set; }

    public string GeradoPorNome { get; private set; }

    /// <summary>O dia em que a pessoa entregou o arquivo no portal (informado por ela).</summary>
    public DateOnly? EntregueEm { get; private set; }

    /// <summary>O protocolo que o portal do convênio deu ao receber o arquivo.</summary>
    public string? Protocolo { get; private set; }

    public DateTimeOffset? EntregaRegistradaEm { get; private set; }

    public string? EntregaRegistradaPorNome { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public Guid? CanceladoPorId { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public IReadOnlyList<GuiaDoLote> Guias => _guias;

    public SituacaoDoLote Situacao => CanceladoEm is not null ? SituacaoDoLote.Cancelado : EntregueEm is not null ? SituacaoDoLote.Entregue : SituacaoDoLote.Gerado;

    /// <summary>
    /// Gera o lote. Quem chama já gerou e validou o arquivo (o gerador TISS mora fora do domínio); aqui se confere o que é
    /// regra do lote: de 1 a 100 guias, todas baixadas, do mesmo convênio, da mesma competência e do mesmo tipo.
    /// </summary>
    public static LoteDeGuias Gerar(Guid convenioId, long numero, long sequencial, DateOnly competencia, TipoDeGuia tipo, IReadOnlyList<Guia> guias, ArquivoDoLote arquivo,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(guias);
        ArgumentNullException.ThrowIfNull(arquivo);
        ArgumentNullException.ThrowIfNull(autor);
        if (convenioId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o convênio do lote.", "convenio");
        }

        if (numero is < 1 or > MaiorNumero || sequencial is < 1 or > MaiorNumero)
        {
            throw new RegraVioladaException("Número de lote inválido (o TISS aceita até 12 algarismos).", "numero");
        }

        if (guias.Count == 0)
        {
            throw new RegraVioladaException("Não há guia baixada sem lote para este convênio e competência.", "guias");
        }

        if (guias.Count > MaximoDeGuias)
        {
            throw new RegraVioladaException($"O padrão TISS aceita até {MaximoDeGuias} guias por lote; este teria {guias.Count}.", "guias");
        }

        var inicio = new DateOnly(competencia.Year, competencia.Month, 1);
        foreach (var g in guias)
        {
            if (g.Situacao != SituacaoDaGuia.Baixada)
            {
                throw new RegraVioladaException($"A guia {g.Numero} não está baixada: só guia baixada no portal entra em lote.", "guias");
            }

            if (g.ConvenioId != convenioId || g.Competencia != inicio || g.Tipo != tipo)
            {
                throw new RegraVioladaException($"A guia {g.Numero} é de outro convênio, competência ou tipo: o lote leva um convênio, uma competência e um tipo de guia.", "guias");
            }
        }

        if (guias.Select(g => g.Id).Distinct().Count() != guias.Count)
        {
            throw new RegraVioladaException("A mesma guia apareceu duas vezes no lote.", "guias");
        }

        if (string.IsNullOrWhiteSpace(arquivo.NomeDoArquivo) || string.IsNullOrWhiteSpace(arquivo.Hash) || arquivo.Conteudo is not { Length: > 0 })
        {
            throw new RegraVioladaException("O arquivo do lote não foi gerado.", "arquivo");
        }

        var lote = new LoteDeGuias
        {
            Id = Guid.NewGuid(),
            ConvenioId = convenioId,
            Numero = numero,
            Sequencial = sequencial,
            Competencia = inicio,
            Tipo = tipo,
            VersaoTiss = arquivo.VersaoTiss,
            NomeDoArquivo = arquivo.NomeDoArquivo,
            Hash = arquivo.Hash,
            Arquivo = arquivo.Conteudo,
            GeradoEm = agora,
            GeradoPorId = autor.Id,
            GeradoPorNome = autor.Nome,
        };
        lote._guias.AddRange(guias.OrderBy(g => g.Numero).Select(g => GuiaDoLote.De(lote.Id, g)));
        lote.Quantidade = lote._guias.Count;
        lote.ValorTotal = lote._guias.Sum(g => g.Valor);
        return lote;
    }

    /// <summary>
    /// A pessoa entregou o arquivo no portal do convênio: guarda o dia e o protocolo que o portal deu. Só lote gerado; o dia
    /// não pode ser futuro nem antes da geração.
    /// </summary>
    public void RegistrarEntrega(DateOnly? data, string? protocolo, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirQueEstaGerado("registrar a entrega");
        if (data is not { } dia)
        {
            throw new RegraVioladaException("Informe o dia em que o arquivo foi entregue no portal do convênio.", "data");
        }

        if (dia > hoje)
        {
            throw new RegraVioladaException("O dia da entrega não pode ser futuro: registre depois de entregar no portal.", "data");
        }

        var gerado = DiaEmBrasilia.De(GeradoEm);
        if (dia < gerado)
        {
            throw new RegraVioladaException($"O lote foi gerado em {gerado:dd/MM/yyyy}: a entrega não pode ser antes disso.", "data");
        }

        var p = (protocolo ?? string.Empty).Trim();
        if (p.Length == 0)
        {
            throw new RegraVioladaException("Informe o protocolo que o portal do convênio deu ao receber o arquivo.", "protocolo");
        }

        if (p.Length > 40)
        {
            throw new RegraVioladaException("O protocolo passa de 40 caracteres: confira o que foi copiado do portal.", "protocolo");
        }

        EntregueEm = dia;
        Protocolo = p;
        EntregaRegistradaEm = agora;
        EntregaRegistradaPorNome = autor.Nome;
    }

    /// <summary>Cancela o lote antes da entrega, com motivo: as guias ficam livres para outro lote. Entregue não se cancela.</summary>
    public void Cancelar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirQueEstaGerado("cancelar");
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo do cancelamento: fica na trilha, junto do lote.", "motivo");
        }

        if (motivo.Trim().Length > 500)
        {
            throw new RegraVioladaException("O motivo passa de 500 caracteres: resuma.", "motivo");
        }

        CanceladoEm = agora;
        CanceladoPorId = autor.Id;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = motivo.Trim();
        foreach (var g in _guias)
        {
            g.MarcarCancelamento(agora);
        }
    }

    private void ConferirQueEstaGerado(string acao)
    {
        if (CanceladoEm is { } cancelado)
        {
            throw new RegraVioladaException($"Este lote foi cancelado por {CanceladoPorNome} em {DiaEmBrasilia.De(cancelado):dd/MM/yyyy}: não dá para {acao}.", "lote");
        }

        if (EntregueEm is { } entregue)
        {
            throw new RegraVioladaException($"Este lote já foi entregue ao convênio em {entregue:dd/MM/yyyy} (protocolo {Protocolo}): não dá para {acao}.", "lote");
        }
    }
}
