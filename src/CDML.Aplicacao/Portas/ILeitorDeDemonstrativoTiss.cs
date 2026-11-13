namespace CDML.Aplicacao.Portas;

/// <summary>Qual demonstrativo a operadora mandou.</summary>
public enum TipoDeDemonstrativoTiss
{
    /// <summary>O arquivo não trouxe demonstrativo que se leia (veja as falhas).</summary>
    Nenhum,

    /// <summary>Demonstrativo de análise de conta: guia a guia e item a item, com os códigos de glosa.</summary>
    AnaliseDeConta,

    /// <summary>Demonstrativo de pagamento: o que foi pago por data, por lote e por guia (sem item).</summary>
    Pagamento
}

/// <summary>Uma glosa: o código da tabela de glosas TISS, o valor (quando o demonstrativo informa) e a descrição da operadora.</summary>
public sealed record GlosaTiss(string Codigo, decimal? Valor = null, string? Descricao = null);

/// <summary>Um item da guia no demonstrativo de análise.</summary>
/// <param name="ValorGlosado">Soma das glosas do item (as linhas de glosa do demonstrativo).</param>
public sealed record ItemDemonstrado(
    int Sequencial,
    DateOnly? Data,
    string CodigoTabela,
    string CodigoProcedimento,
    string? DescricaoProcedimento,
    decimal Quantidade,
    decimal ValorInformado,
    decimal ValorProcessado,
    decimal ValorLiberado,
    decimal ValorGlosado,
    IReadOnlyList<GlosaTiss> Glosas);

/// <summary>Uma guia no demonstrativo: o número que a clínica deu (é o que casa com a guia do sistema) e os valores.</summary>
/// <param name="ValorInformado">Nulo no demonstrativo de pagamento (ele não traz o informado por guia).</param>
/// <param name="DataPagamento">Só no demonstrativo de pagamento.</param>
/// <param name="Situacao">Código da situação da guia (tabela TISS de status), quando houver.</param>
public sealed record GuiaDemonstrada(
    string NumeroLote,
    string? NumeroProtocolo,
    string NumeroGuiaPrestador,
    string? NumeroGuiaOperadora,
    string? NumeroCarteira,
    decimal? ValorInformado,
    decimal ValorProcessado,
    decimal ValorLiberado,
    decimal ValorGlosado,
    IReadOnlyList<GlosaTiss> GlosasDaGuia,
    IReadOnlyList<ItemDemonstrado> Itens,
    DateOnly? DataPagamento = null,
    string? Situacao = null);

/// <summary>Um pagamento por data (demonstrativo de pagamento): o líquido que deve aparecer no extrato.</summary>
/// <param name="FormaPagamento">Código da forma de pagamento TISS ("1"…"4").</param>
public sealed record PagamentoDemonstrado(DateOnly Data, string FormaPagamento, string? Banco, string? Agencia, string? Conta, decimal Bruto, decimal Glosado, decimal Debitos, decimal Creditos, decimal Liquido);

/// <summary>
/// O demonstrativo lido. <see cref="Falhas"/> traz o que não passou no XSD ou não pôde ser lido (com a linha); o leitor
/// é tolerante: lê o que der e diz o que faltou, para a conciliação não depender de um arquivo perfeito.
/// </summary>
public sealed record DemonstrativoTissLido(
    TipoDeDemonstrativoTiss Tipo,
    string? Versao,
    string? RegistroAns,
    string? NumeroDemonstrativo,
    string? NomeOperadora,
    DateOnly? DataEmissao,
    IReadOnlyList<GuiaDemonstrada> Guias,
    IReadOnlyList<PagamentoDemonstrado> Pagamentos,
    IReadOnlyList<FalhaTiss> Falhas,
    bool HashConfere);

/// <summary>Lê o XML TISS de retorno da operadora (demonstrativo de análise de conta ou de pagamento). Não grava nada.</summary>
public interface ILeitorDeDemonstrativoTiss
{
    DemonstrativoTissLido Ler(Stream xml);
}
