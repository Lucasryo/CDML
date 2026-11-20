using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// Mapa do corpo, fase 2 (dono, 20/11/2026): o tipo de exame do cadastro liga o exame a uma região (e, quando dá número, à série
/// com a linha de referência); o último exame da região é o resultado mais novo ou, sem ele, o pedido; as evoluções antigas
/// acendem as regiões avaliadas naquele dia. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    /// <summary>O eco e o Doppler pelo cadastro de verdade (Configuração › Especialidades e exames), já ligados ao mapa.</summary>
    private static async Task<(Guid Eco, Guid Doppler)> ExamesNoMapaAsync(Cenario c)
    {
        c.A.Usuario.Entrar("Gerente Exemplo", [PermissoesDasEspecialidades.Configurar]);
        var marcacao = c.A.Servico<IServicoDaMarcacao>();
        var eco = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Ecocardiograma", TipoDeAgendamento.Exame, 30, null, null, null,
            Mapa: new ExameNoMapaDoCorpo("coracao", "FE", "%", 54m, true)));
        eco.Sucesso.Should().BeTrue(eco.Mensagem);
        var doppler = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Doppler de carótidas", TipoDeAgendamento.Exame, 30, null, null, null,
            Mapa: new ExameNoMapaDoCorpo("carotidas")));
        doppler.Sucesso.Should().BeTrue(doppler.Mensagem);
        return (eco.Valor, doppler.Valor);
    }

    [FatoComBanco]
    public async Task O_exame_do_cadastro_aparece_na_regiao_com_a_serie_e_o_pedido_sem_resultado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (eco, doppler) = await ExamesNoMapaAsync(c);
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        var pedido = await Atos(a).PedirExameAsync(id, new PedidoDeExameInformado(doppler, null, "Sopro carotídeo"));
        pedido.Sucesso.Should().BeTrue(pedido.Mensagem);
        foreach (var (meses, fe) in new[] { (-20, 58m), (-8, 64m), (-14, 61m) })
        {
            var r = await Atos(a).RegistrarResultadoAsync(id, new ResultadoInformado(eco, Hoje.AddMonths(meses), fe, $"FE {fe} %.", "Dr. Exemplo (fictício)"));
            r.Sucesso.Should().BeTrue(r.Mensagem);
        }

        var mapa = (await Leituras(a).MapaDoPacienteAsync(id))!;
        var coracao = mapa.UltimoDe("coracao")!;
        (coracao.Exame, coracao.Data, coracao.Valor, coracao.Autor, coracao.SoPedido).Should().Be(("Ecocardiograma", Hoje.AddMonths(-8), 64m, "Dr. Exemplo (fictício)", false));
        mapa.UltimoDe("carotidas")!.SoPedido.Should().BeTrue("o pedido de exame que já existe aparece na região do tipo");
        var serie = mapa.SeriesDe("coracao").Should().ContainSingle().Subject;
        serie.Pontos.Select(p => p.Valor).Should().Equal([58m, 61m, 64m], "em ordem de data, não de lançamento");
        (serie.Referencia, serie.ReferenciaEhMinima, serie.ForaDaReferencia).Should().Be((54m, true, false));
        mapa.Tipos.Select(t => t.Nome).Should().Equal("Doppler de carótidas", "Ecocardiograma");
        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "consultorio.resultado-de-exame").Select(r => r.Resumo).ToListAsync())
            .Should().HaveCount(3).And.NotContain(r => r.Contains("FE", StringComparison.Ordinal), "a trilha diz o exame e a data, nunca o valor");
    }

    [FatoComBanco]
    public async Task Lancar_resultado_recusa_tudo_de_uma_vez_e_Master_nao_lanca()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (eco, doppler) = await ExamesNoMapaAsync(c);
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        var ruim = await Atos(a).RegistrarResultadoAsync(id, new ResultadoInformado(doppler, Hoje.AddDays(1), 10m, " "));
        ruim.Erros.Select(e => e.Campo).Should().BeEquivalentTo(["realizadoEm", "resumo", "valor"], $"data no futuro, sem leitura e valor num exame sem medida ({ruim.Mensagem})");

        a.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());
        (await Atos(a).RegistrarResultadoAsync(id, new ResultadoInformado(eco, Hoje, 60m, "FE 60 %."))).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);
        (await a.Banco().Set<ResultadoDeExame>().CountAsync()).Should().Be(0);
        (await Leituras(a).MapaDoPacienteAsync(id)).Should().NotBeNull("Master lê o mapa");
    }

    [FatoComBanco]
    public async Task A_evolucao_antiga_traz_as_regioes_avaliadas_naquele_dia()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag1 = await ChegouAsync(c, 11);
        Dra(c);
        var antigo = (await Atos(a).IniciarAsync(ag1)).Valor;
        (await Atos(a).AvaliarRegiaoAsync(antigo, new AvaliacaoDaRegiao("carotidas", "Sopro carotídeo leve.", LadoDoCorpo.Esquerdo, EstadoDaRegiao.Acompanhar))).Sucesso.Should().BeTrue();
        (await Atos(a).AvaliarRegiaoAsync(antigo, new AvaliacaoDaRegiao("cerebro", "Sem déficit neurológico focal.", null, EstadoDaRegiao.SemAlteracao))).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(antigo, Evolucao())).Sucesso.Should().BeTrue();

        var ag2 = await ChegouAsync(c, 15);
        Dra(c);
        var hoje = (await Atos(a).IniciarAsync(ag2)).Valor;
        (await Atos(a).AvaliarRegiaoAsync(hoje, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, EstadoDaRegiao.Acompanhar))).Sucesso.Should().BeTrue();

        var mapa = (await Leituras(a).MapaDoPacienteAsync(hoje))!;
        var ev = mapa.Evolucoes.Should().ContainSingle("a de hoje não entra no histórico").Subject;
        ev.AtendimentoId.Should().Be(antigo);
        ev.Achados.Select(x => (x.Regiao, x.Estado)).Should().Equal([("cerebro", EstadoDaRegiao.SemAlteracao), ("carotidas", EstadoDaRegiao.Acompanhar)], "na ordem do corpo");
        mapa.Exames.Should().BeEmpty("sem exame ligado ao mapa no cadastro");
    }
}
