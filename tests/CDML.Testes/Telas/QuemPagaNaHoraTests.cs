using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Contas a pagar, "quem recebe": a escolha com busca e os usados por último no topo, o que a última conta do credor deixa
/// preenchido e o cadastro na hora, sem sair do lançamento. Sobre a prévia; dados inventados.
/// </summary>
public class QuemPagaNaHoraTests : ContextoDasTelas
{
    private static Contraparte Cadastro(string nome, TipoDeCadastro tipo, bool ativa = true, string? doc = null)
        => new(Guid.NewGuid(), nome, doc, tipo == TipoDeCadastro.Paciente ? PapelDaContraparte.Cliente : PapelDaContraparte.Fornecedor, null, null, null, ativa, tipo == TipoDeCadastro.Paciente, tipo);

    [Fact]
    public void Recentes_no_topo_sem_repetir_inativos_fora_e_o_resto_agrupado_pela_ordem_da_tela()
    {
        var luvas = Cadastro("Luvas Fictícias", TipoDeCadastro.Fornecedor, doc: "00.000.000/0009-00");
        var dra = Cadastro("Dra. Exemplo", TipoDeCadastro.Profissional);
        var agua = Cadastro("Água Fictícia", TipoDeCadastro.Fornecedor);
        var velho = Cadastro("Fornecedor Desativado", TipoDeCadastro.Fornecedor, ativa: false);
        var ana = Cadastro("Ana Exemplo", TipoDeCadastro.Paciente);

        var opcoes = EscolhaDoLancamento.Contrapartes([luvas, dra, agua, velho, ana], [dra.Id, velho.Id, dra.Id], EscolhaDoLancamento.OrdemParaPagar);

        opcoes.Select(o => o.Rotulo).Should().Equal("Dra. Exemplo", "Água Fictícia", "Luvas Fictícias", "Ana Exemplo");
        opcoes[0].Grupo.Should().Be(EscolhaDoLancamento.GrupoDosRecentes);
        opcoes[0].Selo.Should().Be("Profissional", "no topo, o tipo vai no selo");
        opcoes.Skip(1).Select(o => o.Grupo).Should().Equal("Fornecedores", "Fornecedores", "Pacientes");
        opcoes.Single(o => o.Rotulo == "Luvas Fictícias").Apoio.Should().Be("00.000.000/0009-00", "o documento separa homônimos");
        EscolhaDoLancamento.Contrapartes([luvas, ana], [], EscolhaDoLancamento.OrdemParaReceber).Select(o => o.Rotulo).Should().Equal("Ana Exemplo", "Luvas Fictícias");
    }

    [Fact]
    public void O_popout_de_escolha_oferece_cadastrar_o_que_foi_digitado_so_quando_a_tela_liga()
    {
        var pedidos = new List<string>();
        var opcoes = Enumerable.Range(1, 8).Select(i => new OpcaoDeEscolha($"f{i}", $"Fornecedor Exemplo {i}")).ToList();
        var t = RenderComponent<CampoEscolha>(p => p.Add(c => c.Rotulo, "Credor").Add(c => c.Id, "ce").Add(c => c.Opcoes, opcoes)
            .Add(c => c.AoCadastrar, EventCallback.Factory.Create<string>(this, n => pedidos.Add(n))));
        t.Find("#ce").Click();
        t.Find("[data-escolha-cadastrar]").TextContent.Should().Contain("Cadastrar novo");
        t.Find("[data-escolha-busca]").Input("Gráfica Nova");
        t.Find("[data-escolha-nada]").TextContent.Should().Contain("ou cadastre");
        t.Find("[data-escolha-cadastrar]").TextContent.Should().Contain("Cadastrar “Gráfica Nova”");
        t.Find("[data-escolha-busca]").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        pedidos.Should().Equal("Gráfica Nova");
        t.FindAll("[data-escolha-popout]").Should().BeEmpty("o cadastro abre no lugar da escolha");

        // O nome exato de uma opção que já existe (sem acento e sem caixa): nada de cadastrar de novo.
        t.Find("#ce").Click();
        t.Find("[data-escolha-busca]").Input("fornecedor exemplo 3");
        t.FindAll("[data-escolha-cadastrar]").Should().BeEmpty("o digitado já é uma opção: cadastrar criaria um duplicado");
        t.Find("[data-escolha-busca]").Input("Fornecedor Exemplo 3 Filial");
        t.FindAll("[data-escolha-cadastrar]").Should().ContainSingle("nome diferente pode ser cadastrado");

        var sem = RenderComponent<CampoEscolha>(p => p.Add(c => c.Rotulo, "Credor").Add(c => c.Id, "ce2").Add(c => c.Opcoes, opcoes));
        sem.Find("#ce2").Click();
        sem.FindAll("[data-escolha-cadastrar]").Should().BeEmpty("sem a permissão de cadastrar, a tela não liga o evento");
    }

