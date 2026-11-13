using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Faturamento;

public enum TipoDeGuia
{
    Consulta = 1,

    /// <summary>Serviço profissional / serviço auxiliar de diagnóstico e terapia.</summary>
    SpSadt = 2
}

/// <summary>O ciclo da guia: rascunho → pronta → baixada → paga | glosada (→ em recurso | perda).</summary>
public enum SituacaoDaGuia
{
    Rascunho = 1,
    Pronta = 2,

    /// <summary>Baixada no portal da operadora, com o número que o portal gerou. Virou recebível.</summary>
    Baixada = 3,
    Paga = 4,

    /// <summary>Retorno da operadora com valor menor (glosa) e recurso ainda não iniciado. Pelo padrão da clínica, vai direto para recurso.</summary>
    Glosada = 5,
    EmRecurso = 6,

    /// <summary>Glosa dada como perda, com aprovação da gestora.</summary>
    Perda = 7,
    Cancelada = 8
}

/// <summary>Quem executou o atendimento, como vai na guia.</summary>
public sealed record ProfissionalDaGuia(string Nome, string Conselho, string NumeroNoConselho, string UfDoConselho, string Cbo, Guid? ContraparteId = null)
{
    public bool Completo =>
        !string.IsNullOrWhiteSpace(Nome) && !string.IsNullOrWhiteSpace(Conselho) && !string.IsNullOrWhiteSpace(NumeroNoConselho)
        && UfDoConselho?.Trim().Length == 2 && !string.IsNullOrWhiteSpace(Cbo);
}

/// <summary>Um procedimento da guia. O valor unitário vem da tabela vigente na data do atendimento (nulo enquanto não há preço).</summary>
public sealed class ItemDaGuia
{
    private ItemDaGuia()
    {
        CodigoTuss = string.Empty;
        Descricao = string.Empty;
    }

    public int Id { get; private set; }

    public string CodigoTuss { get; private set; }

    public string Descricao { get; private set; }

    public int Quantidade { get; private set; }

    public decimal? ValorUnitario { get; private set; }

    public decimal Valor => (ValorUnitario ?? 0m) * Quantidade;

    internal static ItemDaGuia Novo(string codigo, string descricao, int quantidade)
    {
        var c = Procedimento.LimparCodigo(codigo);
        if (c.Length == 0)
        {
            throw new RegraVioladaException("Informe o código do procedimento.", "itens");
        }

        if (quantidade is < 1 or > 999)
        {
            throw new RegraVioladaException("A quantidade de cada procedimento vai de 1 a 999.", "itens");
        }

        return new ItemDaGuia { CodigoTuss = c, Descricao = (descricao ?? string.Empty).Trim(), Quantidade = quantidade };
    }

    internal void DefinirPreco(decimal? valorUnitario, string? descricaoDaTabela)
    {
        ValorUnitario = valorUnitario;
        if (string.IsNullOrWhiteSpace(Descricao) && !string.IsNullOrWhiteSpace(descricaoDaTabela))
        {
            Descricao = descricaoDaTabela.Trim();
        }
    }
}

/// <summary>Os dados de uma guia que a pessoa preenche (rascunho).</summary>
public sealed record DadosDaGuia(
    TipoDeGuia Tipo,
    Guid ConvenioId,
    Guid PacienteId,
    string PacienteNome,
    string? Carteirinha,
    DateOnly? ValidadeDaCarteirinha,
    DateOnly DataDoAtendimento,
    ProfissionalDaGuia Profissional,
    string? NumeroDaAutorizacao,
    DateOnly? ValidadeDaAutorizacao,
    IReadOnlyList<(string CodigoTuss, string? Descricao, int Quantidade)> Itens,
    string? Observacao);

/// <summary>
/// A guia de um atendimento por convênio. Numerada pelo sistema; baixada à mão no portal da
/// operadora, com o número do portal. Nada se apaga: guia errada se cancela, número do portal se
/// corrige, e tudo fica na trilha.
/// </summary>
public sealed class Guia
{
    private readonly List<ItemDaGuia> _itens = [];

