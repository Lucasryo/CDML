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

    private void DesligarOSaldo() => Desligar(CatalogoDeRecursos.SaldoEmContas);

    private void Desligar(params string[] chaves) => Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos>(_ => new RecursosDesligados(chaves)));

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
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou no balcão", "Saiu", "Estornado");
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
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Entrou no balcão", "Saiu", "Saldo do dia");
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

    /// <summary>v99 (Chefe): item do "Precisa de você" que leva a uma tela desligada some com ela, pela regra do menu (RotasDosRecursos.Abre).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Com_conciliacao_e_previsao_desligadas_a_fila_nao_leva_a_tela_desligada(bool ligadas)
    {
        if (!ligadas) Desligar(CatalogoDeRecursos.Conciliacao, CatalogoDeRecursos.PrevisaoDeCaixa);
        var t = AbrirOPainel();
        var destinos = t.FindAll("[data-fila-linha] a").Select(a => a.GetAttribute("href") ?? string.Empty).ToArray();
        if (ligadas)
        {
            destinos.Should().Contain(h => h.StartsWith("conciliacao", StringComparison.Ordinal), "controle: ligada, a prévia tem linha do extrato sem par");
            return;
        }

        destinos.Should().NotBeEmpty("o resto da fila fica")
            .And.NotContain(h => h.StartsWith("conciliacao", StringComparison.Ordinal) || h.StartsWith("previsao", StringComparison.Ordinal));
        var soma = t.FindAll("[data-fila-linha] .fila__n").Sum(n => int.Parse(n.TextContent, System.Globalization.NumberStyles.AllowThousands, CDML.Web.Design.Formato.PtBr));
        t.Find("[data-fila-conta]").TextContent.Should().StartWith($"{soma} ", "a contagem é a dos itens que ficaram");
    }

    [Fact]
    public void A_regra_geral_do_atalho_vale_para_qualquer_tela_desligada()
    {
        var desligados = new HashSet<string> { CatalogoDeRecursos.PrevisaoDeCaixa };
        CDML.Web.Moldura.RotasDosRecursos.Abre("previsao?horizonte=30", desligados).Should().BeFalse();
        CDML.Web.Moldura.RotasDosRecursos.Abre("/previsao", desligados).Should().BeFalse();
        CDML.Web.Moldura.RotasDosRecursos.Abre("conciliacao", desligados).Should().BeTrue("ligada");
        CDML.Web.Moldura.RotasDosRecursos.Abre("ajuda/sem-recurso", desligados).Should().BeTrue("endereço que não é de recurso fica");
    }

    /// <summary>v99 (Chefe): sem "Saldo em contas" a clínica não tem caixa: a saída que deixaria o dinheiro negativo entra sem perguntar.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Saida_alem_do_dinheiro_do_dia_so_pede_confirmacao_com_o_saldo_ligado(bool saldoLigado)
    {
        if (!saldoLigado) DesligarOSaldo();
        var t = AbrirEntradasESaidas();
        var antes = t.FindAll("tr[data-lancamento=saida]").Count;
        NaFila(t, () => t.Find("[data-acao=lancar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-valor").Count == 1 && t.FindAll("#ls-categoria").Count == 1);
        NaFila(t, () => t.Find("#ls-valor").Change("5.000,00"));
        NaFila(t, () => t.Find("#ls-motivo").Input("Retirada grande (teste)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-saida]").Click());
        if (saldoLigado)
        {
            Esperar(t, () => t.FindAll("[data-confirmar-negativo]").Count == 1);
            t.FindAll("[data-flutuante=lancar-saida]").Should().ContainSingle("ligado, nada grava sem confirmar (a D5)");
        }
        else
        {
            Esperar(t, () => t.FindAll("[data-flutuante=lancar-saida]").Count == 0);
            Esperar(t, () => t.FindAll("tr[data-lancamento=saida]").Count == antes + 1);
            t.FindAll("[data-confirmar-negativo]").Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Caixa_por_dia_so_tem_o_saldo_no_fim_do_dia_com_o_saldo_ligado(bool saldoLigado)
    {
        if (!saldoLigado) DesligarOSaldo();
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var r = await Services.GetRequiredService<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios>()
            .GerarAsync(new CDML.Aplicacao.Analise.Relatorios.PedidoDeRelatorio(CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio.Financeiro, hoje.AddDays(1 - hoje.Day), hoje));
        var caixa = r.Tabelas.Single(x => x.Titulo == "Caixa por dia");
        var esperadas = saldoLigado ? new[] { "Dia", "Entrou", "Saiu", "Diferença", "Saldo no fim do dia" } : ["Dia", "Entrou", "Saiu", "Diferença"];
        caixa.Colunas.Select(c => c.Rotulo).Should().Equal(esperadas);
        caixa.Linhas.Should().NotBeEmpty().And.OnlyContain(l => l.Count == esperadas.Length, "cada linha com uma célula por coluna");
    }

    /// <summary>
    /// v99 (Chefe, véspera dos recebimentos reais): no motor, a leitura do recurso que falha vale como LIGADO, o padrão de todo
    /// recurso. A saída e o relatório nunca falham por isso; o cancelamento continua subindo.
    /// </summary>
    [Fact]
    public async Task No_motor_a_leitura_que_falha_vale_ligado_e_o_cancelamento_sobe()
    {
        (await RecursoNoMotor.LigadoAsync(null, CatalogoDeRecursos.SaldoEmContas, default)).Should().BeTrue("sem o serviço, o padrão");
        (await RecursoNoMotor.LigadoAsync(new RecursosQueFalham(), CatalogoDeRecursos.SaldoEmContas, default)).Should().BeTrue("a falha vale o padrão");
        (await RecursoNoMotor.LigadoAsync(new RecursosDesligados([CatalogoDeRecursos.SaldoEmContas]), CatalogoDeRecursos.SaldoEmContas, default)).Should().BeFalse("controle: desligado é desligado");
        var cancelar = () => RecursoNoMotor.LigadoAsync(new RecursosQueFalham(new OperationCanceledException()), CatalogoDeRecursos.SaldoEmContas, default);
        await cancelar.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Com_a_leitura_do_recurso_falhando_a_saida_e_o_relatorio_seguem_como_ligado()
    {
        Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos>(_ => new RecursosQueFalham()));
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var r = await Services.GetRequiredService<CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios>()
            .GerarAsync(new CDML.Aplicacao.Analise.Relatorios.PedidoDeRelatorio(CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio.Financeiro, hoje.AddDays(1 - hoje.Day), hoje));
        r.Tabelas.Single(x => x.Titulo == "Caixa por dia").Colunas.Select(c => c.Rotulo).Should().Contain("Saldo no fim do dia");

        var t = AbrirEntradasESaidas();
        t.FindAll("[data-numero=saldo]").Should().ContainSingle("a tela também fica como ligada");
        NaFila(t, () => t.Find("[data-acao=lancar-saida]").Click());
        Esperar(t, () => t.FindAll("#ls-valor").Count == 1 && t.FindAll("#ls-categoria").Count == 1);
        NaFila(t, () => t.Find("#ls-valor").Change("5.000,00"));
        NaFila(t, () => t.Find("#ls-motivo").Input("Retirada grande (teste)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-saida]").Click());
        Esperar(t, () => t.FindAll("[data-confirmar-negativo]").Count == 1);
        t.FindAll("[data-flutuante=lancar-saida] [role=alert], [data-flutuante=lancar-saida] .aviso--erro").Should().BeEmpty("a falha da leitura não vira erro na tela");
    }

    private sealed class RecursosQueFalham(Exception? erro = null) : IServicoDeRecursos
    {
        private Exception Erro => erro ?? new InvalidOperationException("banco fora (teste)");

        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromException<bool>(Erro);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => Task.FromException<bool>(Erro);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromException<IReadOnlySet<string>>(Erro);
    }

    private sealed class RecursosDesligados(string[] desligados) : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(!desligados.Contains(chave));

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(desligados.ToHashSet());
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
