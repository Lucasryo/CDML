using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

// ═════════════ Títulos (contas a receber e a pagar) ═════════════

/// <summary>Uma parcela como a tela mostrou (valor e vencimento combinados; o sistema ajusta para dia útil).</summary>
public sealed record ParcelaInformada(decimal Valor, DateOnly Vencimento);

/// <summary>Formulário "Lançar conta a pagar/receber".</summary>
/// <param name="ChaveDeIdempotencia">Gerada pela tela ao abrir o formulário: o duplo clique não lança duas vezes.</param>
public sealed record NovoTitulo(
    NaturezaDoTitulo Natureza,
    Guid ContraparteId,
    string Descricao,
    string? Documento,
    Guid CategoriaId,
    DateOnly Competencia,
    IReadOnlyList<ParcelaInformada> Parcelas,
    IReadOnlyList<ParteDoRateio>? Rateio = null,
    decimal MultaPercentual = 0,
    decimal JurosAoMesPercentual = 0,
    string? LinhaDigitavel = null,
    string? Observacao = null,
    Guid? ChaveDeIdempotencia = null);

/// <summary>Alterar o que não é dinheiro: descrição, documento, categoria, rateio, observação.</summary>
public sealed record AlteracaoDeTitulo(string Descricao, string? Documento, Guid CategoriaId, IReadOnlyList<ParteDoRateio>? Rateio, string? Observacao);

public sealed record ParcelaSimulada(int Numero, DateOnly VencimentoCombinado, DateOnly Vencimento, decimal Valor, bool AjustadaParaDiaUtil);

/// <summary>Prévia das parcelas para o formulário: soma, diferença de arredondamento e onde ela foi parar.</summary>
public sealed record SimulacaoDeParcelas(IReadOnlyList<ParcelaSimulada> Parcelas, decimal Soma, decimal DiferencaDeArredondamento, string? Aviso);

/// <summary>Leitura de boleto para preencher o formulário (banco, valor, vencimento). A pessoa confere antes de lançar.</summary>
public sealed record LeituraDeBoleto(
    TipoDeBoleto Tipo,
    string LinhaDigitavel,
    string? CodigoDoBanco,
    string? NomeDoBanco,
    decimal? Valor,
    DateOnly? Vencimento,
    string? Segmento,
    string? Observacao);

public interface IServicoDeTitulos
{
    /// <summary>Lança o título com as parcelas (vencimento em dia não útil vai para o próximo dia útil). Devolve o Id do título.</summary>
    Task<Resultado<Guid>> LancarAsync(NovoTitulo titulo, CancellationToken ct = default);

    /// <summary>Divide o total em parcelas mensais (centavos de sobra na primeira) e ajusta cada vencimento para dia útil.</summary>
    SimulacaoDeParcelas SimularParcelas(decimal total, int quantidade, DateOnly primeiroVencimento, int intervaloEmMeses = 1);

    /// <summary>Lê linha digitável de boleto (47) ou de conta de consumo (48), conferindo os dígitos.</summary>
    Resultado<LeituraDeBoleto> LerBoleto(string linhaDigitavel);

    Task<Resultado> AlterarAsync(Guid tituloId, AlteracaoDeTitulo alteracao, CancellationToken ct = default);

    /// <summary>Muda o vencimento de uma parcela em aberto (ajustado para dia útil), com motivo na trilha.</summary>
    Task<Resultado> AlterarVencimentoAsync(Guid parcelaId, DateOnly novoVencimento, string motivo, CancellationToken ct = default);

    /// <summary>Cancela o título (só sem pagamento vivo; competência em mês aberto), com motivo.</summary>
    Task<Resultado> CancelarAsync(Guid tituloId, string motivo, CancellationToken ct = default);
}

// ═════════════ Movimentos (baixa, estorno, transferência, tarifa) ═════════════

/// <summary>Formulário "Registrar pagamento/recebimento". <paramref name="Valor"/> é quanto abate da parcela; juros, multa e desconto à parte.</summary>
public sealed record BaixaInformada(
    Guid ParcelaId,
    Guid ContaFinanceiraId,
    DateOnly Data,
    decimal Valor,
    decimal Juros = 0,
    decimal Multa = 0,
    decimal Desconto = 0,
    Guid? FormaDePagamentoId = null,
    DateOnly? NovoVencimentoDoSaldo = null,
    string? Observacao = null,
    Guid? ChaveDeIdempotencia = null);