    private Guia()
    {
        PacienteNome = string.Empty;
        ProfissionalNome = string.Empty;
        Conselho = string.Empty;
        NumeroNoConselho = string.Empty;
        UfDoConselho = string.Empty;
        Cbo = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Número interno sequencial, único.</summary>
    public long Numero { get; private set; }

    public TipoDeGuia Tipo { get; private set; }

    public Guid ConvenioId { get; private set; }

    public Guid PacienteId { get; private set; }

    public string PacienteNome { get; private set; }

    public string? Carteirinha { get; private set; }

    public DateOnly? ValidadeDaCarteirinha { get; private set; }

    public DateOnly DataDoAtendimento { get; private set; }

    /// <summary>Mês do atendimento (dia 1): agrupa o recebível do convênio.</summary>
    public DateOnly Competencia { get; private set; }

    public string ProfissionalNome { get; private set; }

    public string Conselho { get; private set; }

    public string NumeroNoConselho { get; private set; }

    public string UfDoConselho { get; private set; }

    public string Cbo { get; private set; }

    public Guid? ProfissionalId { get; private set; }

    public string? NumeroDaAutorizacao { get; private set; }

    public DateOnly? ValidadeDaAutorizacao { get; private set; }

    public string? Observacao { get; private set; }

    public IReadOnlyList<ItemDaGuia> Itens => _itens;

    public SituacaoDaGuia Situacao { get; private set; }

    public string? NumeroNoPortal { get; private set; }

    public DateOnly? BaixadaEm { get; private set; }

    public string? BaixadaPorNome { get; private set; }

    /// <summary>O título a receber do convênio em que esta guia foi somada.</summary>
    public Guid? TituloId { get; private set; }

    /// <summary>Valor da guia quando foi baixada (o que entrou no recebível).</summary>
    public decimal? ValorBaixado { get; private set; }

    public decimal? ValorPago { get; private set; }

    /// <summary>Diferença entre o valor baixado e o pago (glosa). Fica para o recurso (fase 2).</summary>
    public decimal? ValorGlosado { get; private set; }

    public string? MotivoDaGlosa { get; private set; }

    public DateOnly? RetornoEm { get; private set; }

    public string? MotivoDaPerda { get; private set; }

    public string? PerdaAprovadaPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    /// <summary>Soma dos itens com preço.</summary>
    public decimal Valor => _itens.Sum(i => i.Valor);

    public ProfissionalDaGuia Profissional => new(ProfissionalNome, Conselho, NumeroNoConselho, UfDoConselho, Cbo, ProfissionalId);

    public static Guia Criar(long numero, DadosDaGuia dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (numero < 1)
        {
            throw new RegraVioladaException("Número de guia inválido.", "numero");
        }

        var g = new Guia { Id = Guid.NewGuid(), Numero = numero, Situacao = SituacaoDaGuia.Rascunho, CriadaEm = agora, CriadaPorNome = autor.Nome };
        g.AplicarDados(dados);
        return g;
    }

    /// <summary>Edita o rascunho. Guia pronta editada volta a rascunho (precisa ser conferida de novo).</summary>
    public void Editar(DadosDaGuia dados)
    {
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            throw new RegraVioladaException("Guia baixada não se edita: o que foi enviado à operadora fica como está. Corrija o número do portal, se for o caso.", "situacao");
        }

        AplicarDados(dados);
        Situacao = SituacaoDaGuia.Rascunho;
    }

    /// <summary>Copia os preços da tabela para os itens (valor unitário nulo quando o código não tem preço vigente).</summary>
    public void AplicarPrecos(Func<string, (decimal Valor, string Descricao)?> precoVigente)
    {
        ArgumentNullException.ThrowIfNull(precoVigente);
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            return;
        }

