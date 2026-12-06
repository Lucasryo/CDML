using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// O mapa do corpo na tela (dono, 20/11/2026): a aba ao lado do atendimento, "Avaliar esta região" no pop-out com as frases
/// prontas, o exame por região na evolução e na folha A4. Master só lê. A regra é do núcleo (ConsultorioNoBancoTests.MapaDoCorpo).
/// </summary>
public class MapaDoCorpoTelaTests : ContextoDasTelas
{
    public MapaDoCorpoTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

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
    public async Task A_aba_do_mapa_avalia_a_regiao_com_frase_pronta_e_o_exame_fica_no_mapa_nao_na_escrita()
    {
        var id = await AtendimentoAbertoAsync();
        var t = AbrirOMapa(id);
        t.FindAll("[data-filtro-mapa]").Select(b => b.TextContent).Should().Equal("Corpo inteiro", "Cardio", "Abdome", "Pele");
        t.FindAll("[data-credito]").Should().ContainSingle().Which.TextContent.Should().Contain("CC BY-SA 2.1 JP");
        t.FindAll("[data-mapa-parado]").Should().ContainSingle("sem WebGL fica a imagem parada; a lista continua");

        NaFila(t, () => t.Find("[data-filtro-mapa=cardio]").Click());
        t.FindAll("[data-regiao]").Select(b => b.GetAttribute("data-regiao")).Should().Equal("carotidas", "coracao", "pulmoes");
        NaFila(t, () => t.Find("[data-regiao=pulmoes]").Click());
        NaFila(t, () => t.Find("[data-acao=avaliar-regiao]").Click());
        Esperar(t, () => t.FindAll("[data-frase]").Count > 0);
        t.Find("[data-campo-achado]").CompareDocumentPosition(t.Find("[data-frase]")).Should().HaveFlag(AngleSharp.Dom.DocumentPositions.Following, "as frases prontas ficam embaixo do Achado, como no protótipo");
        t.FindAll("#ar-lado-Direito").Should().NotBeEmpty("pulmões têm lado");

        NaFila(t, () => t.Find("[data-acao=salvar-regiao]").Click());
        Esperar(t, () => t.Markup.Contains("Escreva o achado ou escolha uma frase pronta.", StringComparison.Ordinal));
        NaFila(t, () => t.Find("[data-frase='Sibilos.']").Click());
        t.FindAll("#ar-estado [aria-checked=true]").Should().BeEmpty("o estado nasce em branco: nada pré-marcado");
        NaFila(t, () => t.Find("[data-acao=salvar-regiao]").Click());
        Esperar(t, () => t.Markup.Contains(AchadoPorRegiao.FraseSemEstado, StringComparison.Ordinal));
        t.FindAll("[data-frase]").Should().NotBeEmpty("sem estado, o pop-out fica aberto e nada é gravado");
        (await Servico.AtendimentoAsync(id))!.ExamePorRegiao.Should().BeEmpty();
        NaFila(t, () => t.Find("#ar-estado-Alterado").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-regiao]").Click());
        Esperar(t, () => t.FindAll("[data-frase]").Count == 0);
        t.Find("[data-regiao-escolhida=pulmoes] [data-achado]").TextContent.Should().Contain("Sibilos.");
        t.Find("[data-regiao=pulmoes] .regiao-ponto").ClassList.Should().Contain("regiao-ponto--alterado");

        // v116 (dono): o "Exame por região / Abrir o mapa do corpo" saiu da escrita da evolução; o avaliado fica no mapa (a aba
        // conta as regiões) e aparece na leitura do atendimento finalizado e na folha.
        NaFila(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]")[0].Click());
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count == 1);
        t.FindAll("[data-exame-por-regiao]").Should().BeEmpty("v116 (dono): fora da escrita da evolução");
        t.FindAll("[data-acao=abrir-mapa]").Should().BeEmpty();
        t.FindAll("[data-abas-do-atendimento] [role=tab]")[1].TextContent.Should().Contain("1", "a aba do mapa conta a região avaliada");
    }

    [Fact]
    public async Task Master_ve_o_mapa_mas_nao_avalia()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, EstadoDaRegiao.Acompanhar))).Ok.Should().BeTrue();
        VerComoMaster();
        var t = AbrirOMapa(id);
        NaFila(t, () => t.Find("[data-regiao=coracao]").Click());
        t.Find("[data-regiao-escolhida=coracao] [data-achado]").TextContent.Should().Contain("Sopro sistólico.");
        t.FindAll("[data-acao=avaliar-regiao]").Should().BeEmpty("Master e Gerente só leem");
        t.FindAll("[data-so-leitura]").Should().ContainSingle();
        Esperar(t, () => t.FindAll("[data-exames-da-regiao=coracao] [data-ultimo-exame]").Count == 1);
        t.FindAll("[data-acao=lancar-resultado]").Should().BeEmpty("Master lê os exames, não lança");
    }

    [Fact]
    public async Task A_folha_A4_tem_o_exame_fisico_por_regiao_com_o_mapa_numerado()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("rins", "Giordano positivo.", LadoDoCorpo.Direito, EstadoDaRegiao.Alterado, "Urina tipo 1."))).Ok.Should().BeTrue();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("cerebro", "Sem déficit neurológico focal.", null, EstadoDaRegiao.SemAlteracao))).Ok.Should().BeTrue();

        foreach (var parte in new string?[] { null, "evolucao" })
        {
            var folha = RenderComponent<FolhaDoAtendimento>(p => p.Add(x => x.Id, id).Add(x => x.Parte, parte));
            Esperar(folha, () => folha.FindAll("[data-parte=exame-por-regiao]").Count == 1);
            folha.FindAll("[data-parte=exame-por-regiao] li").Select(l => l.GetAttribute("data-achado-regiao")).Should().Equal("cerebro", "rins");
            folha.Find("[data-achado-regiao=rins]").TextContent.Should().Contain("Rins (direito)").And.Contain("Conduta: Urina tipo 1.");
            folha.Find("[data-ponto=cerebro]").TextContent.Should().Be("1");
            folha.Find("[data-ponto=rins]").TextContent.Should().Be("2");
            folha.Find("[data-ponto=rins]").ClassList.Should().Contain("regiao-ponto--alterado");
            folha.Find("[data-ponto=figado]").TextContent.Should().BeEmpty("região não avaliada fica sem número");
        }
    }
    [Fact]
    public async Task Com_o_recurso_desligado_a_aba_e_o_exame_por_regiao_somem()
    {
        var id = await AtendimentoAbertoAsync();
        ResponderSimATudo();
        VerComoMaster();
        var recursos = RenderComponent<CDML.Web.Telas.Configuracao.Recursos>();
        Esperar(recursos, () => recursos.FindAll($"[data-interruptor='{CatalogoDeRecursos.MapaDoCorpo}']").Count == 1);
        NaFila(recursos, () => recursos.Find($"[data-interruptor='{CatalogoDeRecursos.MapaDoCorpo}']").Click());
        Esperar(recursos, () => recursos.Find($"[data-interruptor='{CatalogoDeRecursos.MapaDoCorpo}']").GetAttribute("aria-checked") == "false");

        VerComoProfissional();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-evolucao]").Count == 1);
        t.FindAll("[data-abas-do-atendimento]").Should().BeEmpty();
        t.FindAll("[data-exame-por-regiao]").Should().BeEmpty();
    }
    [Fact]
    public async Task A_regiao_mostra_o_ultimo_exame_a_serie_com_referencia_e_lanca_resultado()
    {
        var id = await AtendimentoAbertoAsync();
        var t = AbrirOMapa(id);
        Esperar(t, () => t.FindAll("[data-exames-da-regiao=corpo]").Count == 1);
        t.Find("[data-exames-da-regiao=corpo] [data-serie=Glicemia]").TextContent.Should().Contain("162").And.Contain("acima da referência");
        t.Find("[data-regiao=coracao]").TextContent.Should().Contain("exame", "o ponto do órgão diz que tem exame e a data");

        NaFila(t, () => t.Find("[data-regiao=coracao]").Click());
        Esperar(t, () => t.FindAll("[data-exames-da-regiao=coracao] [data-ultimo-exame]").Count == 1);
        t.Find("[data-ultimo-exame]").TextContent.Should().Contain("Ecocardiograma").And.Contain("Dr. Paulo Nunes Fictício");
        var fe = t.Find("[data-serie=FE]");
        fe.TextContent.Should().Contain("64").And.Contain("dentro da referência").And.Contain("Referência 54");
        t.FindAll("[data-serie=FE] .serie__ponto").Should().HaveCount(3);
        t.FindAll("[data-serie=FE] .serie__referencia").Should().ContainSingle("a linha de referência");

        NaFila(t, () => t.Find("[data-exames-da-regiao=coracao] [data-acao=abrir-laudo]").Click());
        Esperar(t, () => t.FindAll("[data-laudo]").Count == 1);
        t.Find("[data-laudo]").TextContent.Should().Contain("Laudado por");
        NaFila(t, () => t.FindAll("button").First(b => b.TextContent.Trim() == "Fechar").Click());
        Esperar(t, () => t.FindAll("[data-laudo]").Count == 0);

        NaFila(t, () => t.Find("[data-exames-da-regiao=coracao] [data-acao=lancar-resultado]").Click());
        Esperar(t, () => t.FindAll("#lr-valor").Count == 1);
        NaFila(t, () => t.Find("[data-acao=salvar-resultado]").Click());
        Esperar(t, () => t.Markup.Contains("Diga a data do exame.", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#lr-data").Change("01/10/2026"));
        NaFila(t, () => t.Find("#lr-valor").Input("66"));
        NaFila(t, () => t.Find("#lr-resumo").Input("FE 66 %, normal."));
        NaFila(t, () => t.Find("[data-acao=salvar-resultado]").Click());
        Esperar(t, () => t.FindAll("[data-serie=FE] .serie__ponto").Count == 4);
    }

    [Fact]
    public async Task A_aba_Evolucoes_acende_as_regioes_do_dia_e_abre_no_mapa_so_leitura()
    {
        var id = await AtendimentoAbertoAsync();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]").Count == 3);
        NaFila(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]")[2].Click());
        Esperar(t, () => t.FindAll("[data-evolucao-antiga]").Count == 2);
        NaFila(t, () => t.FindAll("[data-evolucao-antiga]")[1].Click());
        Esperar(t, () => t.FindAll("[data-dia-escolhido]").Count == 1);
        t.FindAll("[data-achado-antigo]").Select(x => x.GetAttribute("data-achado-antigo")).Should().Equal("carotidas", "figado");
        t.Find("[data-dia-escolhido] [data-ponto=carotidas]").TextContent.Should().Be("1", "o mapa pequeno acende e numera as regiões daquele dia");

        NaFila(t, () => t.Find("[data-acao=ver-no-mapa-3d]").Click());
        Esperar(t, () => t.FindAll("[data-historico-no-mapa]").Count == 1);
        NaFila(t, () => t.Find("[data-regiao=carotidas]").Click());
        t.Find("[data-regiao-escolhida=carotidas] [data-achado]").TextContent.Should().Contain("Sopro carotídeo leve.");
        t.FindAll("[data-acao=avaliar-regiao]").Should().BeEmpty("o mapa de outro dia é só leitura");
        t.FindAll("[data-acao=lancar-resultado]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=voltar-ao-de-hoje]").Click());
        Esperar(t, () => t.FindAll("[data-historico-no-mapa]").Count == 0);
    }

    [Fact]
    public async Task O_exame_por_regiao_da_evolucao_tem_o_mapa_pequeno_numerado()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, EstadoDaRegiao.Acompanhar))).Ok.Should().BeTrue();
        // v116 (dono): na escrita não aparece; na leitura do finalizado, o exame com o mapa pequeno numerado continua.
        var aberto = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(aberto, () => aberto.FindAll("[data-campo-evolucao]").Count == 1);
        aberto.FindAll("[data-exame-por-regiao]").Should().BeEmpty();
        (await Servico.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null))).Resultado.Ok.Should().BeTrue();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-exame-por-regiao] [data-mapa-parado]").Count == 1);
        t.Find("[data-exame-por-regiao] [data-ponto=coracao]").TextContent.Should().Be("1");
        t.Find("[data-exame-por-regiao] .regiao-numero").TextContent.Should().Be("1");
    }
    [Fact]
    public async Task No_atendimento_finalizado_avaliar_a_regiao_grava_adendo_e_a_folha_mostra_a_marca()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, EstadoDaRegiao.Acompanhar))).Ok.Should().BeTrue();
        (await Servico.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null))).Resultado.Ok.Should().BeTrue();

        var t = AbrirOMapa(id);
        NaFila(t, () => t.Find("[data-regiao=coracao]").Click());
        t.FindAll("[data-dica-adendo]").Should().ContainSingle("o botão existe no finalizado e diz que entra como adendo");
        NaFila(t, () => t.Find("[data-acao=avaliar-regiao]").Click());
        Esperar(t, () => t.FindAll("[data-aviso-adendo]").Count == 1);
        t.Find("[data-acao=salvar-regiao]").TextContent.Should().Contain("Gravar adendo");
        NaFila(t, () => t.Find("#ar-achado").Input("Sopro não confirmado na reavaliação."));
        NaFila(t, () => t.Find("#ar-estado-SemAlteracao").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-regiao]").Click());
        Esperar(t, () => t.FindAll("[data-aviso-adendo]").Count == 0);
        Esperar(t, () => t.FindAll("[data-regiao-escolhida=coracao] [data-marca-adendo]").Count == 1);
        t.Find("[data-registros-anteriores]").TextContent.Should().Contain("Assinado").And.Contain("Sopro sistólico.", "o assinado fica à vista");

        var a = (await Servico.AtendimentoAsync(id))!;
        a.Finalizado.Should().BeTrue("o atendimento não reabre");
        a.ExamePorRegiao.Select(x => x.Adendo).Should().Equal(false, true);

        var folha = RenderComponent<FolhaDoAtendimento>(p => p.Add(x => x.Id, id));
        Esperar(folha, () => folha.FindAll("[data-parte=exame-por-regiao]").Count == 1);
        folha.FindAll("[data-parte=exame-por-regiao] li").Should().ContainSingle("um item por região, com o adendo dentro");
        folha.Find("[data-parte=exame-por-regiao] [data-adendo] [data-marca-adendo]").TextContent.Should().Contain("Adendo");
        folha.Find("[data-ponto=coracao]").ClassList.Should().Contain("regiao-ponto--ok", "o mapa da folha pinta o estado mais novo");
    }

    [Fact]
    public async Task No_finalizado_Master_nao_ve_o_avaliar()
    {
        var id = await AtendimentoAbertoAsync();
        (await Servico.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null))).Resultado.Ok.Should().BeTrue();
        VerComoMaster();
        var t = AbrirOMapa(id);
        NaFila(t, () => t.Find("[data-regiao=coracao]").Click());
        t.FindAll("[data-acao=avaliar-regiao]").Should().BeEmpty("Master e Gerente só leem, também no finalizado");
        t.Find("[data-so-leitura]").TextContent.Should().Contain("só o profissional que atendeu");
    }
}
