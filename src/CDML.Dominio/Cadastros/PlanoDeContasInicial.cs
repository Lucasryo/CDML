namespace CDML.Dominio.Cadastros;

/// <summary>Uma linha do plano inicial. <see cref="CodigoDoPai"/> nulo = grupo de primeiro nível.</summary>
public sealed record ItemDoPlanoInicial(string Codigo, string Nome, NaturezaDaCategoria Natureza, string? CodigoDoPai, bool AceitaLancamento, PapelDaCategoria Papel = PapelDaCategoria.Nenhum);

/// <summary>
/// Plano de contas de partida para uma clínica: receitas de atendimento particular e convênio,
/// despesas de pessoal, repasses, ocupação, materiais, terceiros, impostos e financeiras. A clínica
/// renomeia, acrescenta e desativa à vontade; é só um ponto de partida sensato.
/// </summary>
public static class PlanoDeContasInicial
{
    private const NaturezaDaCategoria R = NaturezaDaCategoria.Receita;
    private const NaturezaDaCategoria D = NaturezaDaCategoria.Despesa;

    public static IReadOnlyList<ItemDoPlanoInicial> Itens { get; } =
    [
        new("1", "Receitas de atendimento", R, null, false),
        new("1.01", "Consultas particulares", R, "1", true),
        new("1.02", "Exames e procedimentos particulares", R, "1", true),
        new("1.03", "Convênios", R, "1", true),
        new("1.04", "Pacotes e tratamentos", R, "1", true),
        new("2", "Outras receitas", R, null, false),
        new("2.01", "Sublocação de sala", R, "2", true),
        new("2.02", "Juros e multas recebidos", R, "2", true, PapelDaCategoria.JurosEMultasRecebidos),
        new("2.03", "Descontos obtidos", R, "2", true, PapelDaCategoria.DescontosObtidos),
        new("2.04", "Rendimentos de aplicação", R, "2", true),
        new("2.05", "Sobras de caixa", R, "2", true),
        new("2.99", "Outras receitas", R, "2", true),
        new("3", "Deduções da receita", D, null, false),
        new("3.01", "Impostos sobre serviços", D, "3", true),
        new("3.02", "Glosa dada como perda", D, "3", true),
        new("3.03", "Descontos concedidos", D, "3", true, PapelDaCategoria.DescontosConcedidos),
        new("4", "Pessoal", D, null, false),
        new("4.01", "Salários", D, "4", true),
        new("4.02", "Encargos e benefícios", D, "4", true),
        new("4.03", "Pró-labore", D, "4", true),
        new("5", "Repasses a profissionais", D, null, false),
        new("5.01", "Repasses", D, "5", true, PapelDaCategoria.Repasses),
        new("6", "Ocupação", D, null, false),
        new("6.01", "Aluguel e condomínio", D, "6", true),
        new("6.02", "Água e energia", D, "6", true),
        new("6.03", "Telefone e internet", D, "6", true),
        new("6.04", "Manutenção e limpeza", D, "6", true),
        new("7", "Materiais e terceiros", D, null, false),
        new("7.01", "Material de consumo", D, "7", true),
        new("7.02", "Exames terceirizados", D, "7", true),
        new("7.03", "Lavanderia e enxoval", D, "7", true),
        new("7.04", "Locação de equipamentos", D, "7", true),
        new("8", "Administrativas", D, null, false),
        new("8.01", "Contabilidade", D, "8", true),
        new("8.02", "Sistemas e assinaturas", D, "8", true),
        new("8.03", "Marketing", D, "8", true),
        new("8.04", "Impostos e taxas", D, "8", true),
        new("8.99", "Outras despesas", D, "8", true),
        new("9", "Financeiras", D, null, false),
        new("9.01", "Tarifas bancárias", D, "9", true, PapelDaCategoria.TarifasBancarias),
        new("9.02", "Taxas de cartão", D, "9", true),
        new("9.03", "Juros e multas pagos", D, "9", true, PapelDaCategoria.JurosEMultasPagos),
        new("9.04", "Diferenças de caixa", D, "9", true, PapelDaCategoria.DiferencaDeCaixa),
    ];

    /// <summary>Formas de pagamento de partida.</summary>
    public static IReadOnlyList<(string Nome, TipoDeFormaDePagamento Tipo)> FormasDePagamento { get; } =
    [
        ("Pix", TipoDeFormaDePagamento.Pix),
        ("Dinheiro", TipoDeFormaDePagamento.Dinheiro),
        ("Boleto", TipoDeFormaDePagamento.Boleto),
        ("Transferência", TipoDeFormaDePagamento.Transferencia),
        ("Cartão de débito", TipoDeFormaDePagamento.CartaoDeDebito),
        ("Cartão de crédito", TipoDeFormaDePagamento.CartaoDeCredito),
        ("Débito automático", TipoDeFormaDePagamento.DebitoAutomatico),
    ];
}