/// <summary>O que o sistema já sabe para o formulário de baixa: saldo, encargos sugeridos, conta e forma sugeridas.</summary>
public sealed record SugestaoDeBaixa(
    Guid ParcelaId,
    Guid TituloId,
    NaturezaDoTitulo Natureza,
    string Contraparte,
    string Descricao,
    int NumeroDaParcela,
    int TotalDeParcelas,
    DateOnly Vencimento,
    decimal ValorDaParcela,
    decimal Saldo,
    DateOnly Data,
    decimal MultaSugerida,
    decimal JurosSugeridos,
    int DiasDeAtraso,
    SituacaoDaAprovacao Aprovacao,
    Guid? ContaSugeridaId,
    IReadOnlyList<OpcaoDeLista> Contas,
    IReadOnlyList<OpcaoDeLista> Formas);

public sealed record TransferenciaInformada(Guid OrigemId, Guid DestinoId, DateOnly Data, decimal Valor, string? Descricao = null, Guid? ChaveDeIdempotencia = null);

public sealed record TarifaInformada(Guid ContaFinanceiraId, DateOnly Data, decimal Valor, string? Descricao = null, Guid? ChaveDeIdempotencia = null);

/// <summary>Receita ou despesa que já nasce paga (título de uma parcela + baixa no mesmo salvamento).</summary>
public sealed record LancamentoAVista(
    NaturezaDoTitulo Natureza,
    Guid ContraparteId,
    string Descricao,
    Guid CategoriaId,
    Guid ContaFinanceiraId,
    DateOnly Data,
    decimal Valor,
    Guid? FormaDePagamentoId = null,
    string? Documento = null,
    IReadOnlyList<ParteDoRateio>? Rateio = null,
    Guid? ChaveDeIdempotencia = null);

public interface IServicoDeMovimentos
{
    /// <summary>Baixa total ou parcial. Devolve o Id do movimento. Em caixa físico, exige o caixa do operador aberto.</summary>
    Task<Resultado<Guid>> RegistrarBaixaAsync(BaixaInformada baixa, CancellationToken ct = default);

    Task<Resultado<SugestaoDeBaixa>> SugerirBaixaAsync(Guid parcelaId, DateOnly? data = null, CancellationToken ct = default);

    /// <summary>Estorno por movimento inverso, ligado ao original, com motivo. Data padrão: hoje (precisa estar em mês aberto).</summary>
    Task<Resultado<Guid>> EstornarAsync(Guid movimentoId, string motivo, DateOnly? data = null, CancellationToken ct = default);

    Task<Resultado<Guid>> TransferirAsync(TransferenciaInformada transferencia, CancellationToken ct = default);

    Task<Resultado<Guid>> LancarTarifaAsync(TarifaInformada tarifa, CancellationToken ct = default);

    /// <summary>Devolve o Id do movimento.</summary>
    Task<Resultado<Guid>> LancarAVistaAsync(LancamentoAVista lancamento, CancellationToken ct = default);
}

// ═════════════ Caixa por operador ═════════════

public sealed record MovimentoDoCaixa(Guid Id, DateTimeOffset RegistradoEm, string Descricao, TipoDeMovimento Tipo, decimal Valor, bool Estornado);

/// <summary>O caixa do operador: aberto ou o último fechado.</summary>
public sealed record SituacaoDoCaixa(
    Guid SessaoId,
    Guid ContaFinanceiraId,
    string Conta,
    string Operador,
    bool Aberto,
    DateTimeOffset AbertoEm,
    decimal ContadoNaAbertura,
    decimal Entradas,
    decimal Saidas,
    decimal SaldoEsperado,
    DateTimeOffset? FechadoEm,
    decimal? ContadoNoFechamento,
    decimal? Diferenca,
    string? Justificativa,
    IReadOnlyList<MovimentoDoCaixa> Movimentos);

public sealed record ItemDeSessaoDeCaixa(Guid SessaoId, string Conta, string Operador, DateTimeOffset AbertaEm, DateTimeOffset? FechadaEm, decimal? Diferenca, string? Justificativa, bool Reaberta);

public interface IServicoDeCaixa
{
    /// <summary>Abre o caixa do operador na conta de caixa físico, com a contagem (diferença do saldo exige justificativa).</summary>
    Task<Resultado<Guid>> AbrirAsync(Guid contaFinanceiraId, decimal contado, string? justificativa = null, CancellationToken ct = default);

