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

    /// <summary>Como a clínica assina recibo e mensagem de cobrança. Nome neutro: não revelar especialidade (CFM, art. 73).</summary>
    public string? NomeDaClinica { get; private set; }

    /// <summary>Razão social: obrigatória em todo documento de cobrança, com CNPJ e endereço (CDC, art. 42-A).</summary>
    public string? RazaoSocial { get; private set; }

    public string? TelefoneDaClinica { get; private set; }

    /// <summary>A cidade da clínica, por extenso e com acento ("Rio de Janeiro"): vai na data da assinatura dos documentos.</summary>
    public string? CidadeDaClinica { get; private set; }

    /// <summary>A UF da clínica (sigla, "RJ"), ao lado da cidade.</summary>
    public string? UfDaClinica { get; private set; }

    public const int CidadeMaxima = 80;

    /// <summary>
    /// Código CNES da clínica (Cadastro Nacional de Estabelecimentos de Saúde, 7 algarismos). Vai no cabeçalho de cada guia do
    /// lote TISS; sem ele, nenhum lote é gerado. Dado da instalação, nunca do repositório.
    /// </summary>
    public string? Cnes { get; private set; }

    /// <summary>Folga, em dias, entre a data do extrato e a do lançamento ao sugerir pares.</summary>
    public int ToleranciaDeDiasNaConciliacao { get; private set; } = 3;

    /// <summary>Quantos meses à frente a recorrência gera títulos de verdade.</summary>
    public int HorizonteDeRecorrenciaEmMeses { get; private set; } = 3;

    /// <summary>
    /// Limites superiores das faixas de atraso, em dias (padrão 5, 15, 30, 60 → 1–5, 6–15, 16–30,
    /// 31–60 e acima de 60). Configuração do gestor; a inadimplência e a régua leem daqui.
    /// </summary>
    public int[] LimitesDasFaixasDeAtraso { get; private set; } = [.. FaixasDeAtraso.LimitesPadrao];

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

    /// <summary>Identificação da clínica. Cada valor nulo mantém o atual; texto vazio apaga.</summary>
    public void DefinirClinica(string? nome, string? razaoSocial, string? telefone)
    {
        if (nome is { Length: > 120 } || razaoSocial is { Length: > 200 })
        {
            throw new RegraVioladaException("Nome ou razão social longos demais: abrevie.", "razaoSocial");
        }

        if (!string.IsNullOrWhiteSpace(telefone) && new string(telefone.Where(char.IsAsciiDigit).ToArray()).Length is < 10 or > 13)
        {
            throw new RegraVioladaException("Telefone da clínica inválido: informe DDD e número.", "telefoneDaClinica");
        }

        NomeDaClinica = nome is null ? NomeDaClinica : Limpo(nome);
        RazaoSocial = razaoSocial is null ? RazaoSocial : Limpo(razaoSocial);
        TelefoneDaClinica = telefone is null ? TelefoneDaClinica : Limpo(telefone);
    }

    /// <summary>
    /// A cidade e a UF da clínica (dono e Chefe, 24/11/2026: a assinatura sai "Cidade/UF, 24 de novembro de 2026"). Opcionais.
    /// Cada valor nulo mantém o atual; texto vazio apaga. A UF é a sigla de um estado.
    /// </summary>
    public void DefinirLocalDaClinica(string? cidade, string? uf)
    {
        if (cidade is not null && cidade.Trim().Length > CidadeMaxima)
        {
            throw new RegraVioladaException($"A cidade tem até {CidadeMaxima} caracteres.", "cidadeDaClinica");
        }

        var u = uf?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(u) && !Faturamento.TabelasTiss.Ufs.ContainsKey(u))
        {
            throw new RegraVioladaException("UF inválida: use a sigla do estado (RJ, SP…).", "ufDaClinica");
        }

        CidadeDaClinica = cidade is null ? CidadeDaClinica : Limpo(cidade);
        UfDaClinica = uf is null ? UfDaClinica : (string.IsNullOrEmpty(u) ? null : u);
    }

    /// <summary>O CNES da clínica: 7 algarismos. Nulo mantém o atual; texto vazio apaga.</summary>
    public void DefinirCnes(string? cnes)
    {
        if (cnes is null)
        {
            return;
        }

        var limpo = cnes.Trim();
        if (limpo.Length > 0 && (limpo.Length != 7 || !limpo.All(char.IsAsciiDigit)))
        {
            throw new RegraVioladaException("O CNES tem 7 números (está no cadastro do estabelecimento no CNES/DataSUS).", "cnes");
        }

        Cnes = limpo.Length == 0 ? null : limpo;
    }

    public void DefinirConciliacaoERecorrencia(int toleranciaDias, int horizonteMeses)
    {
        if (toleranciaDias is < 0 or > 15)
        {
            throw new RegraVioladaException("A folga da conferência do extrato fica entre 0 e 15 dias.", "tolerancia");
        }

        if (horizonteMeses is < 1 or > 24)
        {
            throw new RegraVioladaException("O horizonte das recorrências fica entre 1 e 24 meses.", "horizonte");
        }

        ToleranciaDeDiasNaConciliacao = toleranciaDias;
        HorizonteDeRecorrenciaEmMeses = horizonteMeses;
    }

    public void DefinirFaixasDeAtraso(IReadOnlyList<int> limites) => LimitesDasFaixasDeAtraso = [.. new FaixasDeAtraso(limites).LimitesSuperiores];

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

    /// <summary>Valor da parcela recebida, congelado na emissão.</summary>
    public decimal ValorDoTitulo { get; private set; }

    /// <summary>Quanto da parcela já tinha entrado antes deste recebimento, congelado na emissão.</summary>
    public decimal RecebidoAntes { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    public string EmitidoPorNome { get; private set; }

    /// <summary>Ano da numeração (zero nos recibos emitidos antes da numeração por ano).</summary>
    public int Ano { get; private set; }

    /// <summary>Número dentro do ano: o recibo se identifica como 0007/2026.</summary>
    public int NumeroNoAno { get; private set; }

    /// <summary>Código de conferência, impresso no recibo: quem recebe o papel confere na clínica que ele existe e é este.</summary>
    public string? CodigoDeConferencia { get; private set; }

    /// <summary>O paciente atendido, quando não é quem pagou (ou o próprio): nome e CPF completos, congelados na emissão.</summary>
    public string? BeneficiarioNome { get; private set; }

    public string? BeneficiarioDocumento { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public bool Cancelado => CanceladoEm is not null;

    /// <summary>Como o recibo se chama: 0007/2026; os antigos, pelo número sequencial.</summary>
    public string Identificacao => Ano > 0 ? $"{NumeroNoAno:D4}/{Ano}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Numeração por ano, código de conferência e beneficiário: o recibo formal do particular.</summary>
    public Recibo NumerarNoAno(int ano, int numeroNoAno, string codigo, string? beneficiario, string? documentoDoBeneficiario)
    {
        if (ano < 2000 || numeroNoAno < 1 || string.IsNullOrWhiteSpace(codigo))
        {
            throw new RegraVioladaException("Numeração do recibo inválida.", "recibo");
        }

        Ano = ano;
        NumeroNoAno = numeroNoAno;
        CodigoDeConferencia = codigo;
        BeneficiarioNome = string.IsNullOrWhiteSpace(beneficiario) ? null : beneficiario.Trim();
        BeneficiarioDocumento = documentoDoBeneficiario;
        return this;
    }

    /// <summary>Cancela com motivo (emitido errado). Não se apaga: a 2ª via mostra "cancelado", com quem e por quê.</summary>
    public void Cancelar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Cancelado)
        {
            throw new RegraVioladaException("Este recibo já foi cancelado.", "recibo");
        }

        var m = motivo?.Trim() ?? string.Empty;
        if (m.Length < 3 || m.Length > 300)
        {
            throw new RegraVioladaException("Escreva o motivo do cancelamento (de 3 a 300 letras).", "motivo");
        }

        MotivoDoCancelamento = m;
        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
    }

    public static Recibo Emitir(long numero, Movimento movimento, string pagador, string? documento, string referente, string? forma, Autor autor, DateTimeOffset agora,
        decimal? valorDoTitulo = null, decimal recebidoAntes = 0)
    {
        ArgumentNullException.ThrowIfNull(movimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (movimento.Tipo != TipoDeMovimento.Recebimento || !movimento.Vivo)
        {
            throw new RegraVioladaException("Recibo só se emite para um recebimento registrado e não devolvido.", "movimento");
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
            ValorDoTitulo = valorDoTitulo ?? movimento.Valor,
            RecebidoAntes = recebidoAntes,
            EmitidoEm = agora,
            EmitidoPorNome = autor.Nome,
        };
    }
}

