using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Dominio.Cobranca;
using FluentAssertions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

public class ConsultasDaCobrancaTests
{
    [Fact]
    public async Task Inadimplencia_separa_por_faixa_e_por_devedor_so_com_o_vencido()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.AddRange([
            Parcela(D(1), 100m),                    // 7 dias
            Parcela(D(1, 2), 200m),                 // 35 dias
            Parcela(D(5, 1), 300m, Bruno, "Bruno Fictício"),  // 62 dias
            Parcela(D(1, 11).AddYears(-1), 400m, Bruno, "Bruno Fictício"), // 01/11/2026: 127 dias
            Parcela(D(11), 999m),                   // a vencer: fora
            Parcela(D(2), 50m, ConvenioX, "Convênio Fictício", origem: OrigemDoTitulo.Convenio)
        ]);
        await c.Acoes.RegistrarPromessaAsync(Bruno, D(20), null);

        var painel = await c.Consultas.InadimplenciaAsync();

        painel.Total.Should().Be(1000m);
        painel.Faixas.Select(f => f.Valor).Should().Equal(0m, 100m, 0m, 200m, 700m);
        painel.Faixas.Select(f => f.Nome).Should().Equal("1 a 5 dias", "6 a 15 dias", "16 a 30 dias", "31 a 60 dias", "Acima de 60 dias");
        painel.PorDevedor.Should().HaveCount(2);
        var bruno = painel.PorDevedor[0];
        bruno.Nome.Should().Be("Bruno Fictício");
        bruno.Valor.Should().Be(700m);
        bruno.Faixa.Should().Be("Acima de 60 dias");
        bruno.PausadaAte.Should().Be(D(20));