    /// <summary>Suprimento: dinheiro de outra conta entra no caixa aberto do operador.</summary>
    Task<Resultado<Guid>> RegistrarSuprimentoAsync(Guid contaDeOrigemId, decimal valor, string? descricao = null, Guid? chaveDeIdempotencia = null, CancellationToken ct = default);

    /// <summary>Sangria: dinheiro sai do caixa aberto do operador para outra conta (banco, cofre).</summary>
    Task<Resultado<Guid>> RegistrarSangriaAsync(Guid contaDeDestinoId, decimal valor, string? descricao = null, Guid? chaveDeIdempotencia = null, CancellationToken ct = default);

    /// <summary>Fecha com a contagem; diferença vira movimento de diferença de caixa, com justificativa.</summary>
    Task<Resultado<SituacaoDoCaixa>> FecharAsync(decimal contado, string? justificativa = null, CancellationToken ct = default);

    Task<Resultado> ReabrirAsync(Guid sessaoId, string motivo, CancellationToken ct = default);

    /// <summary>O caixa aberto do usuário atual; nulo se não houver.</summary>
    Task<SituacaoDoCaixa?> ObterMeuCaixaAsync(CancellationToken ct = default);

    Task<SituacaoDoCaixa?> ObterSessaoAsync(Guid sessaoId, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeSessaoDeCaixa>> ListarSessoesAsync(DateOnly inicio, DateOnly fim, Guid? contaFinanceiraId = null, CancellationToken ct = default);
}

// ═════════════ Fechamento de mês ═════════════

/// <param name="Reabertura">A última reabertura do mês, quando ele está aberto de novo (G16: quem, quando e por quê, na tela).</param>
public sealed record SituacaoDoMes(int Ano, int Mes, string Nome, bool Fechado, DateTimeOffset? FechadoEm, string? FechadoPor, IReadOnlyList<string> Historico,
    ReaberturaDoMes? Reabertura = null);

/// <summary>Quem reabriu o mês, quando e com que motivo.</summary>
public sealed record ReaberturaDoMes(string Por, DateTimeOffset Em, string Motivo);

/// <summary>O que conferir antes de fechar: avisos não impedem; impedimentos, sim.</summary>
public sealed record ConferenciaDoFechamento(int Ano, int Mes, IReadOnlyList<string> Impedimentos, IReadOnlyList<string> Avisos)
{
    public bool PodeFechar => Impedimentos.Count == 0;
}

public interface IServicoDeFechamentoDeMes
{
    Task<ConferenciaDoFechamento> ConferirAsync(int ano, int mes, CancellationToken ct = default);

    Task<Resultado> FecharAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>Só o gestor (permissão ReabrirMes), com motivo.</summary>
    Task<Resultado> ReabrirAsync(int ano, int mes, string motivo, CancellationToken ct = default);

    /// <summary>Os últimos <paramref name="meses"/> meses, do mais recente ao mais antigo.</summary>
    Task<IReadOnlyList<SituacaoDoMes>> ListarAsync(int meses = 12, CancellationToken ct = default);
}

// ═════════════ Recorrências ═════════════

/// <param name="IntervaloEmMeses">1 mensal, 2 bimestral, 3 trimestral, 6 semestral, 12 anual.</param>
public sealed record NovaRecorrencia(
    NaturezaDoTitulo Natureza,
    Guid ContraparteId,
    string Descricao,
    Guid CategoriaId,
    decimal Valor,
    int DiaDoVencimento,
    int IntervaloEmMeses,
    DateOnly PrimeiraCompetencia,
    DateOnly? UltimaCompetencia = null,
    IReadOnlyList<ParteDoRateio>? Rateio = null);

/// <summary>Vale de <paramref name="APartirDe"/> (mês atual ou futuro) em diante; o que já foi pago não muda.</summary>
public sealed record AlteracaoDeRecorrencia(string Descricao, Guid CategoriaId, decimal Valor, int DiaDoVencimento, DateOnly APartirDe, IReadOnlyList<ParteDoRateio>? Rateio = null);

public sealed record ItemDeRecorrencia(
    Guid Id,
    NaturezaDoTitulo Natureza,
    string Contraparte,
    string Descricao,
    string Categoria,
    decimal Valor,
    int DiaDoVencimento,
    int IntervaloEmMeses,
    DateOnly Inicio,
    DateOnly? Fim,
    bool Ativa,
    DateOnly? ProximoVencimento,
    int TitulosGerados,
    bool Pausada = false,
    DateOnly? PausadaDesde = null);

public interface IServicoDeRecorrencias
{
    /// <summary>Cria e já gera os títulos até o horizonte configurado.</summary>
    Task<Resultado<Guid>> CriarAsync(NovaRecorrencia recorrencia, CancellationToken ct = default);

