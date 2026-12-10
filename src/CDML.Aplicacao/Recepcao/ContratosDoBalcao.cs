using CDML.Dominio.Financeiro;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

// O pagamento no balcão (docs/decisoes/pagamento-no-balcao.md). O que a RECEPÇÃO lê aqui traz só o valor DESTA cobrança e os
// recebimentos que ELA fez hoje: nenhum contrato da recepção tem saldo, esperado, diferença, total do dia ou outro dia. O que
// tem esperado e diferença (a conferência do fechamento cego) só o financeiro lê.

// ═════════════ A recepção no balcão ═════════════

/// <summary>Uma forma de pagamento no balcão e se dá para usá-la agora (o motivo, quando não dá: "o financeiro não definiu a conta do PIX").</summary>
public sealed record FormaDisponivel(FormaNoBalcao Forma, bool Disponivel, string? Motivo);

/// <summary>
/// O que a tela de receber precisa para abrir já preenchida (regra de UX 3). <paramref name="ValorDaTabela"/> é o preço que
/// vale para este atendimento; nulo quando a tabela não tem (<paramref name="SemPreco"/> diz o que fazer). <paramref name="EmAberto"/>:
/// o atendimento já tem conta a receber com saldo (o valor dela vale). <paramref name="Comprovante"/>: já foi recebido.
/// <paramref name="Impedimento"/>: por que não dá para receber agora (caixa fechado, não é particular…).
/// </summary>
public sealed record CobrancaNoBalcao(
    Guid AgendamentoId,
    string Paciente,
    string Referente,
    string Profissional,
    DateOnly Data,
    decimal? ValorDaTabela,
    string? SemPreco,
    decimal? EmAberto,
    Guid? Comprovante,
    string? Impedimento,
    bool PodeCobrarForaDaTabela,
    bool PodeDarDesconto,
    IReadOnlyList<FormaDisponivel> Formas,
    bool PixComQrCode,
    MomentoDoPagamento? Momento = null)
{
    /// <summary>O valor que a tela já traz preenchido: o saldo do que já existe ou o preço da tabela; nulo, em branco e marcado.</summary>
    public decimal? ValorSugerido => EmAberto ?? ValorDaTabela;

    /// <summary>O que se cobra, item a item ("Consulta · R$ 180,00", "Curativo · R$ 60,00"); na saída, só o extra.</summary>
    public IReadOnlyList<ItemDaCobranca> Itens { get; init; } = [];

    /// <summary>B55: o pacote que cobre ("Pacote X · sessão 3 de 10", com "resta 1" ou "vence em dd/MM" quando acaba); a tela mostra isso no lugar do valor e não cobra.</summary>
    public string? Pacote { get; init; }

    /// <summary>As sessões do pacote ainda sem horário (dono, 25/11/2026): com 2 ou mais, a confirmação oferece "Marcar as próximas sessões".</summary>
    public int? SessoesSemHorario { get; init; }

    /// <summary>D073: o caixa aberto de quem recebe é de outro dia (esqueceu de fechar). A tela avisa "Caixa de 19/11 ainda aberto".</summary>
    public DateOnly? CaixaDeOutroDia { get; init; }
}

/// <summary>Um item da cobrança do balcão: a consulta ou um procedimento acrescentado pelo médico.</summary>
public sealed record ItemDaCobranca(string Descricao, decimal Valor);

/// <summary>
/// A porta que o "finalizar como ato único" chama (Clínica CDML), sem salvar (quem finaliza salva): o particular que ainda deve
/// vira conta a receber do paciente, com origem no atendimento, e entra na régua. Nada pago: uma conta com o todo. Consulta já
/// paga e o médico acrescentou procedimento: a conta do EXTRA, com a diferença. Devolve o valor lançado; nulo, nada a lançar.
/// </summary>
/// <summary>
/// Receber na venda (achado nº 4 do UX: o pacote recebe na hora): a primeira parcela de uma conta recém-criada, pelas mesmas
/// regras do balcão (dinheiro no caixa de quem recebe; PIX e cartão nas contas que o financeiro definiu), sem salvar: quem
/// vende salva tudo junto (venda, conta e recebimento) ou nada.
/// </summary>
public interface IRecebimentoNaVenda
{
    Task<decimal> ReceberPrimeiraParcelaSemSalvarAsync(Titulo titulo, FormaNoBalcao forma, bool pixConferido, CancellationToken ct = default);
}

