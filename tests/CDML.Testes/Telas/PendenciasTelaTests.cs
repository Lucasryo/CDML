using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Recados e pendências e a tela "Recados" de quem recebe, sobre a prévia (o motor de verdade sobre dados fictícios; hoje é
/// quinta, 12/11/2026, 10h). As regras são do motor (RegrasDasPendenciasTests, PendenciasNoBancoTests); aqui, o que a tela
/// promete: as três abas com contagem, o recado de saúde reservado, o erro junto do campo, a ação do momento no documento e o
/// profissional vendo só o dele.
/// </summary>
public class PendenciasTelaTests : ContextoDasTelas
{
    private sealed class Profissional : IUsuarioAtual
    {
        private static readonly HashSet<string> Permissoes =
            [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDasPendencias.ResponderOsMeus];

        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Dra. Lívia Moraes";
        public bool Pode(string permissao) => Permissoes.Contains(permissao);
    }

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto)
        where T : IComponent
    {
        var t = RenderComponent<T>();
        Esperar(t, () => pronto(t));
        return t;
    }

    [Fact]
    public void A_recepcao_ve_as_tres_abas_com_contagem_e_o_recado_de_saude_de_outro_profissional_reservado()
    {
        var t = Abrir<RecadosEPendencias>(x => x.FindAll("tr[data-recado]").Count > 0);
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent.Trim()).Should().HaveCount(3)
            .And.Satisfy(a => a.StartsWith("Recados", StringComparison.Ordinal), a => a.StartsWith("Retornos", StringComparison.Ordinal), a => a.StartsWith("Documentos", StringComparison.Ordinal));
        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Recados abertos", "Atrasados", "Retornos a marcar", "Documentos parados");
        t.FindAll("[data-ajuda-da-tela]").Should().ContainSingle("cada tela tem o seu \"?\"");

        var linhas = t.FindAll("tr[data-recado]");
        linhas.Should().Contain(l => l.GetAttribute("data-reservado") == "sim" && l.TextContent.Contains("para Dr. Caio Bittencourt", StringComparison.Ordinal),
            "o recado de saúde para o Dr. Caio: a recepção vê só o assunto reservado");
        t.Markup.Should().NotContain("Quer saber se o resultado veio alterado", "o texto do recado de saúde não chega a quem não lê");
        linhas.Should().Contain(l => l.TextContent.Contains("Atrasado", StringComparison.Ordinal));
        t.Markup.Should().NotContain("R$", "a recepção não vê dinheiro");
    }

    [Fact]
    public void Anotar_recado_vazio_mostra_o_erro_junto_do_campo()
    {
        var t = Abrir<RecadosEPendencias>(x => x.FindAll("tr[data-recado]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=anotar]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=anotar-recado]").Count == 1);
        t.Find("#rc-prazo-hora").GetAttribute("value").Should().Be("18:00", "o prazo já vem pela urgência");
        NaFila(t, () => t.Find("[data-acao=sem-cadastro]").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-recado]").Click());
        Esperar(t, () => t.Markup.Contains("Diga quem ligou", StringComparison.Ordinal));
        t.Find("#rc-dequem").GetAttribute("aria-invalid").Should().Be("true");
    }

    [Fact]
    public void Documento_parado_aparece_primeiro_e_o_painel_traz_a_acao_do_momento()
    {
        var t = Abrir<RecadosEPendencias>(x => x.FindAll("tr[data-recado]").Count > 0);
        NaFila(t, () => t.FindAll(".segmentado--abas [role=tab]").First(a => a.TextContent.StartsWith("Documentos", StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll("tr[data-documento]").Count > 0);
        var linhas = t.FindAll("tr[data-documento]");
        linhas[0].GetAttribute("data-parado").Should().Be("sim", "o que está parado vem primeiro");
        var eletro = linhas.First(l => l.TextContent.Contains("Eletrocardiograma", StringComparison.Ordinal));
        NaFila(t, () => eletro.Click());
        Esperar(t, () => t.FindAll("[data-acao=avisar]").Count == 1);
        t.Find("[data-acao=avisar]").ClassList.Should().Contain("botao--principal", "pronto na clínica e sem aviso: avisar é o passo principal");
        t.Find("[data-motivo-parado]").TextContent.Should().Contain("não foi avisado");
    }

    [Fact]
    public async Task A_ficha_mostra_o_que_esta_pendente_com_o_paciente_e_o_vazio_nao_ocupa_espaco()
    {
        var servico = Services.GetRequiredService<CDML.Web.Contratos.IPendenciasNaTela>();
        var helena = (await servico.DocumentosAsync(false)).First(d => d.Paciente == "Helena Prado Nunes").PacienteId;
        var t = RenderComponent<PendenciasDoPacienteNaFicha>(p => p.Add(x => x.PacienteId, helena));
        Esperar(t, () => t.FindAll("[data-pendencia]").Count > 0);
        t.FindAll("[data-pendencia]").Select(l => l.GetAttribute("data-pendencia")).Should().Contain(["documento", "recado"]);
        t.Find("[data-pendencia=documento]").TextContent.Should().Contain("Receita").And.Contain("Aguardando retirada");

        var semNada = RenderComponent<PendenciasDoPacienteNaFicha>(p => p.Add(x => x.PacienteId, Guid.NewGuid()));
        semNada.WaitForAssertion(() => semNada.Markup.Trim().Should().BeEmpty("sem pendência, a ficha não ganha um bloco vazio"));
    }

    [Fact]
    public void O_profissional_ve_so_o_que_e_dele_e_le_o_recado_de_saude_para_ele()
    {
        Services.AddScoped<IUsuarioAtual, Profissional>();
        var t = Abrir<MeusRecados>(x => x.FindAll("tr[data-recado]").Count > 0);
        var linhas = t.FindAll("tr[data-recado]");
        linhas.Should().OnlyContain(l => l.TextContent.Contains("para Dra. Lívia Moraes", StringComparison.Ordinal), "só os recados para ela");
        linhas.Should().Contain(l => l.TextContent.Contains("Dúvida sobre o remédio novo", StringComparison.Ordinal) && l.GetAttribute("data-reservado") == "nao");
        t.Markup.Should().NotContain("Resultado do ultrassom", "o recado de saúde do Dr. Caio não aparece para ela");
        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent).Should().Contain(a => a.StartsWith("Documentos pedidos", StringComparison.Ordinal));
    }
}