    /// <summary>Altera daqui para a frente; devolve quantos títulos futuros (ainda sem pagamento) foram atualizados.</summary>
    Task<Resultado<int>> AlterarAsync(Guid id, AlteracaoDeRecorrencia alteracao, CancellationToken ct = default);

    Task<Resultado> EncerrarAsync(Guid id, DateOnly ultimaCompetencia, CancellationToken ct = default);

    /// <summary>Gera o que falta até <paramref name="ate"/> (padrão: hoje + horizonte). Idempotente: devolve quantos criou.</summary>
    Task<Resultado<int>> GerarPendentesAsync(DateOnly? ate = null, CancellationToken ct = default);

    /// <summary>
    /// Pausa a partir de <paramref name="aPartirDe"/> (padrão: mês atual). Contas já geradas dessa
    /// competência em diante e ainda sem pagamento são canceladas ("Recorrência pausada"). Devolve quantas.
    /// </summary>
    Task<Resultado<int>> PausarAsync(Guid id, DateOnly? aPartirDe = null, CancellationToken ct = default);

    /// <summary>Volta a gerar a partir de <paramref name="aPartirDe"/> (padrão: mês atual); os meses da pausa não são gerados. Devolve quantas contas gerou.</summary>
    Task<Resultado<int>> ReativarAsync(Guid id, DateOnly? aPartirDe = null, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeRecorrencia>> ListarAsync(NaturezaDoTitulo? natureza = null, CancellationToken ct = default);
}

// ═════════════ Aprovação por alçada ═════════════

public sealed record LinhaDeAprovacao(
    Guid ParcelaId,
    Guid TituloId,
    string Credor,
    string Descricao,
    string Categoria,
    int NumeroDaParcela,
    int TotalDeParcelas,
    DateOnly Vencimento,
    decimal Valor,
    SituacaoDaAprovacao Situacao,
    string LancadoPor,
    DateTimeOffset LancadoEm,
    string? MotivoDaRecusa);

public interface IServicoDeAprovacoes
{
    /// <summary>Contas a pagar acima do limite esperando o gestor (e as recusadas, para quem lançou ver).</summary>
    Task<IReadOnlyList<LinhaDeAprovacao>> ListarAsync(bool incluirRecusadas = false, CancellationToken ct = default);

    Task<Resultado> AprovarAsync(Guid parcelaId, CancellationToken ct = default);

