using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

// ═════════════ Painel ═════════════

public sealed record TotalComQuantidade(decimal Valor, int Quantidade, DateOnly? MaisAntigo = null);

public sealed record SaldoDeConta(Guid ContaId, string Nome, TipoDeContaFinanceira Tipo, decimal Saldo, DateOnly? ConciliadoAte);

/// <summary>
/// As chaves estáveis de <see cref="Pendencia.Tipo"/> e <see cref="PassoSeguinte.Tipo"/>, num lugar só.
/// A tela escolhe ícone e destino por elas; o texto pode mudar, a chave não.
/// </summary>
public static class TiposDePendencia
{
    /// <summary>Contas a receber vencidas → contas a receber, aba "Vencidos".</summary>
    public const string ReceberVencidas = "receber-vencidas";

    /// <summary>Contas a pagar vencidas → contas a pagar, aba "Vencidas".</summary>
    public const string PagarVencidas = "pagar-vencidas";

    /// <summary>Pagamentos acima da alçada esperando o gestor → aprovações.</summary>
    public const string Aprovar = "aprovar";

    /// <summary>Linhas do extrato sem par → conciliação.</summary>
    public const string Conciliar = "conciliar";

    /// <summary>Caixa aberto desde um dia anterior → caixa (ReferenciaId = sessão).</summary>
    public const string CaixaAberto = "caixa-aberto";

    /// <summary>Mês anterior ainda aberto → fechamento do mês.</summary>
    public const string FecharMes = "fechar-mes";

    /// <summary>Chave PIX não configurada → configuração do financeiro.</summary>
    public const string ConfigurarPix = "configurar-pix";

    /// <summary>v115: glosas na vez da clínica com o prazo de recurso vencendo ou vencido → Glosas (Analise.Resumo.RegrasDasPendenciasDaGestao).</summary>
    public const string GlosasComPrazo = "glosas-com-prazo";

    /// <summary>v115: repasses do mês que acabou ainda sem fechamento → Repasses (Analise.Resumo.RegrasDasPendenciasDaGestao).</summary>
    public const string RepassesAFechar = "repasses-a-fechar";

    /// <summary>v117 (TOP5 item 3): particulares atendidos sem conta a receber → Contas a receber (a faixa dos atendidos sem conta).</summary>
    public const string AtendidosSemConta = "atendidos-sem-conta";

    /// <summary>v117 (TOP5 item 3): o que falta devolver a pacientes → Contas a receber (a faixa das devoluções).</summary>
    public const string DevolverAPacientes = "devolver-a-pacientes";

    /// <summary>v117 (TOP5 item 3): contas a pagar que vencem em até 3 dias → Contas a pagar (A vencer).</summary>
    public const string PagarVencendo = "pagar-vencendo";

    /// <summary>v118 (M7): cadastros duplicados que a recepção pediu para mesclar → Pacientes (quem tem Recepcao.MesclarPacientes).</summary>
    public const string MesclasPedidas = "mesclas-pedidas";

    /// <summary>Só no próximo passo: nenhuma conta financeira cadastrada → cadastro de contas.</summary>
    public const string CadastrarContas = "cadastrar-contas";

    /// <summary>Só no próximo passo: plano de contas vazio → criar o plano inicial.</summary>
    public const string CriarPlanoDeContas = "criar-plano-de-contas";

    public static IReadOnlyList<string> Todos { get; } = [ReceberVencidas, PagarVencidas, Aprovar, Conciliar, CaixaAberto, FecharMes, ConfigurarPix, CadastrarContas, CriarPlanoDeContas, GlosasComPrazo, RepassesAFechar,
        AtendidosSemConta, DevolverAPacientes, PagarVencendo, MesclasPedidas];
}

/// <summary>O próximo passo do painel: frase, botão e a chave que a tela usa para montar o destino.</summary>
/// <param name="Tipo">Uma das chaves de <see cref="TiposDePendencia"/>.</param>
/// <param name="RotuloDoBotao">Texto do botão ("Pagar", "Conciliar", "Cadastrar contas").</param>
/// <param name="ReferenciaId">Registro a abrir, quando houver (sessão de caixa, por exemplo).</param>
public sealed record PassoSeguinte(string Tipo, string Frase, string RotuloDoBotao, Guid? ReferenciaId = null);

