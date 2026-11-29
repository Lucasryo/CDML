using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

public enum SituacaoDoConvenio
{
    Ativo = 1,

    /// <summary>Não aceita guia nova; as que já existem seguem o ciclo.</summary>
    Pausado = 2,

    /// <summary>Encerrado com data; continua nos relatórios.</summary>
    Encerrado = 3
}

/// <summary>Quando o convênio exige autorização prévia.</summary>
public enum ExigenciaDeAutorizacao
{
    Nunca = 0,
    Sempre = 1,

    /// <summary>Só nos procedimentos da lista do convênio.</summary>
    SoNosProcedimentos = 2
}

/// <summary>
/// As regras de faturamento de um convênio, ligadas 1:1 à contraparte do tipo Convênio (que é o
/// devedor no financeiro). Convênio é dado: nenhuma regra do código depende do nome da operadora.
/// </summary>
public sealed class ConvenioDeFaturamento
{
    public const int PrazoPadraoEmDias = 30;

    private ConvenioDeFaturamento()
    {
        RegistroAns = string.Empty;
        ProcedimentosQueExigemAutorizacao = [];
    }

    public Guid Id { get; private set; }

    /// <summary>A contraparte do tipo Convênio (devedor dos recebíveis).</summary>
    public Guid ContraparteId { get; private set; }

    /// <summary>Registro da operadora na ANS (6 dígitos). Vazio quando <see cref="EhOperadoraAns"/> é falso.</summary>
    public string RegistroAns { get; private set; }

    /// <summary>
    /// v92 (dono): falso para cartão de desconto ou assistência que NÃO é operadora de plano de saúde na ANS. Aí o registro ANS não
    /// existe, o convênio não gera guia TISS e o atendimento é cobrado como particular, pelo preço da tabela do convênio.
    /// </summary>
    public bool EhOperadoraAns { get; private set; } = true;

    /// <summary>A frase de quem tenta mandar guia de um convênio que não é operadora ANS.</summary>
    public const string FraseSemTiss = "Este convênio não é operadora ANS (cartão ou assistência): não gera guia TISS. O atendimento é cobrado como particular, pela tabela dele.";

    /// <summary>Dias corridos depois do atendimento para a guia ser baixada no portal.</summary>
    public int PrazoDeEnvioEmDias { get; private set; }

    /// <summary>Dias corridos da baixa até o pagamento (vencimento do recebível).</summary>
    public int PrazoDePagamentoEmDias { get; private set; }

    /// <summary>Versão do TISS que a operadora aceita (cadastro; padrão 4.03.00).</summary>
    public string VersaoTiss { get; private set; } = TabelasTiss.VersaoPadrao;

    /// <summary>Prazo de recurso de glosa em dias: vem do contrato (RN 503; a ANS não fixa). Nulo enquanto não informado.</summary>
    public int? PrazoDeRecursoEmDias { get; private set; }

    /// <summary>Código da clínica na operadora (codigoPrestadorNaOperadora, até 14); sem ele, o XML usa o CNPJ da clínica.</summary>
    public string? CodigoDaClinicaNaOperadora { get; private set; }

    public ExigenciaDeAutorizacao ExigeAutorizacao { get; private set; }

    /// <summary>Códigos TUSS que pedem autorização quando a exigência é <see cref="ExigenciaDeAutorizacao.SoNosProcedimentos"/>.</summary>
    public string[] ProcedimentosQueExigemAutorizacao { get; private set; }

    /// <summary>Categoria de receita do plano de contas em que o recebível entra.</summary>
    public Guid CategoriaDeReceitaId { get; private set; }

    public SituacaoDoConvenio Situacao { get; private set; }