    Task<Resultado> RecusarAsync(Guid parcelaId, string motivo, CancellationToken ct = default);
}

// ═════════════ Anexos ═════════════

public sealed record ItemDeAnexo(Guid Id, string NomeOriginal, string TipoDeConteudo, long Tamanho, DateTimeOffset AnexadoEm, string AnexadoPor);

public sealed record ConteudoDeAnexo(string NomeOriginal, string TipoDeConteudo, Stream Conteudo);

public interface IServicoDeAnexos
{
    /// <summary>Guarda o comprovante e liga ao título ou movimento. O mesmo arquivo no mesmo lançamento não duplica.</summary>
    Task<Resultado<Guid>> AnexarAsync(DonoDoAnexo dono, Guid donoId, Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeAnexo>> ListarAsync(DonoDoAnexo dono, Guid donoId, CancellationToken ct = default);

    Task<ConteudoDeAnexo?> AbrirAsync(Guid anexoId, CancellationToken ct = default);
}

// ═════════════ Conciliação ═════════════

public enum DestinoDaLinhaNaPrevia
{
    Entra = 1,
    JaImportada = 2,
    Recusada = 3
}

public sealed record LinhaDaPrevia(int Numero, DateOnly? Data, string Descricao, decimal Valor, DestinoDaLinhaNaPrevia Destino, string? Motivo);

/// <summary>Prévia antes de gravar: o arquivo já está guardado (sem alteração) e a tela confirma com <see cref="ChaveDoArquivo"/>.</summary>
public sealed record PreviaDaImportacao(
    Guid ContaFinanceiraId,
    string ChaveDoArquivo,
    string NomeDoArquivo,
    DateOnly? Inicio,
    DateOnly? Fim,
    decimal? SaldoFinal,
    int Novas,
    int JaImportadas,
    int Recusadas,
    IReadOnlyList<LinhaDaPrevia> Linhas);

public sealed record ResumoDaImportacao(Guid ExtratoId, int Novas, int JaImportadas, int Recusadas, int ComSugestao);

public enum FiltroDaConciliacao
{
    AResolver = 1,
    Sugeridas = 2,
    SemPar = 3,
    Conciliadas = 4,
    Todas = 5
}

public sealed record LancamentoParaConciliar(Guid MovimentoId, DateOnly Data, decimal Valor, string Descricao, string? Contraparte);

public sealed record SugestaoNaLinha(LancamentoParaConciliar Lancamento, int Pontos, string Motivo);

/// <summary>Sugestão vinda de regra aprendida: categoria e contraparte para "lançar a partir da linha".</summary>
public sealed record ClassificacaoSugerida(Guid RegraId, Guid? CategoriaId, string? Categoria, Guid? ContraparteId, string? Contraparte, int VezesUsada);

public sealed record LinhaDaConciliacao(
    Guid LinhaId,
    DateOnly Data,
    string Descricao,
    decimal Valor,
    string? Documento,
    SituacaoDaLinhaDoExtrato Situacao,
    IReadOnlyList<LancamentoParaConciliar> Conciliados,
    SugestaoNaLinha? MelhorSugestao,
    int OutrasSugestoes,
    ClassificacaoSugerida? Classificacao,
    string? ResolvidaPor,
    DateTimeOffset? ResolvidaEm,
    string? MotivoIgnorada,
    IReadOnlyList<ContaAbertaDaLinha>? ContasAbertas = null,
    LancadoPelaLinha? Lancado = null);

/// <summary>Conta em aberto do mesmo valor e data da linha: paga-se (ou recebe-se) por ela, em vez de lançar outra.</summary>
public sealed record ContaAbertaDaLinha(Guid ParcelaId, string Descricao, string? Contraparte, DateOnly Vencimento);

public enum OQueALinhaCriou
{
    Lancamento = 1,
    BaixaDeConta = 2,
    Tarifa = 3,
    Transferencia = 4
}

/// <summary>O que a própria conferência gravou a partir da linha (e que o desfazer pode estornar junto).</summary>
public sealed record LancadoPelaLinha(OQueALinhaCriou Criou, string Descricao);

public sealed record VisaoDaConciliacao(
    Guid ContaFinanceiraId,
    string Conta,
    DateOnly? ExtratoInicio,
    DateOnly? ExtratoFim,
    DateTimeOffset? ImportadoEm,
    int TotalDeLinhas,
    int Conciliadas,
    int Sugeridas,
    int SemPar,
    int Ignoradas,
    decimal? SaldoNoExtrato,
    decimal SaldoPeloSistema,
    decimal? DiferencaAExplicar,
    IReadOnlyList<LinhaDaConciliacao> Linhas,
    IReadOnlyList<LancamentoParaConciliar> SoNoSistema,
    decimal TotalSoNoSistema);

public enum ComoLancarALinha
{
    /// <summary>Receita ou despesa que já nasce paga (título + baixa), com contraparte e categoria.</summary>
    AVista = 1,

    /// <summary>Baixa (total ou parcial) de uma parcela em aberto pelo valor da linha.</summary>
    BaixarParcela = 2,

    /// <summary>Tarifa do banco (só saída).</summary>
    Tarifa = 3,

