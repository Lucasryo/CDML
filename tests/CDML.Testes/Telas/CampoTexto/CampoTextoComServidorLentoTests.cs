using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v115 (Chefe, 06/12): com o servidor carregado, o campo de texto padrão perdia letras ("Bianca Furt" virava "Biacat" no
/// "Para quem" do orçamento). O servidor redesenhava o valor que o pai tinha processado, atrás do que o navegador já mostrava.
/// Agora o texto digitado manda: eco atrasado do pai não volta ao campo; o que o pai põe de novo (limpar, escolher) volta;
/// ao sair do campo, o pai recebe o valor final. Prova negativa: com <c>value="@Valor"</c> o primeiro teste sai com "Be".
/// </summary>
public class CampoTextoComServidorLentoTests : ContextoDasTelas
{
    private readonly List<string?> _recebidos = [];

    private IRenderedComponent<CampoTexto> Campo(string? valor = null) => RenderComponent<CampoTexto>(p => p
        .Add(x => x.Rotulo, "Para quem").Add(x => x.Id, "t-nome").Add(x => x.Valor, valor)
        .Add(x => x.ValorChanged, (string? v) => _recebidos.Add(v)));

    private static string NoCampo(IRenderedComponent<CampoTexto> c) => c.Find("input").GetAttribute("value") ?? string.Empty;

    [Fact]
    public void O_eco_atrasado_do_servidor_nao_apaga_o_que_a_pessoa_ja_digitou()
    {
        var c = Campo();
        foreach (var parcial in new[] { "Be", "Ben", "Bent" }) NaFila(c, () => c.Find("input").Input(parcial));
        _recebidos.Should().Equal(["Be", "Ben", "Bent"], "cada tecla chega ao pai, como antes");

        // O pai lento devolve as versões na ordem em que terminou: a mais velha por último.
        c.SetParametersAndRender(p => p.Add(x => x.Valor, "Ben"));
        c.SetParametersAndRender(p => p.Add(x => x.Valor, "Be"));
        NoCampo(c).Should().Be("Bent", "o servidor não reescreve o campo com uma versão velha do texto");
    }

    [Fact]
    public void O_que_o_pai_poe_de_novo_volta_ao_campo_mesmo_depois_de_digitar()
    {
        var c = Campo("Ana");
        NoCampo(c).Should().Be("Ana");
        NaFila(c, () => c.Find("input").Input("An"));
        NaFila(c, () => c.Find("input").Input(""));
        NaFila(c, () => c.Find("input").Input("Bia"));
        NaFila(c, () => c.Find("input").Change("Bia"));

        c.SetParametersAndRender(p => p.Add(x => x.Valor, "Bianca Furtado Reis"));
        NoCampo(c).Should().Be("Bianca Furtado Reis", "escolher da lista troca o texto");
        c.SetParametersAndRender(p => p.Add(x => x.Valor, string.Empty));
        NoCampo(c).Should().BeEmpty("limpar o formulário limpa o campo, mesmo que a pessoa já tenha apagado tudo antes");
    }

    [Fact]
    public void Ao_sair_do_campo_o_pai_recebe_o_valor_final()
    {
        var c = Campo();
        NaFila(c, () => c.Find("input").Input("Bian"));
        NaFila(c, () => c.Find("input").Change("Bianca"));
        _recebidos.Should().Equal(["Bian", "Bianca"], "a última tecla que ainda não tinha chegado vem com o blur ou o Enter");
        NaFila(c, () => c.Find("input").Change("Bianca"));
        _recebidos.Should().HaveCount(2, "o mesmo valor não é mandado duas vezes");
    }

    [Fact]
    public void Para_quem_do_orcamento_novo_com_a_busca_lenta_guarda_o_que_foi_digitado()
    {
        var buscados = new List<string>();
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = Services.Last(d => d.ServiceType == typeof(IPacientesNaTela));
        Services.Replace(ServiceDescriptor.Scoped<IPacientesNaTela>(sp =>
        {
            var real = (IPacientesNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!));
            return PacientesLentos.Criar(real, buscados, liberar.Task);
        }));
        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("[data-acao=novo-orcamento]:not([disabled])").Count > 0);
        NaFila(t, () => t.Find("[data-acao=novo-orcamento]").Click());
        Esperar(t, () => t.FindAll("#or-nome").Count == 1);

        foreach (var parcial in new[] { "Ben", "Bent", "Bento" }) NaFila(t, () => t.Find("#or-nome").Input(parcial));
        t.Find("#or-nome").GetAttribute("value").Should().Be("Bento", "a busca ainda não respondeu e o campo já tem tudo");
        liberar.SetResult();
        Esperar(t, () => t.FindAll("[data-paciente-achado]").Count > 0);

        t.Find("#or-nome").GetAttribute("value").Should().Be("Bento", "as respostas atrasadas da busca não mexem no campo");
        lock (buscados) buscados.Should().Equal(["Ben", "Bent", "Bento"]);
        NaFila(t, () => t.FindAll("[data-paciente-achado]")[0].Click());
        t.Find("#or-nome").GetAttribute("value").Should().Contain("Bento", "escolher o paciente põe o nome completo no campo");
    }
}