public interface IContaDoAtendimento
{
    Task<decimal?> LancarNaFinalizacaoSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default);
}

/// <summary>
/// O pagamento como a recepção informou. <paramref name="Valor"/> só muda (fora da tabela) com a permissão; <paramref name="Desconto"/>
/// só com a permissão de desconto, e ambos pedem <paramref name="Motivo"/>. <paramref name="PixConferido"/>: a recepção viu o PIX pago.
/// </summary>
public sealed record PagamentoNoBalcao(
    Guid AgendamentoId,
    decimal? Valor,
    decimal Desconto,
    string? Motivo,
    IReadOnlyList<ParteInformada> Formas,
    bool PixConferido,
    Guid ChaveDeIdempotencia);

/// <summary>Uma forma no comprovante.</summary>
public sealed record ParteNoComprovante(FormaNoBalcao Forma, decimal Valor, decimal? Entregue, decimal? Troco, int? Parcelas, string? Autorizacao);

/// <summary>O comprovante de pagamento (o recibo do balcão), com as formas e o desconto. CPF mascarado; dados da clínica da configuração.</summary>
public sealed record ComprovanteDoBalcao(
    Guid RecebimentoId,
    long Numero,
    string NumeroFormatado,
    string Codigo,
    string Paciente,
    string? CpfMascarado,
    DateOnly Data,
    DateTimeOffset RecebidoEm,
    string Referente,
    decimal Valor,
    decimal Desconto,
    string? MotivoDoDesconto,
    decimal Total,
    string TotalPorExtenso,
    IReadOnlyList<ParteNoComprovante> Formas,
    string RecebidoPor,
    string Clinica,
    string? Endereco,
    string? Telefone,
    string? Cnpj,
    bool Estornado)
{
    /// <summary>v106: o que as devoluções de parte já tiraram (o comprovante vale pelo <see cref="Liquido"/>).</summary>
    public IReadOnlyList<DevolucaoNoComprovante> Devolucoes { get; init; } = [];

    public decimal Devolvido => Devolucoes.Sum(d => d.Valor);

    public decimal Liquido => Total - Devolvido;

    /// <summary>O que o comprovante vale, por extenso (sem devolução, o do total).</summary>
    public string? LiquidoPorExtenso { get; init; }

    /// <summary>v118: as trocas de forma e correções da divisão, para a tela (na folha impressa não saem).</summary>
    public IReadOnlyList<CorrecaoNoComprovante> Correcoes { get; init; } = [];
}

/// <summary>Uma devolução de parte no comprovante.</summary>
public sealed record DevolucaoNoComprovante(DateOnly Data, FormaNoBalcao Forma, decimal Valor, string Motivo, string FeitaPor);

/// <summary>v106: o que ainda se pode devolver deste comprovante e em quais formas (as do recebimento primeiro).</summary>
public sealed record DevolucaoPossivel(Guid RecebimentoId, string NumeroFormatado, decimal Total, decimal JaDevolvido, decimal Resta,
    IReadOnlyList<FormaNoBalcao> FormasDoRecebimento, IReadOnlyList<FormaDisponivel> Formas);

/// <summary>v106: devolver parte do comprovante, na forma escolhida, com o motivo. A chave segura o duplo clique.</summary>
public sealed record DevolucaoParcial(Guid RecebimentoId, decimal Valor, FormaNoBalcao Forma, string? Motivo, Guid ChaveDeIdempotencia);

/// <summary>O PIX do balcão (estático, copia e cola e QR): não fala com banco nenhum; a recepção confere o pagamento.</summary>
public sealed record PixDoBalcao(decimal Valor, string CopiaECola, string QrCodeSvg);

public enum EstadoDoCaixaDoBalcao
{
    /// <summary>A pessoa não abriu o caixa hoje.</summary>
    NaoAberto = 0,
    Aberto = 1,

    /// <summary>Abriu e já fechou hoje (pode abrir outro turno).</summary>
    FechadoHoje = 2
}

/// <summary>Uma gaveta (caixa em espécie) que a recepção pode abrir. <paramref name="AbertaPor"/>: quem está com ela aberta agora.</summary>
public sealed record GavetaDoBalcao(Guid ContaId, string Nome, string? AbertaPor);