    /// <summary>Transferência com outra conta da clínica.</summary>
    Transferencia = 4
}

/// <summary>
/// "Lançar a partir da linha": cria o lançamento com data e valor da linha e já concilia.
/// À vista: <see cref="CategoriaId"/> é obrigatória; <see cref="ContraparteId"/> é opcional (sem ela,
/// o lançamento vai para o cadastro "Sem identificação (extrato)", para alguém completar depois).
/// </summary>
/// <param name="Aprender">Guarda a classificação como regra para linhas parecidas.</param>
public sealed record LancamentoDaLinha(
    Guid LinhaId,
    ComoLancarALinha Como,
    Guid? ContraparteId = null,
    Guid? CategoriaId = null,
    string? Descricao = null,
    Guid? ParcelaId = null,
    Guid? OutraContaId = null,
    Guid? FormaDePagamentoId = null,
    bool Aprender = true);

public sealed record ItemDeRegraAprendida(Guid Id, string Padrao, string Sentido, string? Categoria, string? Contraparte, int VezesUsada, DateTimeOffset UltimoUsoEm, bool Ativa);

public interface IServicoDeConciliacao
{
    /// <summary>Lê o arquivo (pelo importador), guarda o original e devolve a prévia linha a linha. Não grava linhas.</summary>
    Task<Resultado<PreviaDaImportacao>> LerExtratoAsync(Guid contaFinanceiraId, Stream arquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento = null, CancellationToken ct = default);

    /// <summary>Grava as linhas novas da prévia confirmada (as já importadas são ignoradas pela chave do banco).</summary>
    Task<Resultado<ResumoDaImportacao>> ConfirmarImportacaoAsync(Guid contaFinanceiraId, string chaveDoArquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento = null, CancellationToken ct = default);

    Task<VisaoDaConciliacao?> ObterAsync(Guid contaFinanceiraId, FiltroDaConciliacao filtro = FiltroDaConciliacao.AResolver, string? busca = null, CancellationToken ct = default);

    /// <summary>Casa a linha com um ou mais lançamentos (a soma tem de dar o valor da linha).</summary>
    Task<Resultado> ConfirmarParAsync(Guid linhaId, IReadOnlyList<Guid> movimentoIds, CancellationToken ct = default);

    /// <summary>
    /// "Confirmar e lembrar": casa como <see cref="ConfirmarParAsync"/> e guarda a regra (categoria e
    /// contraparte dos lançamentos casados) para sugerir em linhas parecidas.
    /// </summary>
    Task<Resultado> ConfirmarParELembrarAsync(Guid linhaId, IReadOnlyList<Guid> movimentoIds, CancellationToken ct = default);

    /// <summary>"Confirmar as N sugeridas": confirma a melhor sugestão de cada linha que tem uma só sugestão forte.</summary>
    Task<Resultado<int>> ConfirmarSugeridasAsync(Guid contaFinanceiraId, CancellationToken ct = default);

    Task<Resultado> DesfazerAsync(Guid linhaId, CancellationToken ct = default);

    /// <summary>
    /// Desfaz de uma vez o que foi lançado pela linha: solta o par, estorna o movimento e, se a conta nasceu
    /// ali, cancela a conta. Conta que já existia volta a ficar em aberto. Grava tudo ou nada.
    /// </summary>
    Task<Resultado> DesfazerOLancamentoAsync(Guid linhaId, string motivo, CancellationToken ct = default);

    Task<Resultado> IgnorarAsync(Guid linhaId, string motivo, CancellationToken ct = default);

    /// <summary>Devolve o Id do movimento criado (já conciliado com a linha).</summary>
    Task<Resultado<Guid>> LancarAPartirDaLinhaAsync(LancamentoDaLinha lancamento, CancellationToken ct = default);

    /// <summary>"Procurar lançamento": movimentos não conciliados da conta, por texto ou valor, perto da data da linha.</summary>
    Task<IReadOnlyList<LancamentoParaConciliar>> ProcurarAsync(Guid linhaId, string? texto = null, CancellationToken ct = default);

    Task<IReadOnlyList<ItemDeRegraAprendida>> ListarRegrasAsync(Guid contaFinanceiraId, CancellationToken ct = default);

