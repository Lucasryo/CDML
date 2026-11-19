using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Previa;

/// <summary>
/// Insumos fictícios da prévia, sobre o motor de verdade (ServicoDeEstoque com DadosEmMemoria): seis itens, duas notas, os kits
/// da consulta e do retorno, e o que deixa a tela com avisos de verdade (um item abaixo do mínimo e um lote vencendo).
/// </summary>
internal static class EstoqueDaPrevia
{
    private static readonly Autor Compras = new(null, "Joana Exemplo");

    public static void Semear(DadosEmMemoria d, DateOnly hoje, DateTimeOffset agora)
    {
        (string Nome, string Unidade, decimal Minimo, decimal Qtd, decimal Custo, string Lote, int Dias)[] itens =
        [
            ("Luva de procedimento", "par", 100m, 340m, 0.85m, "LV-2611", 420),
            ("Seringa 5 ml", "unidade", 50m, 120m, 0.62m, "SR-0981", 600),
            ("Gaze estéril", "pacote", 40m, 22m, 1.90m, "GZ-1120", 18),
            ("Álcool 70%", "litro", 5m, 9m, 11.40m, "AL-3310", 300),
            ("Papel lençol", "rolo", 6m, 14m, 18.90m, "PL-0450", 900),
            ("Abaixador de língua", "unidade", 100m, 260m, 0.09m, "AB-7712", 700),
        ];
        var criados = new List<ItemDeEstoque>();
        foreach (var i in itens)
        {
            var item = ItemDeEstoque.Criar(i.Nome, i.Unidade, i.Minimo, Compras, agora.AddDays(-40));
            var entrada = MovimentoDeEstoque.Entrar(item, i.Qtd, i.Custo, i.Lote, hoje.AddDays(i.Dias), "NF 4471", null, hoje.AddDays(-20), Compras, agora.AddDays(-20));
            item.RecalcularCusto(0m, i.Qtd, i.Custo);
            d.Por(item);
            d.Por(entrada);
            criados.Add(item);
        }

        // A conta a pagar da nota: um fornecedor e a categoria de despesa dos insumos (fictícios).
        d.Por(Contraparte.Criar(TipoDeContraparte.Fornecedor, "Distribuidora Hospitalar Exemplo", null, agora.AddDays(-60)));
        var materiais = d.Por(Categoria.Criar("4", "Materiais e insumos", NaturezaDaCategoria.Despesa, null, false));
        d.Por(Categoria.Criar("4.01", "Material médico", NaturezaDaCategoria.Despesa, materiais, true));

        d.Por(ItemDoKit.Criar(TipoDeAgendamento.Consulta, null, criados[0].Id, 1m));
        d.Por(ItemDoKit.Criar(TipoDeAgendamento.Consulta, null, criados[4].Id, 0.1m));
        d.Por(ItemDoKit.Criar(TipoDeAgendamento.Consulta, null, criados[5].Id, 1m));
        d.Por(ItemDoKit.Criar(TipoDeAgendamento.Retorno, null, criados[0].Id, 1m));
    }
}