public enum SituacaoDoRecebimento
{
    Recebido = 0,
    EstornoPedido = 1,
    Estornado = 2
}

/// <summary>Um recebimento que a pessoa logada fez hoje (para conferir e reimprimir). Só o dela; nunca soma.</summary>
public sealed record RecebimentoDoTurno(Guid RecebimentoId, long Numero, string NumeroFormatado, DateTimeOffset RecebidoEm, string Paciente, string Referente,
    decimal Total, string Formas, SituacaoDoRecebimento Situacao);

/// <summary>
/// O caixa do balcão como a recepção o vê: se o caixa DELA está aberto, desde quando, as gavetas que ela pode abrir e os
/// recebimentos que ELA fez hoje. Sem saldo, sem esperado, sem total do dia, sem outros dias, sem o caixa dos outros.
/// </summary>
public sealed record TurnoNoBalcao(EstadoDoCaixaDoBalcao Estado, string? Gaveta, DateTimeOffset? AbertoEm, DateTimeOffset? FechadoEm,
    IReadOnlyList<GavetaDoBalcao> Gavetas, IReadOnlyList<RecebimentoDoTurno> Recebimentos);

// ═════════════ O financeiro confere ═════════════

/// <summary>Uma forma no fechamento cego: o esperado (do sistema) e o contado (pela recepção, às cegas).</summary>
public sealed record LinhaDoFechamentoCego(FormaNoBalcao Forma, decimal Esperado, decimal Contado)
{
    public decimal Diferenca => Contado - Esperado;
}

/// <summary>Um caixa do balcão fechado às cegas, para o financeiro conferir. A diferença em dinheiro já entrou como diferença de caixa.</summary>
public sealed record FechamentoParaConferir(Guid SessaoId, string Operador, string Gaveta, DateOnly Data, DateTimeOffset AbertoEm, DateTimeOffset FechadoEm,
    decimal ContadoNaAbertura, decimal DiferencaNaAbertura, IReadOnlyList<LinhaDoFechamentoCego> Linhas, int Recebimentos)
{
    public decimal Diferenca => Linhas.Sum(l => l.Diferenca);

    public bool Bateu => Diferenca == 0 && Linhas.All(l => l.Diferenca == 0) && DiferencaNaAbertura == 0;
}

/// <summary>Um pedido de estorno da recepção, para o financeiro decidir.</summary>
public sealed record PedidoDeEstornoNoBalcao(Guid RecebimentoId, string NumeroFormatado, string Paciente, string Referente, decimal Total, string Formas,
    DateTimeOffset RecebidoEm, string RecebidoPor, DateTimeOffset PedidoEm, string Motivo, bool TemDinheiro);

/// <summary>O que o financeiro tem a conferir do balcão: os fechamentos cegos ainda não conferidos e os pedidos de estorno.</summary>
public sealed record ConferenciaDoBalcao(IReadOnlyList<FechamentoParaConferir> Fechamentos, IReadOnlyList<PedidoDeEstornoNoBalcao> Pedidos);

/// <summary>
/// O balcão: a recepção recebe o particular, abre e fecha às cegas o próprio caixa e vê só os próprios recebimentos de hoje;
/// o financeiro confere os fechamentos e estorna (a pedido). Toda escrita grava inteira ou não grava, com a trilha.
/// </summary>
public interface IServicoDoBalcao
{
    Task<CobrancaNoBalcao?> CobrancaAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>O PIX estático do valor (o QR para mostrar ao paciente). Falha, com a frase, se a chave PIX não está configurada.</summary>
    Task<Resultado<PixDoBalcao>> PixAsync(Guid agendamentoId, decimal valor, CancellationToken ct = default);

    /// <summary>Recebe: cria (ou usa) a conta a receber do atendimento e dá a baixa, forma a forma, no mesmo salvamento, com a trilha.</summary>
    Task<Resultado<ComprovanteDoBalcao>> ReceberAsync(PagamentoNoBalcao pagamento, CancellationToken ct = default);

    /// <summary>O comprovante: a recepção abre só os que ela recebeu hoje; quem vê o financeiro, qualquer um.</summary>
    Task<ComprovanteDoBalcao?> ComprovanteAsync(Guid recebimentoId, CancellationToken ct = default);

    Task<TurnoNoBalcao> TurnoAsync(CancellationToken ct = default);

