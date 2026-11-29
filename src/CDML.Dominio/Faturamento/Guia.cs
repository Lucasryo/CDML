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

    /// <summary>Tabela de referência TISS do código (tabela 87; 22 = procedimentos). Vem da tabela de preço.</summary>
    public string CodigoTabela { get; private set; } = TabelasTiss.TabelaDeProcedimentos;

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

        var d = (descricao ?? string.Empty).Trim();
        return new ItemDaGuia { CodigoTuss = c, Descricao = d.Length > 150 ? d[..150] : d, Quantidade = quantidade };
    }

    internal void DefinirPreco(decimal? valorUnitario, string? descricaoDaTabela, string? codigoTabela)
    {
        ValorUnitario = valorUnitario;
        if (!string.IsNullOrWhiteSpace(codigoTabela))
        {
            CodigoTabela = codigoTabela;
        }

        if (string.IsNullOrWhiteSpace(Descricao) && !string.IsNullOrWhiteSpace(descricaoDaTabela))
        {
            Descricao = descricaoDaTabela.Trim();
        }
    }
}

/// <summary>
/// Os dados de uma guia que a pessoa preenche (rascunho), com os campos TISS 4.03.00
/// (docs/faturamento/tiss.md, seção 2). Os que têm padrão vêm preenchidos e só mudam na exceção.
/// </summary>
/// <param name="SenhaDaAutorizacao">Senha da autorização (dadosAutorizacao/senha), copiada do portal.</param>
/// <param name="ValidadeDaSenha">dadosAutorizacao/dataValidadeSenha.</param>
/// <param name="TipoDeConsulta">Obrigatório na consulta (primeira ou retorno); na SP/SADT, só se o tipo de atendimento for consulta.</param>
/// <param name="TipoDeAtendimento">Obrigatório na SP/SADT (tabela 50; exame é 23).</param>
/// <param name="DataDaAutorizacao">dadosAutorizacao/dataAutorizacao, quando houve autorização.</param>
/// <param name="IndicacaoClinica">SP/SADT: obrigatória em pequena cirurgia, terapia e procedimento com diretriz.</param>
public sealed record DadosDaGuia(
    TipoDeGuia Tipo,
    Guid ConvenioId,
    Guid PacienteId,
    string PacienteNome,
    string? Carteirinha,
    DateOnly? ValidadeDaCarteirinha,
    DateOnly DataDoAtendimento,
    ProfissionalDaGuia Profissional,
    string? SenhaDaAutorizacao,
    DateOnly? ValidadeDaSenha,
    IReadOnlyList<(string CodigoTuss, string? Descricao, int Quantidade)> Itens,
    string? Observacao,
    TipoDeConsulta? TipoDeConsulta = null,
    TipoDeAtendimento? TipoDeAtendimento = null,
    DateOnly? DataDaAutorizacao = null,
    bool AtendimentoRecemNato = false,
    IndicacaoDeAcidente IndicacaoDeAcidente = IndicacaoDeAcidente.NaoAcidente,
    RegimeDeAtendimento RegimeDeAtendimento = RegimeDeAtendimento.Ambulatorial,
    CaraterDoAtendimento CaraterDoAtendimento = CaraterDoAtendimento.Eletivo,
    string? IndicacaoClinica = null);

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

    /// <summary>Número interno sequencial, único: é o numeroGuiaPrestador do TISS.</summary>
    public long Numero { get; private set; }

    public TipoDeGuia Tipo { get; private set; }

    public Guid ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    public Guid PacienteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    /// <remarks>O nome do beneficiário que foi na guia não muda: é o que a operadora recebeu.</remarks>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;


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

    /// <summary>dadosAutorizacao/senha (do portal).</summary>
    public string? SenhaDaAutorizacao { get; private set; }

    /// <summary>dadosAutorizacao/dataValidadeSenha.</summary>
    public DateOnly? ValidadeDaSenha { get; private set; }

    /// <summary>dadosAutorizacao/dataAutorizacao.</summary>
    public DateOnly? DataDaAutorizacao { get; private set; }

    public TipoDeConsulta? TipoDeConsulta { get; private set; }

    public TipoDeAtendimento? TipoDeAtendimento { get; private set; }

    /// <summary>atendimentoRN: recém-nato atendido no contrato do responsável.</summary>
    public bool AtendimentoRecemNato { get; private set; }

    public IndicacaoDeAcidente IndicacaoDeAcidente { get; private set; }

    public RegimeDeAtendimento RegimeDeAtendimento { get; private set; }

    public CaraterDoAtendimento CaraterDoAtendimento { get; private set; }

    public string? IndicacaoClinica { get; private set; }

    /// <summary>Até 500 caracteres (TISS).</summary>
    public string? Observacao { get; private set; }

    public IReadOnlyList<ItemDaGuia> Itens => _itens;

    public SituacaoDaGuia Situacao { get; private set; }

    /// <summary>O número que o portal da operadora gerou: numeroGuiaOperadora no TISS (até 20).</summary>
    public string? NumeroNoPortal { get; private set; }

    /// <summary>O que mudou no preço desde a última vez que a guia foi marcada pronta (preço retroativo). Some ao marcar pronta.</summary>
    public string? AvisoDePreco { get; private set; }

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

    /// <summary>
    /// Quanto da glosa foi abatido do recebível do convênio no retorno (docs/decisoes/glosa-e-recurso.md). Pode ser menor que a
    /// glosa (o título já tinha recebido mais do que o valor novo, ou estava cancelado); nulo antes do retorno.
    /// </summary>
    public decimal? ValorAbatidoDoTitulo { get; private set; }

    /// <summary>Quanto o recurso acatado devolveu ao recebível (nunca mais do que foi abatido).</summary>
    public decimal? ValorDevolvidoAoTitulo { get; private set; }

    /// <summary>Quanto o recurso recuperou da glosa (resposta do convênio). Já está somado em <see cref="ValorPago"/>.</summary>
    public decimal? ValorRecuperado { get; private set; }

    /// <summary>A parte da glosa que ainda não voltou: o que um recurso ainda disputa, ou o que a perda dá por perdido.</summary>
    public decimal GlosaEmAberto => (ValorGlosado ?? 0m) - (ValorRecuperado ?? 0m);

    /// <summary>O que foi abatido do título e ainda não voltou para ele: o máximo que um recurso acatado devolve.</summary>
    public decimal AbatidoSemDevolucao => (ValorAbatidoDoTitulo ?? 0m) - (ValorDevolvidoAoTitulo ?? 0m);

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
            throw new RegraVioladaException("Guia registrada não se edita: o que foi enviado à operadora fica como está. Corrija o número do portal, se for o caso.", "situacao");
        }

        AplicarDados(dados);
        Situacao = SituacaoDaGuia.Rascunho;
    }

    /// <summary>Copia os preços da tabela para os itens (valor unitário nulo quando o código não tem preço vigente).</summary>
    public void AplicarPrecos(Func<string, (decimal Valor, string Descricao, string CodigoTabela)?> precoVigente)
    {
        ArgumentNullException.ThrowIfNull(precoVigente);
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            return;
        }

        foreach (var item in _itens)
        {
            var preco = precoVigente(item.CodigoTuss);
            item.DefinirPreco(preco?.Valor, preco?.Descricao, preco?.CodigoTabela);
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
        AvisoDePreco = null;
    }

    /// <summary>Completa a autorização com o que o portal mostrou (senha e datas). Nulo mantém o que já havia.</summary>
    public void CompletarAutorizacao(string? senha, DateOnly? dataDaAutorizacao, DateOnly? validadeDaSenha)
    {
        if (senha is not null)
        {
            SenhaDaAutorizacao = Limitar(senha, 20, "senha");
        }

        DataDaAutorizacao = dataDaAutorizacao ?? DataDaAutorizacao;
        ValidadeDaSenha = validadeDaSenha ?? ValidadeDaSenha;
    }

    /// <summary>A senha que já tinha vencido no dia do atendimento não vale para a guia (a conferência e a fila de Autorizações usam esta regra).</summary>
    public static bool SenhaVenceAntesDoAtendimento(DateOnly? validadeDaSenha, DateOnly dataDoAtendimento) =>
        validadeDaSenha is { } validade && validade < dataDoAtendimento;

    /// <summary>
    /// Informa a autorização inteira (fila de Autorizações): senha, data e validade passam a ser as informadas;
    /// validade nula = a operadora não deu validade. Só antes da baixa (o que foi enviado fica como está) e nunca com senha
    /// que já tinha vencido no atendimento: informar deixa a autorização em dia.
    /// </summary>
    public void InformarAutorizacao(string? senha, DateOnly? dataDaAutorizacao, DateOnly? validadeDaSenha)
    {
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            throw new RegraVioladaException("Guia registrada não muda de autorização: o que foi enviado à operadora fica como está.", "situacao");
        }

        if (string.IsNullOrWhiteSpace(senha))
        {
            throw new RegraVioladaException("Informe a senha da autorização (está no portal).", "senhaDaAutorizacao");
        }

        if (dataDaAutorizacao is null)
        {
            throw new RegraVioladaException("Informe a data da autorização (está no portal).", "dataDaAutorizacao");
        }

        if (validadeDaSenha is { } validade && validade < dataDaAutorizacao)
        {
            throw new RegraVioladaException("A validade da senha não pode ser antes da data da autorização: confira as duas datas.", "validadeDaSenha");
        }

        if (SenhaVenceAntesDoAtendimento(validadeDaSenha, DataDoAtendimento))
        {
            throw new RegraVioladaException($"A senha venceu em {validadeDaSenha:dd/MM/yyyy}, antes do atendimento ({DataDoAtendimento:dd/MM/yyyy}): peça uma nova à operadora.", "validadeDaSenha");
        }

        SenhaDaAutorizacao = Limitar(senha, 20, "senhaDaAutorizacao");
        DataDaAutorizacao = dataDaAutorizacao;
        ValidadeDaSenha = validadeDaSenha;
    }

    /// <summary>
    /// Preço da tabela mudou para o período da guia (preço retroativo): o rascunho e a pronta passam a
    /// usar o preço novo na hora; a pronta volta a rascunho para ser conferida de novo, e fica o aviso
    /// do que mudou até ser marcada pronta. Guia baixada nunca muda de valor. Devolve se mudou algo.
    /// </summary>
    public bool AtualizarPrecoRetroativo(string codigoTuss, decimal novoValorUnitario, string descricao, string codigoTabela)
    {
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            return false;
        }

        var codigo = Procedimento.LimparCodigo(codigoTuss);
        var mudaram = _itens.Where(i => i.CodigoTuss == codigo && i.ValorUnitario != novoValorUnitario).ToList();
        if (mudaram.Count == 0)
        {
            return false;
        }

        var anterior = mudaram.Select(i => i.ValorUnitario).FirstOrDefault(v => v is not null);
        foreach (var item in mudaram)
        {
            item.DefinirPreco(novoValorUnitario, descricao, codigoTabela);
        }

        if (anterior is { } a)
        {
            AvisoDePreco = $"o preço de {codigo} mudou na tabela de {Dinheiro.Formatar(a)} para {Dinheiro.Formatar(novoValorUnitario)}: confira o valor e marque como pronta de novo";
        }

        if (Situacao == SituacaoDaGuia.Pronta)
        {
            Situacao = SituacaoDaGuia.Rascunho;
        }

        return true;
    }

    public void Baixar(string numeroNoPortal, DateOnly data, Autor autor)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao != SituacaoDaGuia.Pronta)
        {
            throw new RegraVioladaException($"A guia {Numero} não está pronta: só guia pronta (conferida) é registrada.", "situacao");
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
            throw new RegraVioladaException("Esta guia ainda não foi registrada.", "situacao");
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

    /// <summary>Guarda quanto da glosa foi abatido do recebível no retorno (quem calcula é <see cref="GlosaNoTitulo"/>).</summary>
    internal void RegistrarAbatimento(decimal abatido) => ValorAbatidoDoTitulo = abatido;

    /// <summary>Guarda quanto o recurso devolveu ao recebível (quem calcula é <see cref="GlosaNoTitulo"/>).</summary>
    internal void RegistrarDevolucao(decimal devolvido) => ValorDevolvidoAoTitulo = (ValorDevolvidoAoTitulo ?? 0m) + devolvido;

    /// <summary>
    /// A resposta do convênio ao recurso (docs/decisoes/glosa-e-recurso.md): o recuperado soma no pago. Acatado inteiro: a guia
    /// fica paga. Em parte ou negado: a guia continua em recurso, com o resto da glosa em aberto, até a gestora dar como perda
    /// (o sistema nunca dá perda sozinho).
    /// </summary>
    internal void AplicarRespostaDoRecurso(decimal recuperado)
    {
        if (Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso))
        {
            throw new RegraVioladaException($"A guia {Numero} não está em recurso.", "situacao");
        }

        if (recuperado < 0 || !Dinheiro.TemDuasCasas(recuperado) || recuperado > GlosaEmAberto)
        {
            throw new RegraVioladaException($"O valor recuperado vai de zero até a glosa em aberto ({Dinheiro.Formatar(GlosaEmAberto)}), com duas casas.", "valorRecuperado");
        }

        ValorRecuperado = (ValorRecuperado ?? 0m) + recuperado;
        ValorPago = (ValorPago ?? 0m) + recuperado;
        if (GlosaEmAberto == 0m)
        {
            Situacao = SituacaoDaGuia.Paga;
        }
    }

    public void Cancelar(string motivo)
    {
        if (Situacao is not (SituacaoDaGuia.Rascunho or SituacaoDaGuia.Pronta))
        {
            throw new RegraVioladaException("Guia já registrada não se cancela: ela já virou recebível.", "situacao");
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

        if (limpo.Length > 20)
        {
            throw new RegraVioladaException("O número do portal passa de 20 caracteres (limite do TISS): confira.", "numeroNoPortal");
        }

        return limpo;
    }

    private static string? Limitar(string? texto, int maximo, string campo)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var t = texto.Trim();
        if (t.Length > maximo)
        {
            throw new RegraVioladaException($"Passa de {maximo} caracteres (limite do TISS): confira.", campo);
        }

        return t;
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
        Carteirinha = Limitar(d.Carteirinha, 20, "carteirinha");
        ValidadeDaCarteirinha = d.ValidadeDaCarteirinha;
        DataDoAtendimento = d.DataDoAtendimento;
        Competencia = new DateOnly(d.DataDoAtendimento.Year, d.DataDoAtendimento.Month, 1);
        ProfissionalNome = (d.Profissional.Nome ?? string.Empty).Trim();
        Conselho = (d.Profissional.Conselho ?? string.Empty).Trim().ToUpperInvariant();
        NumeroNoConselho = (d.Profissional.NumeroNoConselho ?? string.Empty).Trim();
        UfDoConselho = (d.Profissional.UfDoConselho ?? string.Empty).Trim().ToUpperInvariant();
        Cbo = (d.Profissional.Cbo ?? string.Empty).Trim();
        ProfissionalId = d.Profissional.ContraparteId;
        SenhaDaAutorizacao = Limitar(d.SenhaDaAutorizacao, 20, "senha");
        ValidadeDaSenha = d.ValidadeDaSenha;
        DataDaAutorizacao = d.DataDaAutorizacao;
        TipoDeConsulta = d.TipoDeConsulta;
        TipoDeAtendimento = d.Tipo == TipoDeGuia.SpSadt ? d.TipoDeAtendimento : null;
        AtendimentoRecemNato = d.AtendimentoRecemNato;
        IndicacaoDeAcidente = d.IndicacaoDeAcidente;
        RegimeDeAtendimento = d.RegimeDeAtendimento;
        CaraterDoAtendimento = d.CaraterDoAtendimento;
        IndicacaoClinica = Limitar(d.IndicacaoClinica, 500, "indicacaoClinica");
        Observacao = Limitar(d.Observacao, 500, "observacao");
        _itens.Clear();
        _itens.AddRange(d.Itens.Select(i => ItemDaGuia.Novo(i.CodigoTuss, i.Descricao ?? string.Empty, i.Quantidade)));
    }
}
