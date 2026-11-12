namespace CDML.Dominio.Financeiro;

/// <summary>
/// Uma linha da trilha de auditoria: quem (login), quando, o quê, em qual registro e por quê.
/// Gravada no mesmo salvamento do ato: ou os dois entram, ou nenhum.
/// </summary>
public sealed class RegistroDeAuditoria
{
    private RegistroDeAuditoria()
    {
        Acao = string.Empty;
        Entidade = string.Empty;
        UsuarioNome = string.Empty;
        Resumo = string.Empty;
    }

    public long Id { get; private set; }

    public DateTimeOffset Momento { get; private set; }

    public Guid? UsuarioId { get; private set; }

    public string UsuarioNome { get; private set; }

    /// <summary>Verbo curto e estável: "titulo.lancado", "movimento.estornado", "mes.fechado"…</summary>
    public string Acao { get; private set; }

    public string Entidade { get; private set; }

    public Guid? EntidadeId { get; private set; }

    /// <summary>Frase legível: "Recebimento de R$ 487,50 da parcela 1 de 3".</summary>
    public string Resumo { get; private set; }

    public string? Motivo { get; private set; }

    public static RegistroDeAuditoria Novo(string acao, string entidade, Guid? entidadeId, string resumo, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new RegistroDeAuditoria
        {
            Momento = agora,
            UsuarioId = autor.Id,
            UsuarioNome = autor.Nome,
            Acao = acao,
            Entidade = entidade,
            EntidadeId = entidadeId,
            Resumo = resumo.Length > 500 ? resumo[..500] : resumo,
            Motivo = motivo,
        };
    }
}

/// <summary>
/// Configuração do financeiro da clínica (uma linha só). O gestor muda; nada aqui está no código.
/// </summary>
public sealed class ConfiguracaoDoFinanceiro
{
    public static readonly Guid IdUnico = new("0f1e2d3c-4b5a-4968-8778-695a4b3c2d1e");

    private ConfiguracaoDoFinanceiro()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Contas a pagar com parcela acima deste valor esperam a aprovação do gestor. Nulo desliga a alçada.</summary>
    public decimal? LimiteDeAprovacao { get; private set; }

    public string? ChavePix { get; private set; }

    /// <summary>Nome do recebedor no PIX (até 25 caracteres, sem acento) e no recibo.</summary>
    public string? NomeDoRecebedor { get; private set; }

    /// <summary>Cidade do recebedor no PIX (até 15 caracteres, sem acento).</summary>
    public string? CidadeDoRecebedor { get; private set; }

    /// <summary>Documento (CPF/CNPJ) que sai no recibo.</summary>
    public string? DocumentoDoRecebedor { get; private set; }

    public string? EnderecoNoRecibo { get; private set; }

    /// <summary>Folga, em dias, entre a data do extrato e a do lançamento ao sugerir pares.</summary>
    public int ToleranciaDeDiasNaConciliacao { get; private set; } = 3;

    /// <summary>Quantos meses à frente a recorrência gera títulos de verdade.</summary>
    public int HorizonteDeRecorrenciaEmMeses { get; private set; } = 3;

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string? AlteradaPorNome { get; private set; }

    public bool PixConfigurado => !string.IsNullOrWhiteSpace(ChavePix) && !string.IsNullOrWhiteSpace(NomeDoRecebedor) && !string.IsNullOrWhiteSpace(CidadeDoRecebedor);

    public static ConfiguracaoDoFinanceiro Padrao() => new() { Id = IdUnico };

    public void DefinirLimiteDeAprovacao(decimal? limite)
    {
        if (limite is < 0 || (limite is { } l && !Dinheiro.TemDuasCasas(l)))
        {
            throw new RegraVioladaException("O limite de aprovação é zero ou mais, com duas casas. Deixe em branco para não exigir aprovação.", "limiteDeAprovacao");
        }

        LimiteDeAprovacao = limite;
    }

