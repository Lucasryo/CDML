using Bunit;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v116 (dono): o atendimento em partes. Uma parte à vista por vez (Evolução, Receita, Atestado, Exames e laudos, Arquivos),
/// mais o mapa do corpo e as evoluções anteriores; as partes ficam montadas (o rascunho não se perde ao trocar). A aba conta o
/// que este atendimento já tem. O pé do Finalizar é um só em toda aba e diz o que falta conferir, levando à parte.
/// Prévia, dados fictícios.
/// </summary>
public class AtendimentoEmPartesTelaTests : ContextoDasTelas
{
    public AtendimentoEmPartesTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<Guid> AtendimentoAbertoAsync()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Consultorio.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    private IRenderedComponent<Atendimento> Abrir(Guid id)
    {
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-campo-evolucao]").Count == 1 && t.FindAll("#aba-anteriores").Count == 1);
        return t;
    }

    private static string[] PartesAVista(IRenderedComponent<Atendimento> t) =>
        t.FindAll("[data-parte]").Where(p => !p.HasAttribute("hidden") && p.Closest("[hidden]") is null)
            .Select(p => p.GetAttribute("data-parte")!).ToArray();

    [Fact]
    public async Task Uma_parte_a_vista_por_vez_e_o_rascunho_fica_ao_trocar_de_aba()
    {
        var t = Abrir(await AtendimentoAbertoAsync());
        t.Find("#aba-evolucao").GetAttribute("aria-selected").Should().Be("true");
        PartesAVista(t).Should().Equal("evolucao");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Rascunho fictício da evolução."));
        foreach (var (aba, parte) in new[] { ("receita", "receita"), ("atestado", "atestado"), ("exames", "exames"), ("arquivos", "arquivos") })
        {
            NaFila(t, () => t.Find($"#aba-{aba}").Click());
            PartesAVista(t).Should().ContainSingle($"na aba {aba} só a parte dela fica à vista").Which.Should().Be(parte);
            t.Find(".atendimento-parte").GetAttribute("aria-labelledby").Should().Be($"aba-{aba}");
        }

        NaFila(t, () => t.Find("#aba-anteriores").Click());
        Esperar(t, () => t.FindAll("[data-evolucoes-anteriores][data-no-lugar]").Count == 1);
        PartesAVista(t).Should().Equal("anteriores");
        t.FindAll("[data-evolucoes-anteriores] button").Where(b => b.TextContent.Trim() == "Fechar").Should().BeEmpty("no lugar, as anteriores não têm Fechar: é uma aba");

        NaFila(t, () => t.Find("#aba-evolucao").Click());
        t.Find("[data-campo-evolucao]").GetAttribute("value").Should().Be("Rascunho fictício da evolução.", "trocar de aba não apaga o que se escreveu");
    }

    [Fact]
    public async Task O_finalizar_e_um_so_em_toda_aba_e_nao_ha_salvo_antes_de_salvar()
    {
        var t = Abrir(await AtendimentoAbertoAsync());
        foreach (var aba in t.FindAll("[data-abas-do-atendimento] [role=tab]").Select(a => a.Id!).ToList())
        {
            NaFila(t, () => t.Find($"#{aba}").Click());
            t.FindAll("[data-acao=finalizar]").Should().ContainSingle($"um Finalizar só, no pé, também em {aba}");
            t.FindAll("[data-pe-da-evolucao]").Should().ContainSingle();
            t.FindAll(".botao--principal").Where(b => b.Closest("[hidden]") is null).Should().ContainSingle($"uma ação cheia por vista, também em {aba}");
        }

        // De 1024 a 1279 a coluna do paciente nasce recolhida (o CSS decide a largura); o "Paciente" da faixa a abre e fecha.
        NaFila(t, () => t.Find("#aba-evolucao").Click());
        t.Find(".atendimento-grade--partes").ClassList.Should().NotContain("atendimento-grade--com-paciente");
        NaFila(t, () => t.Find("[data-faixa] [data-acao=ver-paciente]").Click());
        t.Find(".atendimento-grade--partes").ClassList.Should().Contain("atendimento-grade--com-paciente");
        t.Find("[data-acao=ver-paciente]").GetAttribute("aria-expanded").Should().Be("true");
        NaFila(t, () => t.Find("#aba-anteriores").Click());
        t.FindAll("[data-acao=ver-paciente]").Should().BeEmpty("fora das partes não há coluna do paciente para abrir");

        // A caixa da evolução cresce com o texto e mostra, no mínimo, o p90 das evoluções salvas (60 linhas); a queixa e o
        // "Do que você escreveu" ficam numa linha acima dela.
        var caixa = t.Find("#at-texto");
        caixa.HasAttribute("data-cresce").Should().BeTrue();
        t.FindAll(".atendimento-evolucao__topo > .campo #at-queixa").Should().ContainSingle();
        t.Find("[data-painel-lateral]").GetAttribute("id").Should().Be("at-paciente", "o \"Paciente\" controla o pop-out pelo aria-controls");
        t.Find("[data-acao=fechar-paciente]").TextContent.Trim().Should().BeEmpty("o Fechar do pop-out é só ícone, com rótulo acessível");

        t.FindAll("[data-salvo]").Should().BeEmpty("\"Salvo às\" só depois de salvar de verdade");
        t.FindAll("[data-trilha]").Should().BeEmpty("v116 (dono): a trilha saiu");
        t.Markup.Should().NotContain("Salva sozinha a cada pausa", "v116 (dono): a ajuda saiu");
    }

    [Fact]
    public async Task O_pe_diz_o_que_falta_e_leva_a_parte_e_o_que_foi_emitido_sai_da_lista()
    {
        ResponderSimATudo();
        var id = await AtendimentoAbertoAsync();
        var t = Abrir(id);
        t.FindAll("[data-falta]").Select(f => f.GetAttribute("data-falta")).Should().ContainSingle("aberto em branco, só falta a evolução").Which.Should().Be("evolucao");
        t.Find("#aba-receita").TextContent.Should().NotMatchRegex(@"\d", "sem receita emitida, a aba não tem número");

        NaFila(t, () => t.Find("[data-campo-evolucao]").Input("Paciente bem. PA ___ mmHg."));
        NaFila(t, () => t.Find("#at-itens").Input("Ibuprofeno 400 mg, 1 comprimido de 8 em 8 horas por 3 dias"));
        NaFila(t, () => t.Find("#at-exame").Change("Hemograma completo"));
        t.FindAll("[data-falta]").Select(f => f.GetAttribute("data-falta")).Should().Equal("lacuna", "receita", "exame");

        NaFila(t, () => t.Find("[data-falta=receita]").Click());
        t.Find("#aba-receita").GetAttribute("aria-selected").Should().Be("true", "o aviso leva à parte que falta");
        PartesAVista(t).Should().Equal("receita");

        NaFila(t, () => t.Find("[data-acao=gerar-receita]").Click());
        Esperar(t, () => t.FindAll("[data-falta=receita]").Count == 0);
        t.FindAll("[data-falta]").Select(f => f.GetAttribute("data-falta")).Should().Equal("lacuna", "exame"); // só a receita emitida saiu da lista;
        Esperar(t, () => t.Find("#aba-receita").TextContent.Contains('1', StringComparison.Ordinal));
        (await Consultorio.AtendimentoAsync(id))!.Prescricoes.Should().ContainSingle("a contagem da aba é a do que foi gravado");
    }
}
