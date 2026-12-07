using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

// O pagamento do particular no balcão (decisão do dono, 15/11/2026): a recepção recebe, sem ganhar noções de finanças. Aqui
// moram as regras puras (sem banco): o preço da tabela do particular, a conferência do pagamento (formas, troco, parcelas,
// desconto) e o fechamento cego do caixa. Quem decide quem pode o quê é a aplicação (ServicoDoBalcao).

/// <summary>As formas que o balcão aceita. Cada uma vira um movimento na conta que o financeiro definiu para ela.</summary>
public enum FormaNoBalcao
{
    Dinheiro = 1,
    Pix = 2,
    CartaoDeDebito = 3,
    CartaoDeCredito = 4
}

/// <summary>
/// Um preço da tabela do particular, com vigência (como a tabela do convênio). A chave é o tipo de atendimento e, se quiser,
/// o código do procedimento e o profissional: quanto mais específico, mais forte (o preço da consulta com um profissional
/// vence o preço geral da consulta). Preço novo para a mesma chave fecha o anterior no dia de antes; nada se apaga.
/// </summary>
public sealed partial class PrecoDoParticular
{
    public const int DescricaoMaxima = 150;

    public const int EspecialidadeMaxima = 120;

    private PrecoDoParticular()
    {
        Descricao = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoDeAgendamento Tipo { get; private set; }

    /// <summary>Só os dígitos do código (TUSS ou da tabela própria). Nulo: vale para todo atendimento do tipo.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>O profissional (<c>ProfissionalDaClinica</c>). Nulo: vale para todos.</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>
    /// v95 (dono, 29/11/2026: "retirar todo vínculo de especialidade"): coluna SEM USO na regra. O preço que só tinha especialidade
    /// (sem tipo de atendimento) é <see cref="Legado"/> e não serve mais a nada (o tipo dele ganhou a cópia, ServicosSemEspecialidade);
    /// no preço com tipo, ela é ignorada. A limpeza da produção deixa nula (LimpezaDasEspecialidades). Fica no banco: só acrescenta.
    /// </summary>
    public string? Especialidade { get; private set; }

    /// <summary>v95: o preço antigo por especialidade sem tipo de atendimento (nem código). Fica no histórico e não vale para nada.</summary>
    public bool Legado => Especialidade is not null && TipoDeAtendimentoId is null && CodigoDoProcedimento is null;

    /// <summary>O tipo de atendimento da agenda (<c>TipoDeAtendimentoDaAgenda</c>, a "modalidade"). Nulo: todos.</summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    /// <summary>
    /// v91 (dono): o convênio (<c>ConvenioDeFaturamento</c>) que combinou este preço por especialidade, exame ou sessão (o BRASEG).
    /// Nulo: preço do particular. Um preço de convênio nunca serve ao particular, nem o contrário (<see cref="ServePara"/>).
    /// </summary>
    public Guid? ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    /// <summary>v95.1 "arrumar-tipos-da-partida": o preço do tipo repetido passa ao tipo que fica (valor e vigência iguais). Verdadeiro se mudou.</summary>
    public bool PassarParaOTipo(Guid sai, Guid fica)
    {
        if (TipoDeAtendimentoId != sai) return false;
        TipoDeAtendimentoId = fica;
        return true;
    }

    public string Descricao { get; private set; }

    public decimal Valor { get; private set; }

    public DateOnly VigenteDe { get; private set; }

    /// <summary>Último dia de validade; nulo enquanto vale.</summary>
    public DateOnly? VigenteAte { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? EncerradoEm { get; private set; }

    public string? EncerradoPorNome { get; private set; }

    /// <summary>
    /// O mais específico vence: profissional + tipo de atendimento &gt; profissional &gt; tipo de atendimento &gt; o geral; o código do
    /// procedimento continua acima de tudo. v95 (dono: "sem especialidades"): a especialidade não conta.
    /// </summary>
    public int Especificidade => (CodigoDoProcedimento is null ? 0 : 10) + (ProfissionalId is not null
        ? (TipoDeAtendimentoId is null ? 4 : 5)
        : TipoDeAtendimentoId is null ? 0 : 1);

    public bool VigenteEm(DateOnly data) => data >= VigenteDe && (VigenteAte is null || data <= VigenteAte);

    /// <summary>
    /// Mesma chave: o preço novo fecha este. v95: a especialidade não faz parte da chave (o parâmetro ficou sem uso, para quem ainda
    /// o passa); o preço <see cref="Legado"/> não é a chave de nada.
    /// </summary>
    public bool MesmaChave(TipoDeAgendamento tipo, string? codigo, Guid? profissionalId, string? especialidade = null, Guid? tipoDeAtendimentoId = null, Guid? convenioId = null) =>
        !Legado && ConvenioId == (convenioId == Guid.Empty ? null : convenioId) && Tipo == tipo && CodigoDoProcedimento == LimparCodigo(codigo) && ProfissionalId == profissionalId
        && TipoDeAtendimentoId == (tipoDeAtendimentoId == Guid.Empty ? null : tipoDeAtendimentoId);

    /// <summary>
    /// Serve para o atendimento: mesmo tipo e, se o preço tem código, profissional ou tipo de atendimento, os mesmos. v95: a
    /// especialidade não decide (o parâmetro ficou sem uso); o preço <see cref="Legado"/> não serve.
    /// </summary>
    public bool ServePara(TipoDeAgendamento tipo, string? codigo, Guid profissionalId, string? especialidade = null, Guid? tipoDeAtendimentoId = null, Guid? convenioId = null) =>
        !Legado && ConvenioId == (convenioId == Guid.Empty ? null : convenioId) && Tipo == tipo && (CodigoDoProcedimento is null || CodigoDoProcedimento == LimparCodigo(codigo))
        && (ProfissionalId is null || ProfissionalId == profissionalId)
        && (TipoDeAtendimentoId is null || TipoDeAtendimentoId == tipoDeAtendimentoId);

    public static PrecoDoParticular Criar(TipoDeAgendamento tipo, string? codigo, Guid? profissionalId, string descricao, decimal valor, DateOnly vigenteDe,
        Autor autor, DateTimeOffset agora, string? especialidade = null, Guid? tipoDeAtendimentoId = null, Guid? convenioId = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha o tipo de atendimento.", "tipo");
        }

        var limpo = LimparCodigo(codigo);
        if (limpo is { Length: < 6 or > 10 })
        {
            throw new RegraVioladaException("O código do procedimento tem de 6 a 10 números (TUSS tem 8). Deixe em branco para valer para todo o tipo.", "codigo");
        }

        if (string.IsNullOrWhiteSpace(descricao))
        {
            throw new RegraVioladaException("Descreva o atendimento como ele sai no recibo (por exemplo, \"Consulta em consultório\").", "descricao");
        }

        if (descricao.Trim().Length > DescricaoMaxima)
        {
            throw new RegraVioladaException($"A descrição tem até {DescricaoMaxima} caracteres.", "descricao");
        }

        // Zero vale (dono, 24/11: "Cardiologia · Retorno R$ 0"): o atendimento sai sem cobrança, com o preço na tabela.
        if (valor < 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o preço (zero ou mais, duas casas).", "valor");
        }

        if (LimparEspecialidade(especialidade) is { Length: > EspecialidadeMaxima })
        {
            throw new RegraVioladaException($"A especialidade tem até {EspecialidadeMaxima} caracteres.", "especialidade");
        }

        return new PrecoDoParticular
        {
            Id = Guid.NewGuid(),
            Tipo = tipo,
            CodigoDoProcedimento = limpo,
            ProfissionalId = profissionalId == Guid.Empty ? null : profissionalId,
            Especialidade = LimparEspecialidade(especialidade),
            TipoDeAtendimentoId = tipoDeAtendimentoId == Guid.Empty ? null : tipoDeAtendimentoId,
            ConvenioId = convenioId == Guid.Empty ? null : convenioId,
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
            throw new RegraVioladaException($"Já existe preço para este atendimento desde {VigenteDe:dd/MM/yyyy}: o novo começa depois disso.", "vigenteDe");
        }

        VigenteAte = inicioDoNovo.AddDays(-1);
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }

    /// <summary>Encerra à mão (o preço deixa de valer depois do dia informado).</summary>
    public void Encerrar(DateOnly ultimoDia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (ultimoDia < VigenteDe)
        {
            throw new RegraVioladaException("O \"vale até\" vem depois do \"vale desde\".", "vigenteAte");
        }

        if (VigenteAte is { } ate && ate <= ultimoDia)
        {
            throw new RegraVioladaException($"Este preço já termina em {ate:dd/MM/yyyy}.", "vigenteAte");
        }

        VigenteAte = ultimoDia;
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }

    /// <summary>
    /// v93 (Serviços e preços): o preço trocado no MESMO dia em que começou (o erro de digitação na célula) não chega a valer: a
    /// vigência fecha antes de começar (fim na véspera do início) e ele fica no histórico como corrigido. Nada se apaga.
    /// </summary>
    public void CorrigirNoMesmoDia(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        VigenteAte = VigenteDe.AddDays(-1);
        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }

    /// <summary>v95: a limpeza tira a especialidade do preço que tem tipo de atendimento (o legado guarda a dele, como histórico).</summary>
    public void TirarEspecialidade() => Especialidade = null;

    /// <summary>A especialidade foi renomeada no cadastro: o preço passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = LimparEspecialidade(novoNome);

    internal static string? LimparEspecialidade(string? especialidade) => string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();

    internal static string? LimparCodigo(string? codigo)
    {
        var digitos = new string((codigo ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digitos.Length == 0 ? null : digitos;
    }
}

/// <summary>A tabela do particular: o preço que vale para um atendimento, num lugar só.</summary>
public static class TabelaDoParticular
{
    /// <summary>
    /// O preço vigente na data que serve para o atendimento; entre vários, o mais específico (<see cref="PrecoDoParticular.Especificidade"/>).
    /// <paramref name="especialidade"/> é a do profissional; <paramref name="tipoDeAtendimentoId"/>, o tipo de atendimento do
    /// agendamento. Sem eles, só os preços que não pedem especialidade nem tipo de atendimento servem (o comportamento de antes).
    /// Nulo: a tabela não tem preço, e a recepção não inventa um.
    /// </summary>
    public static PrecoDoParticular? PrecoPara(IEnumerable<PrecoDoParticular> precos, TipoDeAgendamento tipo, string? codigo, Guid profissionalId, DateOnly data,
        string? especialidade = null, Guid? tipoDeAtendimentoId = null, Guid? convenioId = null)
    {
        ArgumentNullException.ThrowIfNull(precos);
        return precos.Where(p => p.VigenteEm(data) && p.ServePara(tipo, codigo, profissionalId, especialidade, tipoDeAtendimentoId, convenioId))
            .OrderByDescending(p => p.Especificidade).ThenByDescending(p => p.VigenteDe).FirstOrDefault();
    }
}

/// <summary>Uma forma do pagamento como a recepção informou. <paramref name="Entregue"/>: só no dinheiro (para o troco).</summary>
public sealed record ParteInformada(FormaNoBalcao Forma, decimal Valor, decimal? Entregue = null, int? Parcelas = null, string? Autorizacao = null);

/// <summary>
/// Uma forma já conferida. <paramref name="Principal"/> é quanto abate do valor cobrado (o desconto entra na primeira forma:
/// principal = valor pago + desconto); <paramref name="Desconto"/> é o desconto que vai nesta baixa.
/// </summary>
public sealed record ParteConferida(FormaNoBalcao Forma, decimal Valor, decimal Principal, decimal Desconto, decimal? Entregue, decimal? Troco, int? Parcelas, string? Autorizacao);

/// <summary>A contagem do caixa por forma (no fechamento cego, a da recepção; ou o esperado, calculado pelo sistema).</summary>
public sealed record ContagemDoCaixa(decimal Dinheiro, decimal Pix, decimal CartaoDeDebito, decimal CartaoDeCredito)
{
    public static ContagemDoCaixa Zero { get; } = new(0, 0, 0, 0);

    public decimal Total => Dinheiro + Pix + CartaoDeDebito + CartaoDeCredito;

    public decimal De(FormaNoBalcao forma) => forma switch
    {
        FormaNoBalcao.Dinheiro => Dinheiro,
        FormaNoBalcao.Pix => Pix,
        FormaNoBalcao.CartaoDeDebito => CartaoDeDebito,
        _ => CartaoDeCredito,
    };

    /// <summary>Contado menos esperado, forma a forma (positivo: sobra; negativo: falta).</summary>
    public ContagemDoCaixa Menos(ContagemDoCaixa outra)
    {
        ArgumentNullException.ThrowIfNull(outra);
        return new(Dinheiro - outra.Dinheiro, Pix - outra.Pix, CartaoDeDebito - outra.CartaoDeDebito, CartaoDeCredito - outra.CartaoDeCredito);
    }

    public bool Zerada => Dinheiro == 0 && Pix == 0 && CartaoDeDebito == 0 && CartaoDeCredito == 0;
}

/// <summary>As regras do pagamento no balcão, sem banco: uma regra, um lugar, um teste (RegrasDoBalcaoTests).</summary>
public static class RegrasDoBalcao
{
    /// <summary>Parcelas do cartão de crédito no balcão.</summary>
    public const int MaximoDeParcelas = 12;

    /// <summary>O código de autorização da maquininha (NSU/autorização): até 20 letras e números.</summary>
    public const int AutorizacaoMaxima = 20;

    public const int MotivoMaximo = 300;

    /// <summary>
    /// Confere o pagamento: o valor cobrado, o desconto e as formas. As formas somam exatamente o total (valor − desconto); cada
    /// forma entra uma vez; troco só no dinheiro (o entregue cobre a parte em dinheiro); parcelas só no crédito (1 a 12);
    /// código de autorização só no cartão. Devolve as formas com o principal de cada baixa (o desconto vai na primeira).
    /// </summary>
    public static IReadOnlyList<ParteConferida> ConferirPagamento(decimal valor, decimal desconto, IReadOnlyList<ParteInformada> partes)
    {
        ArgumentNullException.ThrowIfNull(partes);
        if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
        {
            throw new RegraVioladaException("Informe o valor da cobrança (maior que zero, duas casas).", "valor");
        }

        if (desconto < 0 || !Dinheiro.TemDuasCasas(desconto))
        {
            throw new RegraVioladaException("O desconto é zero ou mais, com duas casas.", "desconto");
        }

        if (desconto >= valor)
        {
            throw new RegraVioladaException($"O desconto ({Dinheiro.Formatar(desconto)}) não pode chegar ao valor da cobrança ({Dinheiro.Formatar(valor)}).", "desconto");
        }

        if (partes.Count == 0)
        {
            throw new RegraVioladaException("Escolha como o paciente pagou.", "formas");
        }

        if (partes.GroupBy(p => p.Forma).Any(g => g.Count() > 1))
        {
            throw new RegraVioladaException("Cada forma entra uma vez: some os valores da mesma forma.", "formas");
        }

        var total = valor - desconto;
        var conferidas = new List<ParteConferida>(partes.Count);
        foreach (var p in partes)
        {
            if (!Enum.IsDefined(p.Forma))
            {
                throw new RegraVioladaException("Forma de pagamento desconhecida.", "formas");
            }

            if (p.Valor <= 0 || !Dinheiro.TemDuasCasas(p.Valor))
            {
                throw new RegraVioladaException($"Informe o valor em {Nome(p.Forma)} (maior que zero, duas casas).", Campo(p.Forma));
            }

            decimal? entregue = null, troco = null;
            if (p.Entregue is { } e)
            {
                if (p.Forma != FormaNoBalcao.Dinheiro)
                {
                    throw new RegraVioladaException("Valor entregue e troco só no dinheiro.", "entregue");
                }

                if (!Dinheiro.TemDuasCasas(e) || e < p.Valor)
                {
                    throw new RegraVioladaException($"O valor entregue não cobre a parte em dinheiro ({Dinheiro.Formatar(p.Valor)}).", "entregue");
                }

                entregue = e;
                troco = Troco(e, p.Valor);
            }

            int? parcelas = null;
            if (p.Forma == FormaNoBalcao.CartaoDeCredito)
            {
                parcelas = p.Parcelas ?? 1;
                if (parcelas is < 1 or > MaximoDeParcelas)
                {
                    throw new RegraVioladaException($"No crédito, de 1 a {MaximoDeParcelas} parcelas.", "parcelas");
                }
            }
            else if (p.Parcelas is > 1)
            {
                throw new RegraVioladaException("Parcelas só no cartão de crédito.", "parcelas");
            }

            string? autorizacao = null;
            if (!string.IsNullOrWhiteSpace(p.Autorizacao))
            {
                if (p.Forma is not (FormaNoBalcao.CartaoDeDebito or FormaNoBalcao.CartaoDeCredito))
                {
                    throw new RegraVioladaException("O código de autorização é do cartão (sai no comprovante da maquininha).", "autorizacao");
                }

                autorizacao = p.Autorizacao.Trim();
                if (autorizacao.Length > AutorizacaoMaxima || !autorizacao.All(char.IsAsciiLetterOrDigit))
                {
                    throw new RegraVioladaException($"O código de autorização tem até {AutorizacaoMaxima} letras e números, sem espaço.", "autorizacao");
                }
            }

            var descontoDaParte = conferidas.Count == 0 ? desconto : 0m;
            conferidas.Add(new ParteConferida(p.Forma, p.Valor, p.Valor + descontoDaParte, descontoDaParte, entregue, troco, parcelas, autorizacao));
        }

        var soma = conferidas.Sum(c => c.Valor);
        if (soma != total)
        {
            throw new RegraVioladaException(soma < total
                ? $"Falta {Dinheiro.Formatar(total - soma)} para fechar {Dinheiro.Formatar(total)}. Some mais uma forma ou aumente uma delas: o paciente paga tudo agora."
                : $"Passou {Dinheiro.Formatar(soma - total)} de {Dinheiro.Formatar(total)}. Diminua o valor de uma das formas.", "formas");
        }

        return conferidas;
    }

    /// <summary>O troco: o entregue menos a parte em dinheiro (nunca negativo).</summary>
    public static decimal Troco(decimal entregue, decimal valorEmDinheiro) => Math.Max(0m, entregue - valorEmDinheiro);

    /// <summary>A contagem cega: cada forma, zero ou mais, com duas casas.</summary>
    public static void ConferirContagem(ContagemDoCaixa contado)
    {
        ArgumentNullException.ThrowIfNull(contado);
        foreach (var forma in Enum.GetValues<FormaNoBalcao>())
        {
            var v = contado.De(forma);
            if (v < 0 || !Dinheiro.TemDuasCasas(v))
            {
                throw new RegraVioladaException($"Informe o que você contou em {Nome(forma)} (zero ou mais, duas casas).", Campo(forma));
            }
        }
    }

    public static string Nome(FormaNoBalcao forma) => forma switch
    {
        FormaNoBalcao.Dinheiro => "dinheiro",
        FormaNoBalcao.Pix => "PIX",
        FormaNoBalcao.CartaoDeDebito => "cartão de débito",
        _ => "cartão de crédito",
    };

    /// <summary>O nome do campo de cada forma no formulário (a frase de erro fica junto dele).</summary>
    public static string Campo(FormaNoBalcao forma) => forma switch
    {
        FormaNoBalcao.Dinheiro => "dinheiro",
        FormaNoBalcao.Pix => "pix",
        FormaNoBalcao.CartaoDeDebito => "debito",
        _ => "credito",
    };
}

/// <summary>Uma forma de um recebimento no balcão, ligada ao movimento que ela gerou na conta.</summary>
public sealed partial class ParteDoRecebimento
{
    private ParteDoRecebimento()
    {
    }

    internal ParteDoRecebimento(ParteConferida p, Guid movimentoId)
    {
        Forma = p.Forma;
        Valor = p.Valor;
        Entregue = p.Entregue;
        Troco = p.Troco;
        Parcelas = p.Parcelas;
        Autorizacao = p.Autorizacao;
        MovimentoId = movimentoId;
    }

    public FormaNoBalcao Forma { get; private set; }

    public decimal Valor { get; private set; }

    public decimal? Entregue { get; private set; }

    public decimal? Troco { get; private set; }

    public int? Parcelas { get; private set; }

    public string? Autorizacao { get; private set; }

    public Guid MovimentoId { get; private set; }
}

/// <summary>
/// Um recebimento feito no balcão: o que foi cobrado (da tabela ou fora dela), o desconto com o motivo, as formas e o
/// comprovante (número e código de conferência). O dinheiro não mora aqui: mora nos movimentos (um por forma), gravados no
/// mesmo salvamento da baixa do título do atendimento. Nada se apaga: o estorno é pedido pela recepção e feito pelo financeiro.
/// </summary>
public sealed partial class RecebimentoNoBalcao
{
    private readonly List<ParteDoRecebimento> _partes = [];

    private RecebimentoNoBalcao()
    {
        Referente = string.Empty;
        RecebidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Número do comprovante, sequencial na clínica.</summary>
    public long Numero { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid TituloId { get; private set; }

    /// <summary>A sessão do caixa de quem recebeu (o turno): o fechamento cego confere por ela.</summary>
    public Guid SessaoDeCaixaId { get; private set; }

    /// <summary>O que foi atendido, como sai no comprovante.</summary>
    public string Referente { get; private set; }

    /// <summary>O preço da tabela no dia; nulo quando a tabela não tinha (aí só quem pode cobrar fora da tabela recebe).</summary>
    public decimal? ValorDaTabela { get; private set; }

    /// <summary>O valor cobrado (antes do desconto).</summary>
    public decimal Valor { get; private set; }

    public decimal Desconto { get; private set; }

    /// <summary>O motivo do desconto ou do valor fora da tabela (obrigatório em qualquer dos dois).</summary>
    public string? Motivo { get; private set; }

    public bool ForaDaTabela => ValorDaTabela != Valor;

    public decimal Total => Valor - Desconto;

    public IReadOnlyList<ParteDoRecebimento> Partes => _partes;

    public DateTimeOffset RecebidoEm { get; private set; }

    public DateOnly Data { get; private set; }

    public Guid? RecebidoPorId { get; private set; }

    public string RecebidoPorNome { get; private set; }

    /// <summary>Gerada pela tela ao abrir o pagamento: o duplo clique manda a mesma chave e não lança duas vezes.</summary>
    public Guid ChaveDeIdempotencia { get; private set; }

    public DateTimeOffset? EstornoPedidoEm { get; private set; }

    public string? EstornoPedidoPorNome { get; private set; }

    public string? MotivoDoPedidoDeEstorno { get; private set; }

    public DateTimeOffset? EstornadoEm { get; private set; }

    public string? EstornadoPorNome { get; private set; }

    public string? MotivoDoEstorno { get; private set; }

    public bool Estornado => EstornadoEm is not null;

    public bool EstornoPedido => EstornoPedidoEm is not null && !Estornado;

    /// <summary>O número como sai no comprovante: ano e sequência (2026-000042).</summary>
    public string NumeroFormatado => Formatar(Data.Year, Numero);

    /// <summary>Código de conferência do comprovante (oito letras e números do identificador).</summary>
    public string Codigo => Id.ToString("N")[..8].ToUpperInvariant().Insert(4, "-");

    public static string Formatar(int ano, long numero) => $"{ano}-{numero:D6}";

    public static RecebimentoNoBalcao Registrar(long numero, Guid agendamentoId, Guid pacienteId, Guid tituloId, Guid sessaoDeCaixaId, string referente,
        decimal? valorDaTabela, decimal valor, decimal desconto, string? motivo, IReadOnlyList<(ParteConferida Parte, Guid MovimentoId)> partes,
        Guid chaveDeIdempotencia, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(partes);
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if ((desconto > 0 || valorDaTabela != valor) && limpo is null)
        {
            throw new RegraVioladaException(desconto > 0 ? "Diga o motivo do desconto: ele fica no comprovante e na trilha." : "Diga por que o valor é diferente da tabela.", "motivo");
        }

        if (limpo is { Length: > RegrasDoBalcao.MotivoMaximo })
        {
            throw new RegraVioladaException($"O motivo tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "motivo");
        }

        if (partes.Count == 0 || partes.Sum(p => p.Parte.Valor) != valor - desconto)
        {
            throw new RegraVioladaException("As formas não somam o total: confira o pagamento.", "formas");
        }

        var r = new RecebimentoNoBalcao
        {
            Id = Guid.NewGuid(),
            Numero = numero,
            AgendamentoId = agendamentoId,
            PacienteId = pacienteId,
            TituloId = tituloId,
            SessaoDeCaixaId = sessaoDeCaixaId,
            Referente = referente.Length > 300 ? referente[..300] : referente,
            ValorDaTabela = valorDaTabela,
            Valor = valor,
            Desconto = desconto,
            Motivo = desconto > 0 || valorDaTabela != valor ? limpo : null,
            RecebidoEm = agora,
            Data = hoje,
            RecebidoPorId = autor.Id,
            RecebidoPorNome = autor.Nome,
            ChaveDeIdempotencia = chaveDeIdempotencia,
        };
        r._partes.AddRange(partes.Select(p => new ParteDoRecebimento(p.Parte, p.MovimentoId)));
        return r;
    }

    /// <summary>A recepção pede o estorno (o financeiro estorna). Só quem recebeu pede, uma vez, com motivo.</summary>
    public void PedirEstorno(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Estornado)
        {
            throw new RegraVioladaException("Este recebimento já foi devolvido.", "recebimento");
        }

        if (EstornoPedidoEm is not null)
        {
            throw new RegraVioladaException($"A devolução já foi pedida por {EstornoPedidoPorNome}: o financeiro foi avisado.", "recebimento");
        }

        if (RecebidoPorId != autor.Id)
        {
            throw new RegraVioladaException($"Este recebimento é de {RecebidoPorNome}: o pedido de devolução é de quem recebeu.", "recebimento");
        }

        EstornoPedidoEm = agora;
        EstornoPedidoPorNome = autor.Nome;
        MotivoDoPedidoDeEstorno = MotivoObrigatorio(motivo, "Diga por que a devolução é precisa (cobrado em dobro, valor errado, paciente desistiu…).");
    }

    /// <summary>
    /// v117 (Q2): quem pode devolver atendeu o pedido da recepção devolvendo PARTE do comprovante: o pedido acaba (a linha deixa de
    /// dizer "Devolução pedida"). Quem pediu, quando e o motivo vão para a trilha de quem chama, antes. Sem pedido aberto: nada muda.
    /// </summary>
    public void AtenderPedidoDeEstorno()
    {
        if (!EstornoPedido) return;
        EstornoPedidoEm = null;
        EstornoPedidoPorNome = null;
        MotivoDoPedidoDeEstorno = null;
    }

    /// <summary>O financeiro estornou os movimentos (no mesmo salvamento): o recebimento fica, marcado estornado.</summary>
    public void RegistrarEstorno(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Estornado)
        {
            throw new RegraVioladaException("Este recebimento já foi devolvido.", "recebimento");
        }

        MotivoDoEstorno = MotivoObrigatorio(motivo, "Diga o motivo da devolução: ele fica na trilha.");
        EstornadoEm = agora;
        EstornadoPorNome = autor.Nome;
    }

    private static string MotivoObrigatorio(string? motivo, string frase)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException(frase, "motivo");
        }

        var limpo = motivo.Trim();
        return limpo.Length > RegrasDoBalcao.MotivoMaximo
            ? throw new RegraVioladaException($"O motivo tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "motivo")
            : limpo;
    }
}

/// <summary>
/// O caixa do balcão de um turno (a mesma chave da <see cref="SessaoDeCaixa"/>): marca que a sessão é da recepção e guarda o
/// fechamento cego, forma a forma: o que a recepção contou SEM ver o esperado e o esperado que o sistema calculou na hora. A
/// diferença vai para o financeiro conferir; a conferência guarda quem, quando e a observação.
/// </summary>
public sealed class CaixaDoBalcao
{
    private CaixaDoBalcao()
    {
        OperadorNome = string.Empty;
    }

    /// <summary>O mesmo identificador da sessão de caixa.</summary>
    public Guid Id { get; private set; }

    public Guid? OperadorId { get; private set; }

    public string OperadorNome { get; private set; }

    public DateOnly Data { get; private set; }

    public DateTimeOffset AbertoEm { get; private set; }

    public DateTimeOffset? FechadoEm { get; private set; }

    public decimal? ContadoEmDinheiro { get; private set; }

    public decimal? ContadoEmPix { get; private set; }

    public decimal? ContadoEmDebito { get; private set; }

    public decimal? ContadoEmCredito { get; private set; }

    public decimal? EsperadoEmDinheiro { get; private set; }

    public decimal? EsperadoEmPix { get; private set; }

    public decimal? EsperadoEmDebito { get; private set; }

    public decimal? EsperadoEmCredito { get; private set; }

    public DateTimeOffset? ConferidoEm { get; private set; }

    public string? ConferidoPorNome { get; private set; }

    public string? ObservacaoDaConferencia { get; private set; }

    public bool Fechado => FechadoEm is not null;

    public bool Conferido => ConferidoEm is not null;

    public ContagemDoCaixa? Contado => Fechado ? new(ContadoEmDinheiro ?? 0, ContadoEmPix ?? 0, ContadoEmDebito ?? 0, ContadoEmCredito ?? 0) : null;

    public ContagemDoCaixa? Esperado => Fechado ? new(EsperadoEmDinheiro ?? 0, EsperadoEmPix ?? 0, EsperadoEmDebito ?? 0, EsperadoEmCredito ?? 0) : null;

    /// <summary>Contado − esperado, forma a forma (nulo enquanto aberto).</summary>
    public ContagemDoCaixa? Diferenca => Fechado ? Contado!.Menos(Esperado!) : null;

    public static CaixaDoBalcao Abrir(Guid sessaoId, Autor operador, DateOnly hoje, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(operador);
        return new CaixaDoBalcao { Id = sessaoId, OperadorId = operador.Id, OperadorNome = operador.Nome, Data = hoje, AbertoEm = agora };
    }

    /// <summary>O fechamento cego: grava o contado e o esperado (que a recepção não viu). Só quem abriu fecha.</summary>
    /// <summary>Caixa simples (26/11/2026): o fechamento automático do turno antigo, sem contagem (o contado é o esperado). Idempotente.</summary>
    public bool FecharAutomaticamente(ContagemDoCaixa esperado, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(esperado);
        if (Fechado) return false;
        (ContadoEmDinheiro, ContadoEmPix, ContadoEmDebito, ContadoEmCredito) = (esperado.Dinheiro, esperado.Pix, esperado.CartaoDeDebito, esperado.CartaoDeCredito);
        (EsperadoEmDinheiro, EsperadoEmPix, EsperadoEmDebito, EsperadoEmCredito) = (esperado.Dinheiro, esperado.Pix, esperado.CartaoDeDebito, esperado.CartaoDeCredito);
        FechadoEm = agora;
        return true;
    }

    public void FecharCego(ContagemDoCaixa contado, ContagemDoCaixa esperado, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(contado);
        ArgumentNullException.ThrowIfNull(esperado);
        ArgumentNullException.ThrowIfNull(autor);
        if (Fechado)
        {
            throw new RegraVioladaException("Este caixa já está fechado.", "caixa");
        }

        if (OperadorId != autor.Id)
        {
            throw new RegraVioladaException($"Este caixa é de {OperadorNome}: cada pessoa fecha só o próprio caixa.", "caixa");
        }

        RegrasDoBalcao.ConferirContagem(contado);
        (ContadoEmDinheiro, ContadoEmPix, ContadoEmDebito, ContadoEmCredito) = (contado.Dinheiro, contado.Pix, contado.CartaoDeDebito, contado.CartaoDeCredito);
        (EsperadoEmDinheiro, EsperadoEmPix, EsperadoEmDebito, EsperadoEmCredito) = (esperado.Dinheiro, esperado.Pix, esperado.CartaoDeDebito, esperado.CartaoDeCredito);
        FechadoEm = agora;
    }

    /// <summary>O financeiro conferiu o fechamento (com uma observação, obrigatória quando há diferença).</summary>
    public void Conferir(string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Fechado)
        {
            throw new RegraVioladaException("O caixa ainda está aberto: a conferência vem depois do fechamento.", "caixa");
        }

        if (Conferido)
        {
            throw new RegraVioladaException($"Este fechamento já foi conferido por {ConferidoPorNome}.", "caixa");
        }

        var limpo = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (!Diferenca!.Zerada && limpo is null)
        {
            throw new RegraVioladaException("Há diferença: escreva o que foi apurado (falta de troco, PIX lançado em dobro…).", "observacao");
        }

        if (limpo is { Length: > RegrasDoBalcao.MotivoMaximo })
        {
            throw new RegraVioladaException($"A observação tem até {RegrasDoBalcao.MotivoMaximo} caracteres.", "observacao");
        }

        ConferidoEm = agora;
        ConferidoPorNome = autor.Nome;
        ObservacaoDaConferencia = limpo;
    }
}

/// <summary>
/// Onde o dinheiro do balcão entra, definido pelo financeiro (uma linha só): a conta do PIX, a conta dos cartões e a categoria
/// da receita do particular. O dinheiro vai para o caixa (gaveta) que a recepção abriu. Nada disso a recepção vê.
/// </summary>
public sealed class ConfiguracaoDoBalcao
{
    public static readonly Guid IdUnico = new("6d0b7c1e-8a52-4f0e-9c3d-2b1a0e9f8d7c");

    private ConfiguracaoDoBalcao()
    {
    }

    public Guid Id { get; private set; }

    public Guid? ContaDoPixId { get; private set; }

    public Guid? ContaDosCartoesId { get; private set; }

    public Guid? CategoriaDaReceitaId { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string? AlteradaPorNome { get; private set; }

    /// <summary>Avisar do pacote quando restarem estas sessões ou menos (dono, 25/11/2026); nulo: o padrão (2).</summary>
    public int? AvisoDoPacoteComSessoes { get; private set; }

    public int AvisoDoPacote => AvisoDoPacoteComSessoes ?? Dominio.Financeiro.PacoteDoPaciente.AvisoPadraoComSessoes;

    public static ConfiguracaoDoBalcao Padrao() => new() { Id = IdUnico };

    public void DefinirAvisoDoPacote(int? sessoes, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (sessoes is < 0 or > 20)
        {
            throw new Dominio.Financeiro.RegraVioladaException("Avise com 0 a 20 sessões restantes (em branco: 2).", "avisoDoPacote");
        }

        AvisoDoPacoteComSessoes = sessoes;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public void Definir(Guid? contaDoPix, Guid? contaDosCartoes, Guid? categoriaDaReceita, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ContaDoPixId = contaDoPix == Guid.Empty ? null : contaDoPix;
        ContaDosCartoesId = contaDosCartoes == Guid.Empty ? null : contaDosCartoes;
        CategoriaDaReceitaId = categoriaDaReceita == Guid.Empty ? null : categoriaDaReceita;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}