/// <summary>Uma faixa de atraso: de <paramref name="DeDias"/> até <paramref name="AteDias"/> dias, inclusive (nulo = sem teto, só a última).</summary>
public sealed record FaixaDefinida(string Nome, int DeDias, int? AteDias)
{
    public bool Contem(int diasEmAtraso) => diasEmAtraso >= DeDias && (AteDias is null || diasEmAtraso <= AteDias);
}

/// <summary>
/// As faixas de atraso da inadimplência, configuração do gestor e FONTE ÚNICA para financeiro, régua
/// e telas. Guardadas como limites superiores crescentes: [5, 15, 30, 60] vira 1 a 5, 6 a 15, 16 a 30,
/// 31 a 60 e "Acima de 60 dias". Montadas assim, as faixas nunca se sobrepõem nem deixam buraco: a
/// primeira começa em 1 (o que vence hoje não está em atraso) e cada uma começa no dia seguinte ao
/// fim da anterior.
/// </summary>
public sealed class FaixasDeAtraso
{
    public const int MaximoDeLimites = 8;

    public FaixasDeAtraso(IEnumerable<int> limitesSuperiores)
    {
        ArgumentNullException.ThrowIfNull(limitesSuperiores);
        var limites = limitesSuperiores.ToList();
        if (limites.Count is < 1 or > MaximoDeLimites)
        {
            throw new RegraVioladaException($"Informe de 1 a {MaximoDeLimites} limites de faixa de atraso (por exemplo: 5, 15, 30, 60).", "faixasDeAtraso");
        }

        for (var i = 0; i < limites.Count; i++)
        {
            if (limites[i] < 1 || limites[i] > 3650 || (i > 0 && limites[i] <= limites[i - 1]))
            {
                throw new RegraVioladaException("Os limites das faixas de atraso vão em dias, crescendo e sem repetir (por exemplo: 5, 15, 30, 60).", "faixasDeAtraso");
            }
        }

        LimitesSuperiores = limites;
        var faixas = new List<FaixaDefinida>();
        var de = 1;
        foreach (var ate in limites)
        {
            faixas.Add(new FaixaDefinida(de == ate ? $"{ate} {(ate == 1 ? "dia" : "dias")}" : $"{de} a {ate} dias", de, ate));
            de = ate + 1;
        }

        faixas.Add(new FaixaDefinida($"Acima de {limites[^1]} dias", de, null));
        Faixas = faixas;
    }

    /// <summary>Limites do padrão do mockup aprovado: 1–5, 6–15, 16–30, 31–60 e acima de 60 dias.</summary>
    public static IReadOnlyList<int> LimitesPadrao { get; } = [5, 15, 30, 60];

    public static FaixasDeAtraso Padrao { get; } = new(LimitesPadrao);

    public IReadOnlyList<int> LimitesSuperiores { get; }

    public IReadOnlyList<FaixaDefinida> Faixas { get; }

    /// <summary>A faixa de um atraso em dias (de 1 em diante). Zero ou menos não é atraso.</summary>
    public FaixaDefinida FaixaDe(int diasEmAtraso)
    {
        if (diasEmAtraso < 1)
        {
            throw new RegraVioladaException("Quem vence hoje ou depois não está em atraso.", "diasDeAtraso");
        }

        return Faixas.First(f => f.Contem(diasEmAtraso));
    }
}
