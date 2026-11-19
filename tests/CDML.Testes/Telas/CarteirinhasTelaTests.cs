using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Cadastros;

namespace CDML.Testes.Telas;

/// <summary>Carteirinhas na ficha do paciente, em Cadastros, sobre a prévia (dados inventados; hoje = 12/11/2026).</summary>
public class CarteirinhasTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Ficha(string nome)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/cadastros?aba=contrapartes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("tbody tr").Any(tr => tr.TextContent.Contains(nome, StringComparison.Ordinal)));
        t.FindAll("tbody tr").First(tr => tr.TextContent.Contains(nome, StringComparison.Ordinal)).QuerySelectorAll("button").First(b => b.TextContent.Trim() == "Editar").Click();
        return t;
    }

    private static void EsperarCarteirinhas(IRenderedComponent<Tela> t, int n) =>
        t.WaitForAssertion(() => t.FindAll("[data-carteirinha]").Count.Should().Be(n), TimeSpan.FromSeconds(3));

    private static IElement Carteirinha(IRenderedComponent<Tela> t, string numero) => t.Find($"[data-carteirinha='{numero}']");

    [Fact]
    public void Ficha_do_paciente_mostra_as_carteirinhas_com_a_vencida_em_cor_de_vencido()
    {
        var t = Ficha("José Roberto Alves");
        EsperarCarteirinhas(t, 3);

        var vencida = Carteirinha(t, "0009912345");
        vencida.TextContent.Should().Contain("Convênio Fictício A").And.Contain("Ativa");
        vencida.QuerySelector("[data-vencida]")!.GetAttribute("data-prazo").Should().Be("vencido");
        vencida.QuerySelector("[data-vencida]")!.TextContent.Should().Be("Venceu em 31/10/2026");
        Carteirinha(t, "B-0077881").TextContent.Should().Contain("Válida até 30/06/2027");
        Carteirinha(t, "0009900017").GetAttribute("data-ativa").Should().Be("false");
        Carteirinha(t, "0009900017").TextContent.Should().Contain("Desativada");
    }

    [Fact]
    public void Incluir_no_mesmo_convenio_avisa_e_desativa_a_anterior()
    {
        var t = Ficha("José Roberto Alves");
        EsperarCarteirinhas(t, 3);

        t.Find("[data-acao=incluir-carteirinha]").Click();
        Esperar(t, () => t.FindAll("#ct-convenio").Count == 1);
        NaFila(t, () => t.Find("#ct-convenio").Click());
        NaFila(t, () => t.FindAll("[data-escolha-popout=ct-convenio] [data-opcao]").First(o => o.TextContent.Contains("Convênio Fictício A", StringComparison.Ordinal)).Click());
        // O aviso só aparece depois que a troca do convênio redesenha o formulário: espera, em vez de procurar na hora.
        Esperar(t, () => t.FindAll("[data-aviso-troca]").Count == 1);
        t.Find("[data-aviso-troca]").TextContent.Should().Contain("0009912345 deste convênio fica desativada");

        t.Find("[data-acao=salvar-carteirinha]").Click();
        Esperar(t, () => t.FindAll("#ct-numero-erro").Count == 1);
        t.Find("#ct-numero-erro").TextContent.Should().Be("Informe o número da carteirinha.");

        t.Find("#ct-numero").Input("0009912345");
        t.Find("[data-acao=salvar-carteirinha]").Click();
        Esperar(t, () => t.Find("#ct-numero-erro").TextContent.Contains("já está no cadastro", StringComparison.Ordinal));

        t.Find("#ct-numero").Input("0009955555");
        t.Find("#ct-validade").Change("31/10/2027");
        t.Find("[data-acao=salvar-carteirinha]").Click();

        EsperarCarteirinhas(t, 4);
        Carteirinha(t, "0009955555").GetAttribute("data-ativa").Should().Be("true");
        Carteirinha(t, "0009912345").GetAttribute("data-ativa").Should().Be("false", "uma ativa por convênio");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Carteirinha incluída. A anterior deste convênio foi desativada.");
    }

    [Fact]
    public void Reativar_a_antiga_desativa_a_outra_do_mesmo_convenio()
    {
        var t = Ficha("José Roberto Alves");
        EsperarCarteirinhas(t, 3);

        Carteirinha(t, "0009900017").QuerySelector("[data-acao=reativar-carteirinha]")!.Click();

        t.WaitForAssertion(() => Carteirinha(t, "0009900017").GetAttribute("data-ativa").Should().Be("true"), TimeSpan.FromSeconds(3));
        Carteirinha(t, "0009912345").GetAttribute("data-ativa").Should().Be("false");
        Carteirinha(t, "B-0077881").GetAttribute("data-ativa").Should().Be("true", "outro convênio não muda");
    }

    [Fact]
    public void Editar_muda_a_validade_e_a_carteirinha_deixa_de_ser_vencida()
    {
        var t = Ficha("José Roberto Alves");
        EsperarCarteirinhas(t, 3);

        Carteirinha(t, "0009912345").QuerySelector("[data-acao=editar-carteirinha]")!.Click();
        Esperar(t, () => t.FindAll("#ct-validade").Count == 1);
        t.FindAll("#ct-convenio").Should().BeEmpty("o convênio não muda na edição");
        t.Find("#ct-validade").Change("31/10/2027");
        t.Find("[data-acao=salvar-carteirinha]").Click();

        t.WaitForAssertion(() => Carteirinha(t, "0009912345").QuerySelector("[data-vencida]").Should().BeNull(), TimeSpan.FromSeconds(3));
        Carteirinha(t, "0009912345").TextContent.Should().Contain("Válida até 31/10/2027");
    }

    [Fact]
    public void Ficha_de_fornecedor_nao_tem_carteirinhas()
    {
        var t = Ficha("Imobiliária Ponto Certo");
        Esperar(t, () => t.FindAll("#f-nome").Count == 1);
        t.FindAll("[data-carteirinhas]").Should().BeEmpty();
    }

    [Fact]
    public void Sem_a_permissao_de_lancar_so_le_as_carteirinhas()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Ficha("José Roberto Alves");
        EsperarCarteirinhas(t, 3);

        t.FindAll("[data-acao=incluir-carteirinha]").Should().BeEmpty();
        t.FindAll("[data-acao=editar-carteirinha]").Should().BeEmpty();
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Recepção";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver
            or CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver or CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.EditarCadastros;
    }
}
