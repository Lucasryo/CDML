using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Design;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// "O corpo no tempo" na tela (v111): as datas com regiões avaliadas no mapa do corpo, ver o mapa de uma data (só leitura), comparar
/// duas (novo, resolvido, sem registro, continua, com sinal e palavra além da cor) e o toque na lista que escolhe a região no mapa.
/// A regra é do núcleo (CorpoNoTempoTests e ConsultorioNoBancoTests.CorpoNoTempo). Dados fictícios.
/// </summary>
public class CorpoNoTempoTelaTests : ContextoDasTelas
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    public CorpoNoTempoTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    private static AchadoPorRegiaoNaTela Achado(string regiao, EstadoDaRegiao estado, DateTimeOffset em, LadoDoCorpo? lado = null)
    {
        var r = RegioesDoCorpo.Achar(regiao)!;
        return new AchadoPorRegiaoNaTela(Guid.NewGuid(), r.Chave, r.Nome, r.Ordem, "Achado fictício.", lado, estado, null, "Dra. Lívia Moraes", em);
    }

    private static readonly DateTimeOffset Dia3 = new(2026, 11, 3, 10, 0, 0, Brasilia);
    private static readonly DateTimeOffset Dia12 = new(2026, 11, 12, 10, 0, 0, Brasilia);
    private static readonly Guid Antigo = Guid.NewGuid();

    private static AtendimentoNaTela Aberto(params AchadoPorRegiaoNaTela[] achados) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Paciente Fictício", 40, "Dra. Lívia Moraes", new DateOnly(2026, 11, 12), "Consulta", true, null,
            SituacaoDoAtendimentoClinico.EmAtendimento, Dia12, Dia12, null, null, null, SinaisVitais.Nenhum, null, null, null, [], [], [], [], [], true, Achados: achados);

    private static EvolucaoNoMapa[] UmaEvolucaoAntiga() =>
    [
        new(Antigo, Dia3, "Dra. Lívia Moraes", "Retorno",
        [
            Achado("carotidas", EstadoDaRegiao.Acompanhar, Dia3, LadoDoCorpo.Esquerdo), Achado("figado", EstadoDaRegiao.Alterado, Dia3),
            Achado("estomago", EstadoDaRegiao.Acompanhar, Dia3),
        ]),
    ];

    private static AtendimentoNaTela Hoje() => Aberto(
        Achado("carotidas", EstadoDaRegiao.SemAlteracao, Dia12, LadoDoCorpo.Esquerdo), Achado("pulmoes", EstadoDaRegiao.Alterado, Dia12, LadoDoCorpo.Direito),
        Achado("estomago", EstadoDaRegiao.Alterado, Dia12));

    [Fact]
    public void Sem_marcacao_anterior_o_controle_nao_aparece()
    {
        var t = RenderComponent<CorpoNoTempoNoMapa>(p => p.Add(x => x.Atendimento, Hoje()));
        t.WaitForAssertion(() => t.Markup.Trim().Should().BeEmpty());

        var comVazia = RenderComponent<CorpoNoTempoNoMapa>(p => p.Add(x => x.Atendimento, Hoje())
            .Add(x => x.Evolucoes, [new EvolucaoNoMapa(Antigo, Dia3, "Dra. Lívia Moraes", null, [])]));
        comVazia.FindAll("[data-corpo-no-tempo]").Should().BeEmpty("evolução sem região avaliada não é data do mapa");
    }

    [Fact]
    public void As_datas_mostram_o_mapa_de_cada_dia_e_a_comparacao_lista_os_tres_estados_com_sinal_e_palavra()
    {
        var vistos = new List<Guid?>();
        var focadas = new List<string>();
        Guid? vista = null;
        var t = RenderComponent<CorpoNoTempoNoMapa>(p => p.Add(x => x.Atendimento, Hoje()).Add(x => x.Evolucoes, UmaEvolucaoAntiga())
            .Add(x => x.OnVer, (Guid? id) => { vistos.Add(id); vista = id; }).Add(x => x.OnFocar, (string r) => focadas.Add(r)));
        Esperar(t, () => t.FindAll("[data-dia-do-corpo]").Count == 2);
        t.FindAll("[data-dia-do-corpo]").Select(b => b.TextContent.Trim()).Should().Equal("03/11/2026", "12/11/2026 · este atendimento");
        t.FindAll("[data-dia-do-corpo]").Select(b => b.GetAttribute("aria-pressed")).Should().Equal("false", "true");
        t.FindAll("[data-comparacao]").Should().BeEmpty("a comparação só abre quando a pessoa pede");

        // Um toque na data antiga pede o mapa daquele dia; o hospedeiro devolve a vista e o botão fica marcado.
        NaFila(t, () => t.FindAll("[data-dia-do-corpo]")[0].Click());
        vistos.Should().Equal(Antigo);
        t.SetParametersAndRender(p => p.Add(x => x.Vista, vista));
        t.FindAll("[data-dia-do-corpo]").Select(b => b.GetAttribute("aria-pressed")).Should().Equal("true", "false");
        NaFila(t, () => t.FindAll("[data-dia-do-corpo]")[1].Click());
        vistos.Should().Equal(Antigo, null);
        t.SetParametersAndRender(p => p.Add(x => x.Vista, vista));

        NaFila(t, () => t.Find("[data-acao=comparar-datas]").Click());
        Esperar(t, () => t.FindAll("[data-comparacao]").Count == 1);
        t.Find("[data-acao=comparar-datas]").GetAttribute("aria-expanded").Should().Be("true");
        t.Find("[data-resumo-da-comparacao]").TextContent.Should().Be("De 03/11/2026 para 12/11/2026: 1 novo · 1 resolvido · 1 sem registro · 1 continua.");
        var linhas = t.FindAll("[data-regiao-comparada]");
        linhas.Select(l => (l.GetAttribute("data-regiao-comparada"), l.GetAttribute("data-mudanca"))).Should().Equal(
            ("carotidas", "sumiu"), ("pulmoes", "apareceu"), ("figado", "sem-registro"), ("estomago", "continua"));
        linhas.Select(l => l.QuerySelector(".forte")!.TextContent).Should().Equal(
            "Resolvido: Carótidas (esquerdo)", "Novo desde 03/11: Pulmões (direito)", "Sem registro em 12/11: Fígado", "Continua: Estômago");
        // Acessibilidade: o estado está na forma do sinal e na palavra do selo, não só na cor.
        linhas.Select(l => l.QuerySelector(".corpo-tempo__marca")!.TextContent).Should().Equal("✓", "+", "?", "=");
        linhas[2].QuerySelector(".corpo-tempo__marca")!.ClassList.Should().Contain("corpo-tempo__marca--sem-registro").And.NotContain("corpo-tempo__marca--sumiu",
            "sem registro não leva o visto verde do resolvido");
        linhas.Select(l => l.QuerySelector("[data-selo]")!.TextContent).Should().Equal("Resolvido", "Novo", "Sem registro", "Continua");
        linhas[3].TextContent.Should().Contain("Acompanhar → Alterado");
        linhas[2].TextContent.Should().Contain("Alterado → Não avaliada");
        vistos.Should().Equal([Antigo, null], "o mapa já estava na data mais nova das duas");

        NaFila(t, () => t.Find("[data-regiao-comparada=pulmoes]").Click());
        focadas.Should().Equal("pulmoes");
        t.Find("[data-regiao-comparada=pulmoes]").GetAttribute("aria-pressed").Should().Be("true", "sem o 3D, a linha tocada fica destacada na lista");

        NaFila(t, () => t.Find("[data-acao=comparar-datas]").Click());
        t.FindAll("[data-comparacao]").Should().BeEmpty();
    }

    [Fact]
    public async Task Trocar_o_De_e_o_Para_nunca_deixa_a_comparacao_sem_par_e_leva_o_mapa_a_data_mais_nova()
    {
        var meio = Guid.NewGuid();
        var dia7 = new DateTimeOffset(2026, 11, 7, 10, 0, 0, Brasilia);
        EvolucaoNoMapa[] evolucoes = [.. UmaEvolucaoAntiga(), new(meio, dia7, "Dra. Lívia Moraes", null, [Achado("figado", EstadoDaRegiao.Acompanhar, dia7)])];
        var vistos = new List<Guid?>();
        var t = RenderComponent<CorpoNoTempoNoMapa>(p => p.Add(x => x.Atendimento, Hoje()).Add(x => x.Evolucoes, evolucoes).Add(x => x.OnVer, (Guid? id) => vistos.Add(id)));
        Esperar(t, () => t.FindAll("[data-dia-do-corpo]").Count == 3);
        NaFila(t, () => t.Find("[data-acao=comparar-datas]").Click());
        Esperar(t, () => t.FindAll("[data-comparacao]").Count == 1);
        t.Find("[data-resumo-da-comparacao]").TextContent.Should().StartWith("De 07/11/2026 para 12/11/2026", "abre comparando o atendimento da tela com a data anterior");

        var campos = t.FindComponents<CampoEscolha>();
        campos.Should().HaveCount(2);
        campos[0].Instance.Opcoes.Select(o => o.Rotulo).Should().Equal("12/11/2026", "07/11/2026", "03/11/2026");
        // "Para" passa a ser 03/11 e "De" 07/11: a comparação se ordena sozinha e o mapa vai para a mais nova das duas (07/11).
        await t.InvokeAsync(() => campos[1].Instance.ValorChanged.InvokeAsync(Antigo.ToString()));
        Esperar(t, () => t.Find("[data-resumo-da-comparacao]").TextContent.StartsWith("De 03/11/2026 para 07/11/2026", StringComparison.Ordinal));
        vistos.Should().Equal(meio);
        t.FindAll("[data-regiao-comparada]").Select(l => l.QuerySelector(".forte")!.TextContent).Should().Equal(
            "Sem registro em 07/11: Carótidas (esquerdo)", "Continua: Fígado", "Sem registro em 07/11: Estômago");

        // Escolher no "De" a mesma data do "Para" troca uma pela outra.
        await t.InvokeAsync(() => campos[0].Instance.ValorChanged.InvokeAsync(Antigo.ToString()));
        Esperar(t, () => t.FindAll("[data-comparacao]").Count == 1);
        t.Find("[data-resumo-da-comparacao]").TextContent.Should().StartWith("De 03/11/2026 para 07/11/2026");
    }

    private async Task<Guid> AtendimentoAbertoAsync()
    {
        var fila = await Servico.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Servico.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    private IRenderedComponent<Atendimento> AbrirOMapa(Guid id)
    {
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]").Count == 3);
        NaFila(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]")[1].Click());
        Esperar(t, () => t.FindAll("[data-mapa-do-corpo]").Count == 1);
        return t;
    }

    [Fact]
    public async Task No_mapa_do_atendimento_a_data_antiga_abre_so_leitura_e_o_toque_na_comparacao_escolhe_a_regiao()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("carotidas", "Sopro carotídeo.", LadoDoCorpo.Esquerdo, EstadoDaRegiao.Alterado))).Ok.Should().BeTrue();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pele", "Lesão a acompanhar com foto.", LadoDoCorpo.Direito, EstadoDaRegiao.Acompanhar))).Ok.Should().BeTrue();
        var t = AbrirOMapa(id);
        // A prévia traz duas evoluções antigas com exame por região (há 90 e há 41 dias); a terceira data é a deste atendimento.
        Esperar(t, () => t.FindAll("[data-dia-do-corpo]").Count == 3);
        t.FindAll("[data-dia-do-corpo]")[2].GetAttribute("data-dia-atual").Should().Be("sim");
        t.FindAll("[data-credito]").Should().ContainSingle().Which.TextContent.Should().Contain("CC BY-SA 2.1 JP", "o crédito do modelo 3D continua na tela");

        // A data mais antiga: as cores daquele dia, sem avaliar nem lançar; "Voltar ao de hoje" devolve o mapa de hoje.
        NaFila(t, () => t.FindAll("[data-dia-do-corpo]")[0].Click());
        Esperar(t, () => t.FindAll("[data-historico-no-mapa]").Count == 1);
        t.Find("[data-regiao=carotidas] .regiao-ponto").ClassList.Should().Contain("regiao-ponto--achado", "há 90 dias a carótida estava em acompanhar");
        NaFila(t, () => t.Find("[data-regiao=carotidas]").Click());
        t.FindAll("[data-acao=avaliar-regiao]").Should().BeEmpty("o mapa de outro dia é só leitura");
        NaFila(t, () => t.Find("[data-acao=voltar-ao-de-hoje]").Click());
        Esperar(t, () => t.FindAll("[data-historico-no-mapa]").Count == 0);
        t.Find("[data-regiao=carotidas] .regiao-ponto").ClassList.Should().Contain("regiao-ponto--alterado");
        t.FindAll("[data-acao=avaliar-regiao]").Should().NotBeEmpty();

        // Comparar a data mais antiga com hoje: a carótida continua; a pele é nova, e o toque nela troca o filtro e escolhe a região.
        NaFila(t, () => t.Find("[data-acao=comparar-datas]").Click());
        Esperar(t, () => t.FindAll("[data-comparacao]").Count == 1);
        var campos = t.FindComponents<CampoEscolha>().Where(c => c.Instance.Id is "ct-de" or "ct-para").ToList();
        await t.InvokeAsync(() => campos[0].Instance.ValorChanged.InvokeAsync(campos[0].Instance.Opcoes[^1].Valor));
        Esperar(t, () => t.FindAll("[data-regiao-comparada=carotidas][data-mudanca=continua]").Count == 1);
        t.Find("[data-regiao-comparada=pele]").GetAttribute("data-mudanca").Should().Be("apareceu");
        t.FindAll("[data-historico-no-mapa]").Should().BeEmpty("o mapa fica na data mais nova das duas, que é a de hoje");
        NaFila(t, () => t.Find("[data-regiao-comparada=pele]").Click());
        Esperar(t, () => t.FindAll("[data-regiao-escolhida=pele]").Count == 1);
        t.Find("[data-filtro-mapa=pele]").GetAttribute("aria-pressed").Should().Be("true");
    }

    [Fact]
    public async Task O_mapa_de_uma_data_antiga_mostra_o_estado_do_adendo_igual_a_comparacao()
    {
        var id = await AtendimentoAbertoAsync();
        var atendimento = (await Servico.AtendimentoAsync(id))!;
        // Naquele dia o estômago foi assinado sem alteração e, à tarde, um adendo corrigiu para alterado.
        var tarde = Dia3.AddHours(6);
        var assinado = Achado("estomago", EstadoDaRegiao.SemAlteracao, Dia3);
        var adendo = Achado("estomago", EstadoDaRegiao.Alterado, tarde) with { Achado = "Dor à palpação do epigástrio.", Adendo = true };
        var antiga = new EvolucaoNoMapa(Antigo, Dia3, "Dra. Lívia Moraes", "Retorno", [assinado, adendo]);
        CorpoNoTempo.Marcadas(antiga.Achados).Should().Equal(["estomago"], "a comparação lê o adendo");

        var t = RenderComponent<MapaDoCorpo>(p => p.Add(x => x.Atendimento, atendimento).Add(x => x.Historico, antiga));
        Esperar(t, () => t.FindAll("[data-historico-no-mapa]").Count == 1);
        t.Find("[data-regiao=estomago] .regiao-ponto").ClassList.Should().Contain("regiao-ponto--alterado", "a lista da data pinta o adendo, não o assinado");
        t.Find("[data-regiao=estomago]").TextContent.Should().Contain("Alterado");
        NaFila(t, () => t.Find("[data-regiao=estomago]").Click());
        var detalhe = t.Find("[data-regiao-escolhida=estomago]");
        detalhe.QuerySelector("[data-achado]")!.TextContent.Should().Contain("Dor à palpação do epigástrio.");
        detalhe.QuerySelector("[data-selo]")!.TextContent.Should().Be("Alterado");
        detalhe.QuerySelectorAll("[data-marca-adendo]").Should().ContainSingle("o detalhe diz que é adendo");
        t.Find("[data-mapa-parado] [data-ponto=estomago]").ClassList.Should().Contain("regiao-ponto--alterado", "o corpo (a imagem parada, sem WebGL) também");
    }

    [Fact]
    public async Task Com_o_recurso_desligado_o_mapa_fica_como_antes_sem_a_linha_do_tempo()
    {
        var id = await AtendimentoAbertoAsync();
        ResponderSimATudo();
        VerComoMaster();
        var recursos = RenderComponent<CDML.Web.Telas.Configuracao.Recursos>();
        Esperar(recursos, () => recursos.FindAll($"[data-interruptor='{RecursosDoCorpoNoTempo.CorpoNoTempo}']").Count == 1);
        NaFila(recursos, () => recursos.Find($"[data-interruptor='{RecursosDoCorpoNoTempo.CorpoNoTempo}']").Click());
        Esperar(recursos, () => recursos.Find($"[data-interruptor='{RecursosDoCorpoNoTempo.CorpoNoTempo}']").GetAttribute("aria-checked") == "false");

        VerComoProfissional();
        var t = AbrirOMapa(id);
        Esperar(t, () => t.FindAll("[data-regiao]").Count > 0);
        t.FindAll("[data-corpo-no-tempo]").Should().BeEmpty();
        t.FindAll("[data-filtro-mapa]").Should().HaveCount(4, "o mapa do corpo segue inteiro");
    }
}