    /// <summary>Abre o caixa com o troco contado (a recepção não vê o esperado; a diferença vai à conferência).</summary>
    Task<Resultado<Guid>> AbrirCaixaAsync(Guid? gavetaId, decimal contado, CancellationToken ct = default);

    /// <summary>Fecha às cegas: a recepção informa o que contou em cada forma. Devolve só "fechado" (nunca o esperado).</summary>
    Task<Resultado> FecharCaixaAsync(ContagemDoCaixa contado, CancellationToken ct = default);

    Task<Resultado> PedirEstornoAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default);

    // O financeiro.
    Task<ConferenciaDoBalcao> ConferenciaAsync(CancellationToken ct = default);

    Task<Resultado> ConferirFechamentoAsync(Guid sessaoId, string? observacao, CancellationToken ct = default);

    /// <summary>Estorna o recebimento inteiro (todas as formas), no mesmo salvamento, com o motivo. A conta a receber volta a ficar em aberto.</summary>
    Task<Resultado> EstornarAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default);

    /// <summary>v106: quanto ainda se pode devolver do comprovante; nulo quando não existe.</summary>
    Task<DevolucaoPossivel?> DevolucaoPossivelAsync(Guid recebimentoId, CancellationToken ct = default);

    /// <summary>
    /// v106: devolve PARTE do comprovante na forma escolhida (dinheiro sai da gaveta do dia). A baixa e o valor da conta do atendimento
    /// descem juntos; o comprovante vale pelo resto. Devolve o que sobra.
    /// </summary>
    Task<Resultado<decimal>> DevolverParteAsync(DevolucaoParcial d, CancellationToken ct = default);

    /// <summary>
    /// v118 (A9): desfaz uma devolução de parte (Financeiro.DevolverAoPaciente, motivo obrigatório): entra hoje o lançamento
    /// contrário e o comprovante e a conta voltam ao que eram. Devolve quanto o comprovante vale. Campo de erro: "motivo".
    /// </summary>
    Task<Resultado<decimal>> DesfazerDevolucaoAsync(Guid devolucaoId, string? motivo, CancellationToken ct = default);

    /// <summary>
    /// v112: troca a forma de pagamento de um recebimento sem devolver nem receber de novo (Financeiro.Estornar, motivo obrigatório).
    /// O lançamento passa para a conta da forma nova; comprovante, valor e conta do atendimento ficam. Com trilha.
    /// </summary>
    Task<Resultado> TrocarFormaAsync(TrocaDeForma t, CancellationToken ct = default);

    /// <summary>v118: a divisão atual do comprovante, para corrigir; nulo quando não existe.</summary>
    Task<DivisaoDoRecebimento?> DivisaoAsync(Guid recebimentoId, CancellationToken ct = default);

    /// <summary>v118: diz quanto foi em cada forma; o total não muda.</summary>
    Task<Resultado> CorrigirDivisaoAsync(DivisaoCorrigida pedido, CancellationToken ct = default);
}

// ═════════════ A tabela do particular (financeiro) ═════════════

public sealed record PrecoNaTabela(Guid PrecoId, TipoDeAgendamento Tipo, string? CodigoDoProcedimento, Guid? ProfissionalId, string? Profissional,
    string Descricao, decimal Valor, DateOnly VigenteDe, DateOnly? VigenteAte, bool Vigente, string CriadoPor, string? Especialidade = null,
    Guid? TipoDeAtendimentoId = null, string? TipoDeAtendimento = null, string? Tabela = null);

/// <param name="Especialidade">O nome do cadastro de especialidades (o do profissional); nulo: todas.</param>
/// <param name="TipoDeAtendimentoId">O tipo de atendimento da agenda (a "modalidade"); nulo: todos.</param>
/// <param name="ConvenioId">v91: o convênio (<c>ConvenioDeFaturamento</c>) do preço por especialidade, exame ou sessão; nulo: particular.</param>
public sealed record NovoPrecoDoParticular(TipoDeAgendamento Tipo, string? CodigoDoProcedimento, Guid? ProfissionalId, string Descricao, decimal Valor, DateOnly VigenteDe,
    string? Especialidade = null, Guid? TipoDeAtendimentoId = null, Guid? ConvenioId = null);