    public DateOnly? EncerradoEm { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public static ConvenioDeFaturamento Criar(Guid contraparteId, string registroAns, int prazoDeEnvio, int prazoDePagamento,
        ExigenciaDeAutorizacao exige, IEnumerable<string>? procedimentos, Guid categoriaDeReceitaId, DateTimeOffset agora, bool ehOperadoraAns = true)
    {
        if (contraparteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o cadastro do convênio.", "contraparte");
        }

        var c = new ConvenioDeFaturamento { Id = Guid.NewGuid(), ContraparteId = contraparteId, Situacao = SituacaoDoConvenio.Ativo, CriadoEm = agora };
        c.Alterar(registroAns, prazoDeEnvio, prazoDePagamento, exige, procedimentos, categoriaDeReceitaId, ehOperadoraAns);
        return c;
    }

    public void Alterar(string registroAns, int prazoDeEnvio, int prazoDePagamento, ExigenciaDeAutorizacao exige, IEnumerable<string>? procedimentos, Guid categoriaDeReceitaId,
        bool ehOperadoraAns = true)
    {
        var ans = new string((registroAns ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (!ehOperadoraAns)
        {
            ans = string.Empty; // sem registro: não há o que guardar, e um número solto pareceria operadora
        }
        else if (ans.Length != 6)
        {
            throw new RegraVioladaException(FraseDoAns, "registroAns");
        }

        if (prazoDeEnvio is < 1 or > 365)
        {
            throw new RegraVioladaException("O prazo de envio fica entre 1 e 365 dias depois do atendimento.", "prazoDeEnvio");
        }

        if (prazoDePagamento is < 0 or > 365)
        {
            throw new RegraVioladaException("O prazo de pagamento fica entre 0 e 365 dias.", "prazoDePagamento");
        }

        if (categoriaDeReceitaId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha a categoria de receita do convênio no plano de contas.", "categoria");
        }

        var codigos = (procedimentos ?? []).Select(Procedimento.LimparCodigo).Where(c => c.Length > 0).Distinct().ToArray();
        if (exige == ExigenciaDeAutorizacao.SoNosProcedimentos && codigos.Length == 0)
        {
            throw new RegraVioladaException("Diga quais procedimentos pedem autorização, ou escolha \"sempre\" ou \"nunca\".", "procedimentos");
        }

        RegistroAns = ans;
        EhOperadoraAns = ehOperadoraAns;
        PrazoDeEnvioEmDias = prazoDeEnvio;
        PrazoDePagamentoEmDias = prazoDePagamento;
        ExigeAutorizacao = exige;
        ProcedimentosQueExigemAutorizacao = exige == ExigenciaDeAutorizacao.SoNosProcedimentos ? codigos : [];
        CategoriaDeReceitaId = categoriaDeReceitaId;
    }

    /// <summary>A frase do registro ANS que falta ou está errado: aponta a saída do cartão ou da assistência.</summary>
    public const string FraseDoAns = "O registro ANS tem 6 números (está no cartão do convênio e no site da ANS). Se não for operadora ANS (cartão ou assistência), marque essa opção.";

    public bool ExigeAutorizacaoPara(string codigoTuss) => ExigeAutorizacao switch
    {
        ExigenciaDeAutorizacao.Sempre => true,
        ExigenciaDeAutorizacao.SoNosProcedimentos => ProcedimentosQueExigemAutorizacao.Contains(Procedimento.LimparCodigo(codigoTuss)),
        _ => false,
    };

    /// <summary>Dados TISS do contrato: versão aceita, prazo de recurso e código da clínica na operadora.</summary>
    public void DefinirTiss(string? versaoTiss, int? prazoDeRecursoEmDias, string? codigoDaClinicaNaOperadora)
    {
        var versao = string.IsNullOrWhiteSpace(versaoTiss) ? TabelasTiss.VersaoPadrao : versaoTiss.Trim();
        if (versao.Length != 7 || versao[1] != '.' || versao[4] != '.' || !versao.Where(c => c != '.').All(char.IsAsciiDigit))
        {
            throw new RegraVioladaException("A versão do TISS tem o formato 4.03.00.", "versaoTiss");
        }

        if (prazoDeRecursoEmDias is < 1 or > 365)
        {
            throw new RegraVioladaException("O prazo de recurso fica entre 1 e 365 dias (está no contrato com a operadora).", "prazoDeRecurso");
        }

        var codigo = string.IsNullOrWhiteSpace(codigoDaClinicaNaOperadora) ? null : codigoDaClinicaNaOperadora.Trim();
        if (codigo is { Length: > 14 })
        {
            throw new RegraVioladaException("O código da clínica na operadora tem até 14 caracteres.", "codigoNaOperadora");
        }

        VersaoTiss = versao;
        PrazoDeRecursoEmDias = prazoDeRecursoEmDias;
        CodigoDaClinicaNaOperadora = codigo;
    }

    public void Pausar()
    {
        if (Situacao == SituacaoDoConvenio.Encerrado)
        {
            throw new RegraVioladaException("Este convênio está encerrado.", "situacao");
        }

        Situacao = SituacaoDoConvenio.Pausado;
    }

    public void Reativar()
    {
        if (Situacao == SituacaoDoConvenio.Encerrado)
        {
            throw new RegraVioladaException("Convênio encerrado não volta: cadastre de novo se a clínica voltar a atender.", "situacao");
        }

        Situacao = SituacaoDoConvenio.Ativo;
    }

    public void Encerrar(DateOnly em)
    {
        Situacao = SituacaoDoConvenio.Encerrado;
        EncerradoEm = em;
    }
}

/// <summary>Código e descrição de procedimento (TUSS).</summary>
public static class Procedimento
{
    /// <summary>Só os dígitos do código (TUSS tem 8; outras tabelas podem ter outro tamanho).</summary>
    public static string LimparCodigo(string? codigo) => new((codigo ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
}

/// <summary>
/// Um preço da tabela do convênio, com vigência. Preço novo para o mesmo código fecha o anterior; o
/// valor da guia é o da linha vigente na data do atendimento.
/// </summary>
public sealed class PrecoDeProcedimento
{
    private PrecoDeProcedimento()
    {
        CodigoTuss = string.Empty;
        Descricao = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    public string CodigoTuss { get; private set; }

    /// <summary>Tabela de referência TISS do código (tabela 87): 22 procedimentos, 18 diárias e taxas, 19 materiais, 20 medicamentos, 00 tabela própria.</summary>
    public string CodigoTabela { get; private set; } = TabelasTiss.TabelaDeProcedimentos;

    public string Descricao { get; private set; }

    public decimal Valor { get; private set; }

    public DateOnly VigenteDe { get; private set; }

    /// <summary>Último dia de validade; nulo enquanto vale.</summary>
    public DateOnly? VigenteAte { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; } = string.Empty;

    /// <summary>Quando a vigência foi fechada (por preço novo ou à mão) e por quem.</summary>
    public DateTimeOffset? EncerradoEm { get; private set; }

    public string? EncerradoPorNome { get; private set; }

    public bool VigenteEm(DateOnly data) => data >= VigenteDe && (VigenteAte is null || data <= VigenteAte);

    public static PrecoDeProcedimento Criar(Guid convenioId, string codigoTuss, string descricao, decimal valor, DateOnly vigenteDe, Autor autor, DateTimeOffset agora,
        string codigoTabela = TabelasTiss.TabelaDeProcedimentos)
    {
        if (!TabelasTiss.TabelasDeReferencia.Contains(codigoTabela))
        {
            throw new RegraVioladaException("Tabela de referência inválida: use 22 (procedimentos), 18, 19, 20 ou 00.", "codigoTabela");
        }

        if (valor > TabelasTiss.ValorMaximo)
        {
            throw new RegraVioladaException("Valor acima do que o TISS aceita (R$ 99.999.999,99).", "valor");
        }

        if (descricao?.Trim().Length > 150)
        {
            throw new RegraVioladaException("A descrição do procedimento tem até 150 caracteres (TISS).", "descricao");
        }

        ArgumentNullException.ThrowIfNull(autor);
        var codigo = Procedimento.LimparCodigo(codigoTuss);
        if (codigo.Length is < 6 or > 10)
        {
            throw new RegraVioladaException("Informe o código do procedimento (TUSS tem 8 números).", "codigo");
        }

        if (string.IsNullOrWhiteSpace(descricao))
        {
            throw new RegraVioladaException("Informe a descrição do procedimento.", "descricao");
        }

        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor (maior que zero, duas casas).", "valor");
        }

        return new PrecoDeProcedimento
        {
            Id = Guid.NewGuid(),
            ConvenioId = convenioId,
            CodigoTuss = codigo,
            CodigoTabela = codigoTabela,
            Descricao = descricao.Trim(),
            Valor = valor,
            VigenteDe = vigenteDe,
            CriadoEm = agora,
            CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>Fecha a vigência no dia anterior ao início do preço que entra no lugar.</summary>
    public void EncerrarAntesDe(DateOnly inicioDoNovo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (inicioDoNovo <= VigenteDe)
        {
            throw new RegraVioladaException($"Já existe preço para este procedimento desde {VigenteDe:dd/MM/yyyy}: o novo começa depois disso.", "vigenteDe");
        }

        VigenteAte = inicioDoNovo.AddDays(-1);
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }

    public void Encerrar(DateOnly ultimoDia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (ultimoDia < VigenteDe)
        {
            throw new RegraVioladaException("O último dia vem depois do dia em que o preço começou a valer.", "vigenteAte");
        }

        VigenteAte = ultimoDia;
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }
}