    public void DefinirRecebedor(string? chavePix, string? nome, string? cidade, string? documento, string? endereco)
    {
        if (nome is { Length: > 25 })
        {
            throw new RegraVioladaException("O nome do recebedor no PIX tem até 25 caracteres: abrevie.", "nomeDoRecebedor");
        }

        if (cidade is { Length: > 15 })
        {
            throw new RegraVioladaException("A cidade no PIX tem até 15 caracteres: abrevie.", "cidadeDoRecebedor");
        }

        ChavePix = Limpo(chavePix);
        NomeDoRecebedor = Limpo(nome);
        CidadeDoRecebedor = Limpo(cidade);
        DocumentoDoRecebedor = Limpo(documento);
        EnderecoNoRecibo = Limpo(endereco);
    }

    public void DefinirConciliacaoERecorrencia(int toleranciaDias, int horizonteMeses)
    {
        if (toleranciaDias is < 0 or > 15)
        {
            throw new RegraVioladaException("A folga da conciliação fica entre 0 e 15 dias.", "tolerancia");
        }

        if (horizonteMeses is < 1 or > 24)
        {
            throw new RegraVioladaException("O horizonte das recorrências fica entre 1 e 24 meses.", "horizonte");
        }

        ToleranciaDeDiasNaConciliacao = toleranciaDias;
        HorizonteDeRecorrenciaEmMeses = horizonteMeses;
    }

    public void MarcarAlteracao(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

public enum DonoDoAnexo
{
    Titulo = 1,
    Movimento = 2,
    ExtratoImportado = 3
}

/// <summary>Comprovante, boleto, nota ou extrato ligado a um lançamento. Nunca se apaga.</summary>
public sealed class Anexo
{
    private Anexo()
    {
        Chave = string.Empty;
        NomeOriginal = string.Empty;
        TipoDeConteudo = string.Empty;
        Sha256 = string.Empty;
        AnexadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public DonoDoAnexo Dono { get; private set; }

    public Guid DonoId { get; private set; }

    public string Chave { get; private set; }

    public string NomeOriginal { get; private set; }

    public string TipoDeConteudo { get; private set; }

    public long Tamanho { get; private set; }

    public string Sha256 { get; private set; }

    public DateTimeOffset AnexadoEm { get; private set; }

    public string AnexadoPorNome { get; private set; }

    public static Anexo Novo(DonoDoAnexo dono, Guid donoId, string chave, string nomeOriginal, string tipo, long tamanho, string sha256, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new Anexo
        {
            Id = Guid.NewGuid(),
            Dono = dono,
            DonoId = donoId,
            Chave = chave,
            NomeOriginal = nomeOriginal,
            TipoDeConteudo = tipo,
            Tamanho = tamanho,
            Sha256 = sha256,
            AnexadoEm = agora,
            AnexadoPorNome = autor.Nome,
        };
    }
}

/// <summary>
/// Recibo emitido para um recebimento. Numeração sequencial única; os dados ficam congelados na
/// emissão (reimprimir mostra o mesmo recibo). Recebimento estornado não apaga o recibo: ele
/// aparece como "sem efeito".
/// </summary>
public sealed class Recibo
{
    private Recibo()
    {
        PagadorNome = string.Empty;
        Referente = string.Empty;
        EmitidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public long Numero { get; private set; }

    public Guid MovimentoId { get; private set; }

    public DateOnly DataDoPagamento { get; private set; }

    public decimal Valor { get; private set; }

    public string PagadorNome { get; private set; }

    public string? PagadorDocumento { get; private set; }

    public string Referente { get; private set; }

    public string? FormaDePagamento { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    public string EmitidoPorNome { get; private set; }

    public static Recibo Emitir(long numero, Movimento movimento, string pagador, string? documento, string referente, string? forma, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(movimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (movimento.Tipo != TipoDeMovimento.Recebimento || !movimento.Vivo)
        {
            throw new RegraVioladaException("Recibo só se emite para um recebimento registrado e não estornado.", "movimento");
        }

        return new Recibo
        {
            Id = Guid.NewGuid(),
            Numero = numero,
            MovimentoId = movimento.Id,
            DataDoPagamento = movimento.Data,
            Valor = movimento.Valor,
            PagadorNome = pagador,
            PagadorDocumento = documento,
            Referente = referente,
            FormaDePagamento = forma,
            EmitidoEm = agora,
            EmitidoPorNome = autor.Nome,
        };
    }
}