/// <summary>As contas do balcão (onde entram o PIX e o cartão) e a categoria da receita; as opções vêm do cadastro do financeiro.</summary>
public sealed record ContasDoBalcao(Guid? ContaDoPixId, Guid? ContaDosCartoesId, Guid? CategoriaDaReceitaId, IReadOnlyList<OpcaoDeLista> Contas,
    IReadOnlyList<OpcaoDeLista> Categorias, IReadOnlyList<OpcaoDeLista> Gavetas, bool PixConfigurado, string? AlteradaPor, DateTimeOffset? AlteradaEm,
    int? AvisoDoPacoteComSessoes = null);

/// <param name="Especialidades">As especialidades do cadastro (ativas), para o "Novo preço".</param>
/// <param name="TiposDeAtendimento">Os tipos de atendimento da agenda (ativos), para o "Novo preço".</param>
public sealed record TabelaDoParticularNaTela(IReadOnlyList<PrecoNaTabela> Precos, IReadOnlyList<OpcaoDeLista> Profissionais, ContasDoBalcao Contas,
    IReadOnlyList<string>? Especialidades = null, IReadOnlyList<OpcaoDeLista>? TiposDeAtendimento = null)
{
    public IReadOnlyList<string> Especialidades { get; init; } = Especialidades ?? [];

    public IReadOnlyList<OpcaoDeLista> TiposDeAtendimento { get; init; } = TiposDeAtendimento ?? [];

    /// <summary>
    /// v90 (dono): os exames do cadastro (Especialidades e exames: tipo de atendimento de natureza Exame, ativo, feito na clínica — a
    /// mesma lista que o Agendar oferece para exame). No "Novo preço" com o tipo Exame, o 2º campo escolhe daqui, e o preço fica ligado ao exame.
    /// </summary>
    public IReadOnlyList<OpcaoDeLista> Exames { get; init; } = [];

    /// <summary>v91 (dono): o cadastro "Procedimentos e sessões" (tipo de atendimento de natureza Sessão, ativo), para o tipo Sessão.</summary>
    public IReadOnlyList<OpcaoDeLista> Sessoes { get; init; } = [];

    /// <summary>v91: os convênios ativos, para escolher de quem é a tabela (o particular ou um convênio com preço por especialidade).</summary>
    public IReadOnlyList<OpcaoDeLista> Convenios { get; init; } = [];

    /// <summary>v91: a tabela lida — nulo é a do particular; com valor, a do convênio (só os preços dele).</summary>
    public Guid? ConvenioId { get; init; }
}

public interface IServicoDaTabelaDoParticular
{
    Task<TabelaDoParticularNaTela> LerAsync(CancellationToken ct = default);

    /// <summary>v91: a tabela de um convênio (preço por especialidade, exame ou sessão); nulo: a do particular.</summary>
    Task<TabelaDoParticularNaTela> LerAsync(Guid? convenioId, CancellationToken ct = default);

    /// <summary>Preço novo; o vigente da mesma chave fecha no dia anterior. Começar antes do vigente é recusado.</summary>
    Task<Resultado<Guid>> IncluirPrecoAsync(NovoPrecoDoParticular preco, CancellationToken ct = default);

    Task<Resultado> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default);

    Task<Resultado> DefinirContasAsync(Guid? contaDoPix, Guid? contaDosCartoes, Guid? categoriaDaReceita, CancellationToken ct = default);

    /// <summary>
    /// Com quantas sessões restantes o pacote do paciente começa a avisar (na chegada, no cartão da agenda e no sino).
    /// Nulo volta ao padrão (2). Campo de erro: "avisoDoPacote".
    /// </summary>
    Task<Resultado> DefinirAvisoDoPacoteAsync(int? sessoes, CancellationToken ct = default);
}

/// <summary>
/// A porta da trava "Chamar/Iniciar só com pagamento" (rodada v13): quanto falta receber para o atendimento começar, sem permissão
/// do balcão (quem chama é o médico, a enfermagem ou a recepção) e sem salvar. Nulo: nada a receber (convênio, já pago, sessão de
/// pacote pago, retorno no prazo, sem preço na tabela, outro dia). Implementada pelo Financeiro (o balcão); a trava é da Clínica.
/// </summary>
public interface IPagamentoDoAtendimento
{
    Task<decimal?> FaltaReceberParaEntrarAsync(Guid agendamentoId, CancellationToken ct = default);
}