        (await c.Consultas.InadimplenciaAsync(null)).Total.Should().Be(1050m, "com origem nula entra o convênio");
    }

    [Fact]
    public async Task Faixas_vem_da_configuracao_do_gestor_ou_do_parametro()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.AddRange([Parcela(D(1), 100m), Parcela(D(1, 2), 200m), Parcela(D(5, 1), 300m)]); // 7, 35 e 62 dias
        var configuradas = new FaixasConfiguradas(new FaixasDeAtraso([30, 90]));
        var consultas = new ConsultasDaCobranca(c.Repositorio, c.Titulos, c.Clinica, c.Email, c.Calendario, c.Relogio, configuradas);

        var daConfiguracao = await consultas.InadimplenciaAsync();
        var doParametro = await consultas.InadimplenciaAsync(faixas: new FaixasDeAtraso([10]));

        daConfiguracao.Faixas.Select(f => (f.Nome, f.Valor)).Should().Equal(("1 a 30 dias", 100m), ("31 a 90 dias", 500m), ("Acima de 90 dias", 0m));
        doParametro.Faixas.Select(f => (f.Nome, f.Valor)).Should().Equal(("1 a 10 dias", 100m), ("Acima de 10 dias", 500m));
    }

    [Fact]
    public void Rotulos_das_faixas_iguais_aos_do_financeiro()
    {
        new FaixasDeAtraso([1, 5, 6]).Faixas.Select(f => f.Nome).Should().Equal("1 dia", "2 a 5 dias", "6 dias", "Acima de 6 dias");
        FaixasDeAtraso.Padrao.Faixas.Select(f => f.Nome).Should().Equal("1 a 5 dias", "6 a 15 dias", "16 a 30 dias", "31 a 60 dias", "Acima de 60 dias");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0,5")]
    [InlineData("5,5")]
    [InlineData("15,5")]
    public void Faixas_invalidas_sao_recusadas_com_frase_clara(string limites)
    {
        var numeros = limites.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture));
        FluentActions.Invoking(() => new FaixasDeAtraso(numeros)).Should().Throw<RegraDaCobrancaException>().WithMessage("*limites*");
    }

    private sealed class FaixasConfiguradas(FaixasDeAtraso faixas) : IFaixasDeAtrasoDaClinica
    {
        public Task<FaixasDeAtraso> ObterAsync(CancellationToken ct = default) => Task.FromResult(faixas);
    }

    [Fact]
    public async Task Cada_devedor_mostra_a_proxima_etapa_prevista_ou_o_motivo()
    {
        var carlos = Guid.NewGuid();
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.AddRange([
            Parcela(D(1), 100m),                                              // Ana: +5 = sáb 06/03 → hoje, seg 08/03
            Parcela(D(1, 2), 200m, Bruno, "Bruno Fictício"),                  // Bruno: todas as etapas já passaram
            Parcela(D(1, 11).AddYears(-1), 300m, carlos, "Carlos Fictício")   // Carlos: atraso antigo, nada à frente
        ]);

        (await c.Consultas.InadimplenciaAsync()).PorDevedor.Should().OnlyContain(d => d.ProximaEtapa.Motivo == "A régua está desligada.");

        await c.LigarReguaAsync();
        await c.Acoes.RegistrarPromessaAsync(Bruno, D(19), "Paga dia 19");
        var painel = await c.Consultas.InadimplenciaAsync();

        var ana = painel.PorDevedor.Single(d => d.DevedorId == Ana).ProximaEtapa;
        ana.Should().Be(new ProximaEtapaPrevista(D(8), "Primeiro aviso", CanalDeCobranca.TarefaWhatsApp, null));

        var bruno = painel.PorDevedor.Single(d => d.DevedorId == Bruno).ProximaEtapa;
        bruno.Dia.Should().Be(D(22), "a promessa vence na sexta 19; o aviso sai no próximo dia útil");
        bruno.Etapa.Should().Be("Promessa vencida");
        bruno.Canal.Should().Be(CanalDeCobranca.AvisoInterno);

        var semEtapa = painel.PorDevedor.Single(d => d.DevedorId == carlos).ProximaEtapa;
        semEtapa.Existe.Should().BeFalse();
        semEtapa.Motivo.Should().Contain("Nenhuma etapa da régua nos próximos 60 dias");
    }

    [Fact]
    public async Task Proximos_envios_simulam_sete_dias_sem_gravar_nada()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8), feriados: D(10));
        c.Titulos.Parcelas.Add(Parcela(D(12), 300m)); // −3 = 09/03; 0 = 12/03

        var simulacao = await c.Consultas.ProximosEnviosAsync(7);

        simulacao.ReguaLigada.Should().BeFalse("simula mesmo desligada, para o gestor ver antes de ligar");
        simulacao.Envios.Select(e => (e.Dia, e.Etapa, e.Canal)).Should().Equal(
            (D(9), "Lembrete", CanalDeCobranca.Email),
            (D(12), "No dia", CanalDeCobranca.Email));
        c.Memoria.Envios.Should().BeEmpty();
    }

    [Fact]
    public async Task Proximos_envios_mostram_quem_fica_de_fora_e_por_que()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.Add(Parcela(D(12)));
        await c.Acoes.RegistrarPausaAPedidoAsync(Ana, D(11), "Pediu para falar depois");

        var simulacao = await c.Consultas.ProximosEnviosAsync(7);

        simulacao.Envios.Should().ContainSingle().Which.Dia.Should().Be(D(12));
        simulacao.ForaDaRegua.Should().Contain(f => f.Dia == new DateOnly(2027, 3, 9) && f.Motivo.Contains("a pedido do paciente"));
    }

    [Fact]
    public async Task Historico_do_devedor_traz_envios_pausas_e_opt_out()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        c.Titulos.Parcelas.Add(Parcela(D(11)));
        await c.LigarReguaAsync();
        await c.Executor.ExecutarCicloAsync();
        await c.Acoes.RegistrarPromessaAsync(Ana, D(9), "Promete pagar");
        await c.Acoes.RegistrarRecusaDeContatoAsync(Ana, null);

        var historico = await c.Consultas.HistoricoDoDevedorAsync(Ana);

        historico.Envios.Should().ContainSingle().Which.SituacaoRotulo.Should().Be("Enviado");
        historico.Envios[0].Texto.Should().Contain("R$ 200,00");
        historico.Pausas.Should().ContainSingle().Which.EmVigor.Should().BeTrue();
        historico.PediuParaNaoReceber.Should().BeTrue();
    }

    [Fact]
    public async Task Eficacia_credita_o_pagamento_a_ultima_etapa_enviada_antes_dele()
    {
        var c = new Cenario(RelogioFalso.Em(2027, 3, 8));
        var lembrada = Parcela(D(11), 300m);
        var outra = Parcela(D(11), 500m, Bruno, "Bruno Fictício", email: "bruno@exemplo.invalid");
        c.Titulos.Parcelas.AddRange([lembrada, outra]);
        await c.LigarReguaAsync();
        await c.Executor.ExecutarCicloAsync();       // lembrete para os dois
        c.Titulos.Pagar(lembrada.ParcelaId, D(10));   // Ana pagou depois do lembrete

        var eficacia = await c.Consultas.EficaciaAsync(D(1), D(31));

        var lembrete = eficacia.Single(e => e.Dias == -3);
        lembrete.Envios.Should().Be(2);
        lembrete.ParcelasCobradas.Should().Be(2);
        lembrete.ParcelasPagasDepois.Should().Be(1);
        lembrete.ValorCobrado.Should().Be(800m);
        lembrete.ValorRecebidoDepois.Should().Be(300m);
        lembrete.PercentualPago.Should().Be(50m);
    }
}