    Task<Resultado> DesativarRegraAsync(Guid regraId, CancellationToken ct = default);
}

// ═════════════ Recibo e PIX ═════════════

/// <summary>
/// Os dados do recibo, prontos para a tela imprimir. <see cref="SemEfeito"/>: o recebimento foi estornado depois.
/// <see cref="ValorDoTitulo"/> e <see cref="RecebidoAntes"/> são da parcela recebida (valor e o que já tinha entrado antes deste recibo).
/// </summary>
public sealed record DadosDoRecibo(
    long Numero,
    DateOnly DataDoPagamento,
    decimal Valor,
    string ValorPorExtenso,
    string Pagador,
    string? DocumentoDoPagador,
    string Referente,
    string? FormaDePagamento,
    string? Recebedor,
    string? DocumentoDoRecebedor,
    string? EnderecoDoRecebedor,
    DateTimeOffset EmitidoEm,
    string EmitidoPor,
    bool SemEfeito,
    decimal SaldoRestanteDoTitulo,
    PixGerado? PixDoSaldo,
    decimal ValorDoTitulo,
    decimal RecebidoAntes,
    string? Identificacao = null,
    string? CodigoDeConferencia = null,
    string? Beneficiario = null,
    string? DocumentoDoBeneficiario = null,
    bool Cancelado = false,
    string? MotivoDoCancelamento = null,
    string? CanceladoPor = null);

/// <summary>PIX copia e cola da clínica para cobrar o saldo de uma parcela.</summary>
public sealed record CobrancaPixDaParcela(Guid ParcelaId, decimal Valor, string Identificador, PixGerado Pix);

public interface IServicoDeRecibos
{
    /// <summary>Emite (ou devolve o já emitido) o recibo de um recebimento, com número sequencial.</summary>
    Task<Resultado<DadosDoRecibo>> EmitirAsync(Guid movimentoId, CancellationToken ct = default);

    Task<DadosDoRecibo?> ObterAsync(long numero, CancellationToken ct = default);

    /// <summary>Cancela o recibo com motivo (emitido errado). Não apaga: a 2ª via sai igual, marcada "cancelado". Pede Financeiro.Estornar.</summary>
    Task<Resultado> CancelarAsync(long numero, string motivo, CancellationToken ct = default);

    /// <summary>Confere um recibo pelo código impresso nele: devolve o recibo (com a situação) ou nulo se o código não existe.</summary>
    Task<DadosDoRecibo?> ConferirAsync(string codigo, CancellationToken ct = default);

    /// <summary>PIX copia e cola pelo saldo da parcela. Sem chave PIX configurada, a falha diz onde configurar.</summary>
    Task<Resultado<CobrancaPixDaParcela>> GerarPixAsync(Guid parcelaId, CancellationToken ct = default);
}

// ═════════════ Configuração ═════════════

public sealed record ConfiguracaoDoFinanceiroVista(
    decimal? LimiteDeAprovacao,
    string? ChavePix,
    string? NomeDoRecebedor,
    string? CidadeDoRecebedor,
    string? DocumentoDoRecebedor,
    string? EnderecoNoRecibo,
    int ToleranciaDeDiasNaConciliacao,
    int HorizonteDeRecorrenciaEmMeses,
    bool PixConfigurado,
    DateTimeOffset? AlteradaEm,
    string? AlteradaPor,
    IReadOnlyList<int> LimitesDasFaixasDeAtraso,
    string? NomeDaClinica,
    string? RazaoSocial,
    string? TelefoneDaClinica,
    string? Cnes = null,
    string? CidadeDaClinica = null,
    string? UfDaClinica = null);

public sealed record DadosDaConfiguracaoDoFinanceiro(
    decimal? LimiteDeAprovacao,
    string? ChavePix,
    string? NomeDoRecebedor,
    string? CidadeDoRecebedor,
    string? DocumentoDoRecebedor,
    string? EnderecoNoRecibo,
    int ToleranciaDeDiasNaConciliacao = 3,
    int HorizonteDeRecorrenciaEmMeses = 3,
    IReadOnlyList<int>? LimitesDasFaixasDeAtraso = null,
    string? NomeDaClinica = null,
    string? RazaoSocial = null,
    string? TelefoneDaClinica = null,
    string? Cnes = null,
    string? CidadeDaClinica = null,
    string? UfDaClinica = null);

public interface IServicoDeConfiguracaoDoFinanceiro
{
    Task<ConfiguracaoDoFinanceiroVista> ObterAsync(CancellationToken ct = default);

    Task<Resultado> SalvarAsync(DadosDaConfiguracaoDoFinanceiro dados, CancellationToken ct = default);
}

// ═════════════ Pacote do contador ═════════════

public interface IServicoDoPacoteDoContador
{
    /// <summary>ZIP do mês: lançamentos (movimentos), títulos lançados, títulos em aberto e plano de contas em CSV, mais os comprovantes.</summary>
    Task<Resultado<ArquivoGerado>> GerarAsync(int ano, int mes, CancellationToken ct = default);
}
