using Bunit;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Financeiro;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v99, "sem caixa" (pedido da cliente, 01/12/2026): o recurso "Saldo em contas" desligado tira o saldo de conta e o saldo do dia do
/// Início e de Entradas e saídas; ficam os lançamentos, os estornos e os totais do dia (entrou, saiu, estornado). Só exibição: nada se
/// apaga. Cada teste tem o controle com o recurso ligado (o padrão), que mostra o que o desligado esconde. Sobre a prévia.
/// </summary>
public class SemSaldoEmContasTests : ContextoDasTelas
{
    private int _saldosLidos;

    private void DesligarOSaldo() => Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos, RecursosSemSaldo>());

    private void ContarOsSaldos()
    {
        var original = Services.Last(d => d.ServiceType == typeof(IPainelVivo));
        Services.Replace(ServiceDescriptor.Scoped<IPainelVivo>(sp =>
            new VivoQueConta((IPainelVivo)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!)), () => _saldosLidos++)));
    }

    private IRenderedComponent<Painel> AbrirOPainel()
    {
        var t = RenderComponent<Painel>();
        Esperar(t, () => t.FindAll("[data-destaque-particular]").Count == 1 && t.FindAll("[data-convenios-resumo]").Count == 1 && t.FindAll("[data-particular-saiu]").Count == 1);
        return t;
    }

    [Fact]
    public void Painel_ligado_mostra_o_saldo_em_contas_e_o_saldo_do_dia_em_duas_colunas()
    {
        ContarOsSaldos();
        var t = AbrirOPainel();
        Esperar(t, () => _saldosLidos > 0);
        t.FindAll("[data-indicador=saldo]").Should().ContainSingle();
        t.FindAll("[data-particular-saldo]").Should().ContainSingle().Which.TextContent.Should().StartWith("saldo do dia");
        t.Find("[aria-label='Números de hoje']").ClassList.Should().Contain("grade--2");
    }

    [Fact]
    public void Painel_desligado_tira_o_saldo_nao_le_as_contas_e_os_tres_numeros_ficam_numa_linha()
    {
        DesligarOSaldo();
        ContarOsSaldos();
        var t = AbrirOPainel();
        t.FindAll("[data-indicador=saldo], [data-indicador-abre=saldo], [data-popout-detalhe=saldo], [data-saldo-variacao], [data-particular-saldo]").Should().BeEmpty();
        t.Markup.Should().NotContain("Saldo em contas").And.NotContain("Saldo por conta").And.NotContain("extrato ainda não conferido").And.NotContain("saldo do dia");
        var faixa = t.Find("[aria-label='Números de hoje']");
        faixa.ClassList.Should().Contain("grade--3", "três números numa linha, sem o buraco do quarto");
        faixa.QuerySelectorAll("[data-indicador-abre]").Select(g => g.GetAttribute("data-indicador-abre")).Should().Equal("vencido", "entrou", "pagar");
        t.FindAll("[data-porta-caixa]").Should().ContainSingle("o que saiu hoje e a porta de Entradas e saídas ficam");
        _saldosLidos.Should().Be(0, "sem o recurso, o saldo das contas nem é lido");
    }

    private IRenderedComponent<EntradasESaidas> AbrirEntradasESaidas()
    {
        var t = RenderComponent<EntradasESaidas>();
        Esperar(t, () => t.FindAll("[data-numero]").Count == 3);
        return t;
    }

    [Fact]
    public async Task Entradas_e_saidas_desligado_mostra_entrou_saiu_e_estornado_sem_saldo()
    {
        DesligarOSaldo();
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        var recebido = (await balcao.TurnoAsync()).Recebimentos[0];
        (await balcao.EstornarAsync(recebido.RecebimentoId, "Cobrado em dobro (teste)")).Ok.Should().BeTrue();
        var dia = await Services.GetRequiredService<IEntradasESaidasNaTela>().DiaAsync(new CDML.Aplicacao.Recepcao.FiltroDoDia(Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje));
        dia.Estornado.Should().BeGreaterThan(0m, "o estorno de hoje soma no Estornado");

        var t = AbrirEntradasESaidas();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou", "Saiu", "Estornado");
        t.Find("[data-numero=estornado]").TextContent.Should().Contain(dia.Estornado.ToString("N2", CDML.Web.Design.Formato.PtBr)).And.Contain("já fora do que entrou");
        t.FindAll("[data-numero=saldo], [data-por-forma]").Should().BeEmpty();
        t.FindAll("tr[data-chave]").Should().NotBeEmpty("a lista de lançamentos e estornos fica");

        NaFila(t, () => t.Find("[data-acao=lancar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-valor").Count == 1);
        NaFila(t, () => t.Find("#ls-valor").Change("12,50"));
        t.Find("[data-flutuante=lancar-saida]").TextContent.Should().NotContain("Saldo em").And.NotContain("Fica");
    }

    [Fact]
    public void Entradas_e_saidas_ligado_mostra_o_saldo_do_dia_por_forma_e_no_lancar_saida()
    {
        var t = AbrirEntradasESaidas();
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou", "Saiu", "Saldo do dia");
        t.FindAll("[data-por-forma]").Should().ContainSingle();
        NaFila(t, () => t.Find("[data-acao=lancar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-valor").Count == 1);
        NaFila(t, () => t.Find("#ls-valor").Change("12,50"));
        t.Find("[data-flutuante=lancar-saida]").TextContent.Should().Contain("Saldo em dinheiro agora");
    }

    [Fact]
    public void O_recurso_nasce_ligado_na_area_do_financeiro()
    {
        var r = CatalogoDeRecursos.Todos.Single(x => x.Chave == CatalogoDeRecursos.SaldoEmContas);
        (r.Nome, r.Area, r.LigadoPorPadrao, r.NovoDesde).Should().Be(("Saldo em contas", "Financeiro", true, (string?)null));
    }

    private sealed class RecursosSemSaldo : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != CatalogoDeRecursos.SaldoEmContas);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { CatalogoDeRecursos.SaldoEmContas });
    }

    private sealed class VivoQueConta(IPainelVivo real, Action aoLerSaldos) : IPainelVivo
    {
        public Task<PeriodoDoPainel> PeriodoAsync(AbaDoPainel aba, CancellationToken ct = default) => real.PeriodoAsync(aba, ct);

        public Task<SaldosDasContas> SaldosAsync(CancellationToken ct = default)
        {
            aoLerSaldos();
            return real.SaldosAsync(ct);
        }

        public Task<AReceberDeConvenios> PorConvenioAsync(CancellationToken ct = default) => real.PorConvenioAsync(ct);
    }
}
