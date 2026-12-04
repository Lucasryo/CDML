using Bunit;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, "Quem chamar de volta primeiro" dentro de Pacientes para voltar, sobre a prévia. A regra é do motor
/// (RegraDeQuemChamarTests, QuemChamarNoBancoTests); aqui, o que a tela promete: o botão discreto acima da lista, o pop-out com
/// a ordem do serviço, o porquê e a mensagem pronta, "Copiar a mensagem" que só copia (nada é enviado), "Abrir na lista" que
/// leva ao detalhe que já existe, e o recurso desligado sem botão.
/// </summary>
public class SugeridosParaVoltarTelaTests : ContextoDasTelas
{
    /// <summary>O serviço de recursos com um recurso desligado (o resto ligado), para a prova de que o botão some.</summary>
    private sealed class ComDesligado(string chave) : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string c, CancellationToken ct = default) => Task.FromResult(c != chave);
        public Task<bool> EstaLigadoParaAsync(string c, Guid? usuarioId, CancellationToken ct = default) => Task.FromResult(c != chave);
        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { chave });
    }

    private IRenderedComponent<Retencao> Abrir()
    {
        var t = RenderComponent<Retencao>();
        Esperar(t, () => t.FindAll("tr[data-paciente]").Count > 0 && t.FindAll("[data-numero=voltaram] [data-conta]").Count == 1);
        return t;
    }

    private IRenderedComponent<Retencao> AbrirOsSugeridos()
    {
        var t = Abrir();
        t.FindAll("[data-flutuante=sugeridos-para-voltar]").Should().BeEmpty("o pop-out só existe aberto");
        NaFila(t, () => t.Find("[data-acao=sugeridos]").Click());
        Esperar(t, () => t.FindAll("[data-sugeridos-lidos]").Count == 1);
        return t;
    }

    [Fact]
    public async Task O_popout_traz_a_ordem_do_servico_com_o_porque_e_a_mensagem_pronta()
    {
        var t = AbrirOsSugeridos();
        var regra = (await Services.GetRequiredService<IRetencaoNaTela>().PainelAsync(null)).RegraId!.Value;
        var esperados = (await Services.GetRequiredService<IQuemChamarDeVolta>().SugeridosAsync(regra)).Itens;

        esperados.Should().NotBeEmpty();
        t.FindAll("tr[data-sugerido]").Select(l => l.GetAttribute("data-sugerido")).Should().Equal(esperados.Select(s => s.PacienteId.ToString()));
        esperados.Select(s => s.Pontos).Should().BeInDescendingOrder("a ordem sugerida é a da pontuação");
        var primeira = t.Find("tr[data-sugerido]");
        primeira.QuerySelector("[data-por-que]")!.TextContent.Should().Be(esperados[0].PorQue).And.Contain("última vez há");
        primeira.QuerySelector("[data-mensagem]")!.TextContent.Should().Be(esperados[0].Mensagem).And.StartWith("Olá");
        t.Find("[data-aviso-dos-sugeridos]").TextContent.Should().Contain("ninguém sai da lista").And.Contain("não envia nada");
        t.Find("[data-flutuante=sugeridos-para-voltar]").TextContent.Should().NotContain("{").And.NotContain("}");
        t.Find("[data-flutuante=sugeridos-para-voltar]").TextContent.Should().NotContain("pontos", "a pontuação ordena; a tela mostra o porquê, não a nota do paciente");
    }

    [Fact]
    public async Task Copiar_so_copia_e_abrir_na_lista_leva_ao_detalhe_que_ja_existe()
    {
        var t = AbrirOsSugeridos();
        var regra = (await Services.GetRequiredService<IRetencaoNaTela>().PainelAsync(null)).RegraId!.Value;
        var naLista = (await Services.GetRequiredService<IQuemChamarDeVolta>().SugeridosAsync(regra)).Itens.First(s => s.NaLista);
        var linha = $"tr[data-sugerido='{naLista.PacienteId}']";

        NaFila(t, () => t.Find($"{linha} [data-acao=copiar-mensagem]").Click());
        Esperar(t, () => t.Find($"{linha} [data-acao=copiar-mensagem]").TextContent.Contains("Copiada", StringComparison.Ordinal));
        JSInterop.Invocations.Where(i => i.Identifier == "navigator.clipboard.writeText").Should().ContainSingle()
            .Which.Arguments.Should().Equal(naLista.Mensagem);
        // Copiar não convida: o paciente segue "para convidar" na lista.
        (await Services.GetRequiredService<IRetencaoNaTela>().PainelAsync(regra)).Pacientes.Single(p => p.PacienteId == naLista.PacienteId).UltimoConvite.Should().BeNull();

        NaFila(t, () => t.Find($"{linha} [data-acao=abrir-na-lista]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=sugeridos-para-voltar]").Count == 0 && t.FindAll("[data-detalhe]").Count == 1);
        t.Find("[data-detalhe]").TextContent.Should().Contain($"há {naLista.DiasSem} dias", "o detalhe aberto é o do paciente sugerido");
    }

    /// <summary>Uma lista cortada: um sugerido na tela, de 45 na ordem.</summary>
    private sealed class Cortada(int total) : IQuemChamarDeVolta
    {
        public Task<ListaDeSugeridos> SugeridosAsync(Guid regraId, CancellationToken ct = default) => Task.FromResult(new ListaDeSugeridos(
            [new SugeridoParaVoltar(Guid.NewGuid(), "Paciente Fictícia", null, 100, 20, "Última vez há 100 dias", SituacaoDoContato.Geral, "Olá! Mensagem fictícia.")], total));
    }

    [Theory]
    [InlineData(45, true)]
    [InlineData(1, false)]
    public void Lista_cortada_diz_quantos_de_quantos(int total, bool avisa)
    {
        Services.AddScoped<IQuemChamarDeVolta>(_ => new Cortada(total));
        var t = AbrirOsSugeridos();
        t.FindAll("tr[data-sugerido]").Should().HaveCount(1);
        t.FindAll("[data-corte-dos-sugeridos]").Should().HaveCount(avisa ? 1 : 0);
        if (avisa) t.Find("[data-corte-dos-sugeridos]").TextContent.Should().Contain("1 de 45");
    }

    [Fact]
    public void Com_o_recurso_desligado_a_tela_fica_como_era()
    {
        Services.AddScoped<IServicoDeRecursos>(_ => new ComDesligado(RecursosDaGestaoV111.QuemChamarDeVolta));
        var t = Abrir();
        t.FindAll("[data-sugeridos-para-voltar]").Should().BeEmpty();
        t.FindAll("[data-acao=sugeridos]").Should().BeEmpty();
    }
}