        foreach (var item in _itens)
        {
            var preco = precoVigente(item.CodigoTuss);
            item.DefinirPreco(preco?.Valor, preco?.Descricao);
        }
    }

    /// <summary>Marca como pronta. Quem chama já conferiu (a conferência mora na aplicação e explica o que falta).</summary>
    public void MarcarPronta(IReadOnlyList<string> pendencias)
    {
        ArgumentNullException.ThrowIfNull(pendencias);
        if (Situacao != SituacaoDaGuia.Rascunho)
        {
            throw new RegraVioladaException("Só um rascunho vira guia pronta.", "situacao");
        }

        if (pendencias.Count > 0)
        {
            throw new RegraVioladaException("Falta resolver: " + string.Join("; ", pendencias) + ".", "pendencias");
        }

        Situacao = SituacaoDaGuia.Pronta;
    }

    public void Baixar(string numeroNoPortal, DateOnly data, Autor autor)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDaGuia.Pronta)
        {
            throw new RegraVioladaException($"A guia {Numero} não está pronta: só guia pronta (conferida) é baixada.", "situacao");
        }

        if (data < DataDoAtendimento)
        {
            throw new RegraVioladaException($"A baixa da guia {Numero} não pode ser antes do atendimento ({DataDoAtendimento:dd/MM/yyyy}).", "data");
        }

        NumeroNoPortal = LimparNumeroDoPortal(numeroNoPortal, Numero);
        BaixadaEm = data;
        BaixadaPorNome = autor.Nome;
        ValorBaixado = Valor;
        Situacao = SituacaoDaGuia.Baixada;
    }

    public void LigarAoTitulo(Guid tituloId) => TituloId = tituloId;

    /// <summary>Corrige o número do portal (digitado errado). O antigo fica na trilha.</summary>
    public string CorrigirNumeroDoPortal(string novo)
    {
        if (NumeroNoPortal is null)
        {
            throw new RegraVioladaException("Esta guia ainda não foi baixada.", "situacao");
        }

        var antigo = NumeroNoPortal;
        NumeroNoPortal = LimparNumeroDoPortal(novo, Numero);
        if (NumeroNoPortal == antigo)
        {
            throw new RegraVioladaException("O número novo é igual ao atual.", "numeroNoPortal");
        }

        return antigo;
    }

    /// <summary>
    /// Retorno da operadora para esta guia. Valor igual ao baixado: paga. Menor: glosada e, pelo
    /// padrão da clínica, já em recurso, com a diferença e o motivo guardados.
    /// </summary>
    public void RegistrarRetorno(decimal valorPago, string? motivoDaGlosa, DateOnly data)
    {
        if (Situacao != SituacaoDaGuia.Baixada)
        {
            throw new RegraVioladaException($"A guia {Numero} não está aguardando retorno da operadora.", "situacao");
        }

        if (valorPago < 0 || !Dinheiro.TemDuasCasas(valorPago))
        {
            throw new RegraVioladaException("Informe o valor pago (zero ou mais, duas casas).", "valorPago");
        }

        if (valorPago > ValorBaixado)
        {
            throw new RegraVioladaException($"O valor pago passa do valor da guia ({Dinheiro.Formatar(ValorBaixado!.Value)}).", "valorPago");
        }

        var glosa = ValorBaixado!.Value - valorPago;
        if (glosa > 0 && string.IsNullOrWhiteSpace(motivoDaGlosa))
        {
            throw new RegraVioladaException("Informe o motivo da glosa (está no demonstrativo da operadora).", "motivoDaGlosa");
        }

        ValorPago = valorPago;
        ValorGlosado = glosa;
        MotivoDaGlosa = glosa > 0 ? motivoDaGlosa!.Trim() : null;
        RetornoEm = data;
        Situacao = glosa > 0 ? SituacaoDaGuia.EmRecurso : SituacaoDaGuia.Paga;
    }

    /// <summary>Dá a glosa como perda (exceção ao recurso), com motivo e quem aprovou.</summary>
    public void DarComoPerda(string motivo, Autor aprovador)
    {
        ArgumentNullException.ThrowIfNull(aprovador);
        if (Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso))
        {
            throw new RegraVioladaException("Só glosa (em recurso) pode ser dada como perda.", "situacao");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga por que a glosa vai ser dada como perda.", "motivo");
        }

        MotivoDaPerda = motivo.Trim();
        PerdaAprovadaPorNome = aprovador.Nome;
        Situacao = SituacaoDaGuia.Perda;
    }

    public void Cancelar(string motivo)
    {
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            throw new RegraVioladaException("Guia já baixada não se cancela: ela já virou recebível.", "situacao");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo do cancelamento.", "motivo");
        }

        MotivoDoCancelamento = motivo.Trim();
        Situacao = SituacaoDaGuia.Cancelada;
    }

    private static string LimparNumeroDoPortal(string? numero, long guia)
    {
        var limpo = (numero ?? string.Empty).Trim();
        if (limpo.Length == 0)
        {
            throw new RegraVioladaException($"Informe o número que o portal da operadora gerou para a guia {guia}.", "numeroNoPortal");
        }

        if (limpo.Length > 40)
        {
            throw new RegraVioladaException("O número do portal passa de 40 caracteres: confira.", "numeroNoPortal");
        }

        return limpo;
    }

    private void AplicarDados(DadosDaGuia d)
    {
        ArgumentNullException.ThrowIfNull(d);
        ArgumentNullException.ThrowIfNull(d.Profissional);
        if (d.ConvenioId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o convênio.", "convenio");
        }

        if (d.PacienteId == Guid.Empty || string.IsNullOrWhiteSpace(d.PacienteNome))
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        if (d.Itens is null || d.Itens.Count == 0)
        {
            throw new RegraVioladaException("Inclua ao menos um procedimento.", "itens");
        }

        Tipo = d.Tipo;
        ConvenioId = d.ConvenioId;
        PacienteId = d.PacienteId;
        PacienteNome = d.PacienteNome.Trim();
        Carteirinha = string.IsNullOrWhiteSpace(d.Carteirinha) ? null : d.Carteirinha.Trim();
        ValidadeDaCarteirinha = d.ValidadeDaCarteirinha;
        DataDoAtendimento = d.DataDoAtendimento;
        Competencia = new DateOnly(d.DataDoAtendimento.Year, d.DataDoAtendimento.Month, 1);
        ProfissionalNome = (d.Profissional.Nome ?? string.Empty).Trim();
        Conselho = (d.Profissional.Conselho ?? string.Empty).Trim().ToUpperInvariant();
        NumeroNoConselho = (d.Profissional.NumeroNoConselho ?? string.Empty).Trim();
        UfDoConselho = (d.Profissional.UfDoConselho ?? string.Empty).Trim().ToUpperInvariant();
        Cbo = (d.Profissional.Cbo ?? string.Empty).Trim();
        ProfissionalId = d.Profissional.ContraparteId;
        NumeroDaAutorizacao = string.IsNullOrWhiteSpace(d.NumeroDaAutorizacao) ? null : d.NumeroDaAutorizacao.Trim();
        ValidadeDaAutorizacao = d.ValidadeDaAutorizacao;
        Observacao = string.IsNullOrWhiteSpace(d.Observacao) ? null : d.Observacao.Trim();
        _itens.Clear();
        _itens.AddRange(d.Itens.Select(i => ItemDaGuia.Novo(i.CodigoTuss, i.Descricao ?? string.Empty, i.Quantidade)));
    }
}
