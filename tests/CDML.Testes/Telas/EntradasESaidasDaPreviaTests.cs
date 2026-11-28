using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Caixa simples na prévia (achados do Design, 26/11/2026): o "Lançar saída" abre em "Outras despesas", e o "Recebido hoje" do
/// Início é o "Entrou" da tela Entradas e saídas, da mesma fonte.
/// </summary>
public class EntradasESaidasDaPreviaTests : ContextoDasTelas
{
    [Fact]
    public async Task A_categoria_padrao_da_saida_e_outras_despesas_e_o_recebido_do_inicio_e_o_entrou_do_dia()
    {
        var es = Services.GetRequiredService<IEntradasESaidasNaTela>();
        (await es.CategoriasDeSaidaAsync())[0].Should().Match<CategoriaDeSaida>(c => c.Codigo == "8.99" && c.Nome == "Outras despesas");

        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var dia = await es.DiaAsync(new FiltroDoDia(hoje));
        var inicio = await Services.GetRequiredService<IInicioDoParticular>().DiaAsync();
        inicio.Recebido.Total.Should().Be(dia.Entrou, "uma regra, um lugar: o Início e as Entradas e saídas");
        dia.Lancamentos.Should().ContainSingle(l => l.Tipo == TipoDoLancamentoDoDia.Saida).Which.Should()
            .Match<LancamentoDoDia>(l => l.Valor == 25m && l.Descricao == "Compra de material de limpeza" && l.LancadoPor == "Camila Rocha" && l.Categoria == "8.99 Outras despesas");
        inicio.Recebido.Dinheiro.Should().Be(dia.PorForma.Single(f => f.Forma == CDML.Dominio.Recepcao.FormaNoBalcao.Dinheiro).Entrou);
    }

    /// <summary>
    /// O RDO de exemplo da prévia (revisão do Chefe, 26/11/2026): o faturado do dia não sai zerado (a conta do atendimento realizado é lida
    /// pelas parcelas do próprio título) e a frequência fecha (ofertados = ocupados na grade + vagos).
    /// </summary>
    [Fact]
    public async Task O_rdo_da_previa_tem_faturado_e_a_frequencia_fecha()
    {
        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var rdo = await Services.GetRequiredService<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios>()
            .GerarAsync(new CDML.Aplicacao.Analise.Relatorios.PedidoDeRelatorio(CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio.Rdo, hoje, hoje));
        ((decimal)rdo.Numeros.Single(n => n.Rotulo == "Faturado").Valor!).Should().BeGreaterThan(0m, "o retorno particular recebido hoje tem a conta dele");
        // QA do Design: a coluna Dia da produção por especialidade e por tipo de atendimento soma o mesmo faturado do dia das outras tabelas.
        var faturado = (decimal)rdo.Numeros.Single(n => n.Rotulo == "Faturado").Valor!;
        foreach (var titulo in new[] { "Produção por especialidade", "Produção por tipo de atendimento" })
        {
            rdo.Tabelas.Single(t => t.Titulo == titulo).Linhas.Sum(l => l[1] as decimal? ?? 0m).Should().Be(faturado, titulo);
        }

        rdo.Tabelas.Single(t => t.Titulo == "Produção por tipo de atendimento").Linhas.Single(l => (string)l[0]! == "Retorno")[1].Should().Be(150m, "o retorno particular pago hoje");
        var freq = rdo.Tabelas.Single(t => t.Titulo == "Frequência e ocupação");
        int V(string item, int coluna) => (int)((CDML.Aplicacao.Analise.Relatorios.CelulaTipada)freq.Linhas.Single(l => (string)l[0]! == item)[coluna]!).Valor!;
        foreach (var c in new[] { 1, 2 })
        {
            V("Horários ofertados", c).Should().Be(V("Ocupados na grade", c) + V("Vagos", c));
        }
    }
}