/// <summary>Uma linha de "Pendências": o que pede ação, com a frase, o valor e o rótulo do botão.</summary>
/// <param name="Tipo">Estável, uma das chaves de <see cref="TiposDePendencia"/>.</param>
/// <param name="Quantidade">Quantos itens a linha reúne (3 contas, 7 linhas do extrato); 1 quando a linha é uma coisa só.</param>
/// <param name="Titulo">O nome curto do que pede ação, sem a contagem ("Contas a pagar vencidas"): a fila do Painel põe o número ao lado.</param>
/// <param name="Apoio">Uma linha que completa o título ("a mais antiga venceu em 03/11").</param>
public sealed record Pendencia(string Tipo, string Etiqueta, string Frase, decimal? Valor, DateOnly? Data, string Acao, Guid? ReferenciaId = null,
    int Quantidade = 1, string? Titulo = null, string? Apoio = null);

public sealed record PontoDiario(DateOnly Dia, decimal Realizado, decimal Previsto);

public sealed record AReceberPorContraparte(Guid? ContraparteId, string Nome, decimal Valor, bool TemVencido);

/// <summary>Tudo o que o painel mostra, numa ida ao banco por bloco.</summary>
public sealed record PainelFinanceiro(
    DateOnly Hoje,
    TotalComQuantidade AReceberVencido,
    TotalComQuantidade AReceberHoje,
    TotalComQuantidade APagarHoje,
    TotalComQuantidade APagarVencido,
    decimal SaldoNasContas,
    IReadOnlyList<SaldoDeConta> Contas,
    DateOnly? ExtratoConferidoAte,
    decimal EntradasNoMes,
    decimal SaidasNoMes,
    decimal ResultadoDeCaixaNoMes,
    decimal EntradasPrevistasNoMes,
    IReadOnlyList<PontoDiario> RecebidoDiaADia,
    IReadOnlyList<AReceberPorContraparte> AReceberDeConvenios,
    IReadOnlyList<Pendencia> Pendencias,
    string? ProximoPasso,
    PassoSeguinte? Passo = null)
{
    /// <summary>A frase do bloco "O sistema notou", pela <see cref="RegraDoDestaqueDoDia"/>; nulo quando não há o que dizer.</summary>
    public DestaqueDoDia? Destaque => RegraDoDestaqueDoDia.Escolher(new(Hoje, AReceberVencido, AReceberHoje, EntradasNoMes, EntradasPrevistasNoMes));
}

// ═════════════ Listas de títulos ═════════════

public enum SituacaoNoFiltro
{
    EmAberto = 1,
    Vencidos = 2,
    EmParte = 3,
    Quitados = 4,
    Todos = 5,
    AguardandoAprovacao = 6,
    Cancelados = 7
}

public enum OrdemDosTitulos
{
    Vencimento = 1,
    VencimentoDecrescente = 2,
    Valor = 3,
    Contraparte = 4
}

public sealed record FiltroDeTitulos(
    NaturezaDoTitulo Natureza,
    SituacaoNoFiltro Situacao = SituacaoNoFiltro.EmAberto,
    string? Busca = null,
    DateOnly? VencimentoDe = null,
    DateOnly? VencimentoAte = null,
    TipoDeContraparte? TipoDeContraparte = null,
    Guid? ContraparteId = null,
    Guid? CategoriaId = null,
    OrigemDoTitulo? Origem = null,
    OrdemDosTitulos Ordem = OrdemDosTitulos.Vencimento,
    int Pagina = 1,
    int TamanhoDaPagina = 25);

/// <summary>Uma linha da lista: uma parcela (como no mockup: "parcela 2 de 3").</summary>
public sealed record LinhaDeTitulo(
    Guid ParcelaId,
    Guid TituloId,
    NaturezaDoTitulo Natureza,
    DateOnly Vencimento,
    int DiasParaVencer,
    Guid ContraparteId,
    string Contraparte,
    TipoDeContraparte TipoDeContraparte,
    string Descricao,
    string? Documento,
    string Categoria,
    int NumeroDaParcela,
    int TotalDeParcelas,
    bool Recorrente,
    decimal Valor,
    decimal ValorBaixado,
    decimal Saldo,
    SituacaoDaParcela Situacao,
    bool Vencida,
    string RotuloDaSituacao,
    SituacaoDaAprovacao Aprovacao);

public sealed record ContadoresDeTitulos(int EmAberto, int Vencidos, int EmParte, int Quitados, int Todos, int AguardandoAprovacao);

public sealed record ListaDeTitulos(Pagina<LinhaDeTitulo> Pagina, ContadoresDeTitulos Contadores, decimal SaldoDaPagina, decimal SaldoDoFiltro);

/// <summary>Cartões do topo de "Contas a pagar" (ou a receber): vence hoje, vencido, em aberto no mês, pago no mês.</summary>
public sealed record ResumoDeTitulos(
    NaturezaDoTitulo Natureza,
    TotalComQuantidade VenceHoje,
    TotalComQuantidade Vencido,
    TotalComQuantidade EmAbertoNoMes,
    decimal BaixadoNoMes,
    TotalComQuantidade AguardandoAprovacao);

