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
        Esperar(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]").Count == 2);
        NaFila(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]")[1].Click());
        Esperar(t, () => t.FindAll("[data-mapa-do-corpo]").Count == 1);
        return t;
    }

    [Fact]
    public async Task A_aba_do_mapa_avalia_a_regiao_com_frase_pronta_e_o_exame_aparece_na_evolucao()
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

        NaFila(t, () => t.FindAll("[data-abas-do-atendimento] [role=tab]")[0].Click());
        Esperar(t, () => t.FindAll("[data-exame-por-regiao]").Count == 1);
        t.Find("[data-achado-regiao=pulmoes]").TextContent.Should().Contain("Pulmões").And.Contain("Sibilos.").And.Contain("Alterado");
        NaFila(t, () => t.Find("[data-achado-regiao=pulmoes] [data-acao=editar-regiao]").Click());
        Esperar(t, () => t.FindAll("[data-regiao-escolhida=pulmoes]").Count == 1);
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
}