    private IRenderedComponent<ContasAPagar> AbrirLancar()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("pagar");
        var t = RenderComponent<ContasAPagar>();
        Esperar(t, () => t.FindAll("[data-acao=lancar]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=lancar]").Click());
        Esperar(t, () => t.FindAll("#l-credor").Count == 1);
        return t;
    }

    [Fact]
    public void O_credor_escolhido_traz_descricao_categoria_e_valor_da_ultima_conta_e_o_digitado_fica()
    {
        var t = AbrirLancar();
        NaFila(t, () => t.Find("#l-desc").Input("Pedido extra"));
        EscolherNoChip(t, "l-credor", "Distribuidora Medilar");
        Esperar(t, () => t.Markup.Contains("Preenchido como na última conta", StringComparison.Ordinal));

        t.Find("#l-desc").GetAttribute("value").Should().Be("Pedido extra", "o que a pessoa digitou não é trocado");
        t.Find("#l-cat").TextContent.Should().Contain("Materiais", "a categoria vem da última conta do credor");
        t.Find("#l-cat").ClassList.Should().NotContain("escolha--vazia");
        t.Find("#l-centro").ClassList.Should().Contain("escolha--vazia", "o centro não é conhecido: fica em branco, nunca um palpite");
    }

    [Fact]
    public void Cadastrar_na_hora_volta_ao_lancamento_com_o_novo_credor_escolhido_e_sem_perder_o_digitado()
    {
        var t = AbrirLancar();
        NaFila(t, () => t.Find("#l-desc").Input("Conserto da cadeira"));
        NaFila(t, () => t.Find("#l-credor").Click());
        NaFila(t, () => t.Find("[data-escolha-busca]").Input("Oficina Fictícia de Cadeiras"));
        NaFila(t, () => t.Find("[data-escolha-cadastrar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora=contraparte]").Count == 1);
        t.Find("[data-flutuante=lancar] .flutua__cab h2").TextContent.Should().Be("Novo credor");
        t.Find("#cnh-nome").GetAttribute("value").Should().Be("Oficina Fictícia de Cadeiras", "o que foi digitado na busca vira o nome");

        // CPF com número a menos: o cadastro recusa junto do campo e nada é salvo.
        NaFila(t, () => t.Find("#cnh-doc").Input("123"));
        NaFila(t, () => t.Find("[data-acao=cadastrar-e-usar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora] .erro-msg").Count == 1);
        var banco = Services.GetRequiredService<BancoDaPrevia>();
        banco.Contrapartes.Should().NotContain(c => c.Nome == "Oficina Fictícia de Cadeiras");

        NaFila(t, () => t.Find("#cnh-doc").Input(""));
        NaFila(t, () => t.Find("[data-acao=cadastrar-e-usar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora]").Count == 0);

        var novo = banco.Contrapartes.Single(c => c.Nome == "Oficina Fictícia de Cadeiras");
        novo.Tipo.Should().Be(TipoDeCadastro.Fornecedor, "em Contas a pagar, o cadastro na hora já vem como fornecedor");
        t.Find("#l-credor").GetAttribute("data-valor").Should().Be(novo.Id.ToString(), "volta já escolhido");
        t.Find("#l-desc").GetAttribute("value").Should().Be("Conserto da cadeira", "o lançamento digitado continua");
        t.Find("[data-flutuante=lancar] .flutua__cab h2").TextContent.Should().Be("Lançar conta a pagar");
    }

    [Fact]
    public void Voltar_do_cadastro_nao_salva_e_devolve_o_lancamento()
    {
        var t = AbrirLancar();
        NaFila(t, () => t.Find("#l-cat").Click());
        NaFila(t, () => t.Find("[data-escolha-cadastrar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora=categoria]").Count == 1);
        var antes = Services.GetRequiredService<BancoDaPrevia>().Categorias.Count;
        NaFila(t, () => t.Find("[data-acao=voltar-do-cadastro]").Click());
        Esperar(t, () => t.FindAll("#l-credor").Count == 1);
        Services.GetRequiredService<BancoDaPrevia>().Categorias.Count.Should().Be(antes);
        t.FindAll("[data-flutuante=lancar]").Should().ContainSingle("voltar não fecha o lançamento");
    }
}