// ═════════════ Detalhe do título ═════════════

public sealed record MovimentoNoDetalhe(
    Guid MovimentoId,
    Guid? ParcelaId,
    DateOnly Data,
    TipoDeMovimento Tipo,
    string Conta,
    string? Forma,
    decimal Valor,
    decimal Principal,
    decimal Juros,
    decimal Multa,
    decimal Desconto,
    bool Estornado,
    bool EhEstorno,
    string? MotivoDoEstorno,
    bool Conciliado,
    long? NumeroDoRecibo,
    string RegistradoPor,
    DateTimeOffset RegistradoEm);

public sealed record ParcelaNoDetalhe(
    Guid ParcelaId,
    int Numero,
    DateOnly VencimentoCombinado,
    DateOnly Vencimento,
    decimal Valor,
    decimal ValorBaixado,
    decimal Saldo,
    SituacaoDaParcela Situacao,
    string RotuloDaSituacao,
    SituacaoDaAprovacao Aprovacao,
    string? AprovacaoPor,
    string? MotivoDaRecusa);

public sealed record RateioNoDetalhe(Guid CentroDeCustoId, string CentroDeCusto, decimal Percentual, decimal Valor);

public sealed record EventoDoHistorico(DateTimeOffset Momento, string Quem, string Frase, string? Motivo);

public sealed record DetalheDoTitulo(
    Guid TituloId,
    NaturezaDoTitulo Natureza,
    Guid ContraparteId,
    string Contraparte,
    TipoDeContraparte TipoDeContraparte,
    string Descricao,
    string? Documento,
    Guid CategoriaId,
    string Categoria,
    DateOnly Competencia,
    OrigemDoTitulo Origem,
    bool Recorrente,
    string? LinhaDigitavel,
    string? Observacao,
    decimal MultaPercentual,
    decimal JurosAoMesPercentual,
    decimal ValorTotal,
    decimal ValorBaixado,
    decimal Saldo,
    bool Cancelado,
    string? MotivoDoCancelamento,
    IReadOnlyList<RateioNoDetalhe> Rateio,
    IReadOnlyList<ParcelaNoDetalhe> Parcelas,
    IReadOnlyList<MovimentoNoDetalhe> Movimentos,
    IReadOnlyList<ItemDeAnexo> Anexos,
    IReadOnlyList<EventoDoHistorico> Historico,
    string LancadoPor,
    DateTimeOffset LancadoEm);

// ═════════════ Extrato da conta e trilha ═════════════

public sealed record LinhaDoExtratoDaConta(Guid MovimentoId, DateOnly Data, string Descricao, TipoDeMovimento Tipo, decimal Valor, decimal SaldoApos, bool Conciliado, bool Estornado, bool EhEstorno);

public sealed record ExtratoDaConta(Guid ContaId, string Conta, DateOnly Inicio, DateOnly Fim, decimal SaldoAnterior, decimal Entradas, decimal Saidas, decimal SaldoFinal, IReadOnlyList<LinhaDoExtratoDaConta> Linhas);

public sealed record LinhaDaTrilha(DateTimeOffset Momento, string Usuario, string Acao, string Entidade, Guid? EntidadeId, string Resumo, string? Motivo);

/// <summary>Painel, listas, detalhe, extrato e trilha.</summary>
public interface IConsultasDoFinanceiro
{
    Task<PainelFinanceiro> ObterPainelAsync(CancellationToken ct = default);

    Task<ListaDeTitulos> ListarTitulosAsync(FiltroDeTitulos filtro, CancellationToken ct = default);

    Task<ResumoDeTitulos> ObterResumoAsync(NaturezaDoTitulo natureza, int ano, int mes, CancellationToken ct = default);

    /// <summary>Aba "Por convênio" (ou por fornecedor): saldo em aberto agrupado por contraparte.</summary>
    Task<IReadOnlyList<AReceberPorContraparte>> SaldoPorContraparteAsync(NaturezaDoTitulo natureza, TipoDeContraparte? tipo = null, CancellationToken ct = default);

    Task<DetalheDoTitulo?> ObterTituloAsync(Guid tituloId, CancellationToken ct = default);

    Task<ExtratoDaConta?> ObterExtratoDaContaAsync(Guid contaId, DateOnly inicio, DateOnly fim, CancellationToken ct = default);

    Task<Pagina<LinhaDaTrilha>> ListarTrilhaAsync(string? entidade = null, Guid? entidadeId = null, int pagina = 1, int tamanhoDaPagina = 50, CancellationToken ct = default);
}

// ═════════════ Relatórios ═════════════

