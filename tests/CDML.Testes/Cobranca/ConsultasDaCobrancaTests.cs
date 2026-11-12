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
        painel.Faixas.Select(f => f.Valor).Should().Equal(100m, 200m, 300m, 400m);
        painel.Faixas.Select(f => f.Nome).Should().Equal("1 a 30 dias", "31 a 60 dias", "61 a 90 dias", "Mais de 90 dias");
        painel.PorDevedor.Should().HaveCount(2);
        var bruno = painel.PorDevedor[0];
        bruno.Nome.Should().Be("Bruno Fictício");
        bruno.Valor.Should().Be(700m);
        bruno.Faixa.Should().Be("Mais de 90 dias");
        bruno.PausadaAte.Should().Be(D(20));

        (await c.Consultas.InadimplenciaAsync(null)).Total.Should().Be(1050m, "com origem nula entra o convênio");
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