public sealed record PontoDaPrevisao(DateOnly Dia, decimal Entradas, decimal Saidas, decimal Saldo);

/// <summary>Previsão de caixa: saldos de hoje + parcelas em aberto (vencidas contam para hoje) + recorrências ainda não geradas.</summary>
public sealed record PrevisaoDeCaixa(
    DateOnly Hoje,
    decimal SaldoHoje,
    decimal VencidoAReceber,
    decimal VencidoAPagar,
    decimal SaldoEm30Dias,
    decimal SaldoEm60Dias,
    decimal SaldoEm90Dias,
    decimal? MenorSaldo,
    DateOnly? DiaDoMenorSaldo,
    IReadOnlyList<PontoDaPrevisao> Dias);

public enum AgrupamentoDoFluxo
{
    Dia = 1,
    Semana = 2,
    Mes = 3
}

public sealed record PeriodoDoFluxo(
    DateOnly Inicio,
    DateOnly Fim,
    string Rotulo,
    decimal EntradasPrevistas,
    decimal Entraram,
    decimal SaidasPrevistas,
    decimal Sairam,
    decimal SaldoPrevisto,
    decimal? SaldoReal);

/// <summary>Fluxo por data do dinheiro (caixa): previsto (vencimentos) × realizado (movimentos).</summary>
public sealed record FluxoDeCaixa(
    DateOnly Inicio,
    DateOnly Fim,
    Guid? ContaId,
    decimal SaldoInicial,
    decimal EntradasPrevistas,
    decimal Entraram,
    decimal SaidasPrevistas,
    decimal Sairam,
    decimal SaldoPrevistoNoFim,
    IReadOnlyList<PeriodoDoFluxo> Periodos);

public sealed record LinhaDoResultado(Guid? CategoriaId, string Codigo, string Nome, NaturezaDaCategoria Natureza, int Nivel, decimal Valor, decimal? ValorComparado, decimal? Variacao);

/// <summary>Resultado do mês por competência (títulos não cancelados + encargos e tarifas pela data).</summary>
public sealed record ResultadoDoMes(
    int Ano,
    int Mes,
    bool MesFechado,
    int? AnoComparado,
    int? MesComparado,
    decimal Receitas,
    decimal Despesas,
    decimal Resultado,
    decimal? ResultadoComparado,
    IReadOnlyList<LinhaDoResultado> Linhas);

public sealed record FaixaDeAtraso(string Rotulo, int DiasDe, int? DiasAte, decimal Valor, int Quantidade);

/// <summary>Uma linha por devedor, com o que a régua precisa sem recalcular. <see cref="Faixa"/> é a faixa do maior atraso; <see cref="VencimentoMaisAntigo"/> é o vencimento efetivo (dia útil).</summary>
public sealed record DevedorEmAtraso(Guid ContraparteId, string Nome, TipoDeContraparte Tipo, decimal Valor, int Parcelas, int MaiorAtrasoEmDias, DateOnly VencimentoMaisAntigo, string Faixa);

/// <summary>
/// Inadimplência por faixa de atraso. As faixas são configuração do gestor (padrão 1–5, 6–15, 16–30,
/// 31–60, acima de 60); a régua lê as mesmas. Atraso começa em 1 (vence hoje não é atraso) e conta do
/// VENCIMENTO EFETIVO: vencimento em dia não útil vai para o próximo dia útil antes (Lei 7.089/1983).
/// </summary>
public sealed record Inadimplencia(DateOnly Data, NaturezaDoTitulo Natureza, decimal Total, IReadOnlyList<FaixaDeAtraso> Faixas, IReadOnlyList<DevedorEmAtraso> Devedores);

public interface IRelatoriosDoFinanceiro
{
    Task<PrevisaoDeCaixa> PrevisaoDeCaixaAsync(int dias = 90, CancellationToken ct = default);

    Task<FluxoDeCaixa> FluxoDeCaixaAsync(DateOnly inicio, DateOnly fim, AgrupamentoDoFluxo agrupamento, Guid? contaId = null, CancellationToken ct = default);

    /// <summary>Comparar com o mês anterior (padrão) ou com outro mês informado.</summary>
    Task<ResultadoDoMes> ResultadoDoMesAsync(int ano, int mes, int? anoComparado = null, int? mesComparado = null, CancellationToken ct = default);

    /// <param name="limitesDasFaixas">Limites superiores em dias; nulo usa a configuração do financeiro.</param>
    Task<Inadimplencia> InadimplenciaAsync(NaturezaDoTitulo natureza = NaturezaDoTitulo.Receber, DateOnly? data = null, TipoDeContraparte? tipo = null, IReadOnlyList<int>? limitesDasFaixas = null, CancellationToken ct = default);
}
