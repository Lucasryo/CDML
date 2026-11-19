using Bunit;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Financeiro.Estoque;

namespace CDML.Testes.Telas;

/// <summary>Estoque sobre a prévia (o motor de verdade sobre insumos fictícios): lista com avisos, pop-out do item, inventário e entrada de nota.</summary>
public class EstoqueTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-item]").Count > 0);
        return t;
    }

    [Fact]
    public void Lista_na_largura_toda_com_saldo_minimo_custo_e_os_avisos_de_repor_e_vencendo()
    {
        var t = Abrir();
        t.Find("h1").TextContent.Should().Be("Estoque");
        t.FindAll("[data-linha-item]").Should().HaveCount(6);
        t.Find("[data-linha-item='Gaze estéril']").TextContent.Should().Contain("Repor").And.Contain("Vencendo", "22 pacotes com mínimo 40, lote vencendo em 18 dias");
        t.Find("[data-numero=repor]").TextContent.Should().Be("1");
        t.FindAll(".botao--principal").Should().ContainSingle().Which.GetAttribute("data-acao").Should().Be("entrada-de-nota");
    }

    [Fact]
    public void Item_abre_o_pop_out_grande_e_o_inventario_acerta_o_saldo_com_motivo()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-item='Luva de procedimento']").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=item] [data-movimentos]").Count == 1);
        t.Find("[data-flutuante=item]").ClassList.Should().Contain("modal--detalhe");
        t.Find("[data-lotes]").TextContent.Should().Contain("LV-2611");

        NaFila(t, () => t.Find("[data-acao=inventario]").Click());
        Esperar(t, () => t.FindAll("#it-contado").Count == 1);
        NaFila(t, () => t.Find("#it-contado").Input("330"));
        NaFila(t, () => t.Find("[data-acao=confirmar-acao]").Click());
        Esperar(t, () => t.FindAll("#it-motivo-erro").Count == 1);

        NaFila(t, () => t.Find("#it-motivo").Input("Contagem de fim de mês"));
        NaFila(t, () => t.Find("[data-acao=confirmar-acao]").Click());
        Esperar(t, () => t.FindAll("[data-movimento=Ajuste]").Count == 1);
        t.Find("[data-movimento=Ajuste]").TextContent.Should().Contain("-10").And.Contain("Contagem de fim de mês");
        t.Find("[data-linha-item='Luva de procedimento']").TextContent.Should().Contain("330");
    }

    [Fact]
    public void Entrada_de_nota_pede_o_item_e_entra_com_lote_e_validade()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-0").Count == 1);
        NaFila(t, () => t.Find("#nf-qtd-0").Input("10"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-0-erro").Count == 1);
        t.Find("#nf-item-0-erro").TextContent.Should().Be("Escolha o item.");

        EscolherNoChip(t, "nf-item-0", "Seringa");
        NaFila(t, () => t.Find("#nf-custo-0").Change("0,70"));
        NaFila(t, () => t.Find("#nf-lote-0").Input("SR-1200"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nota]").Count == 0);
        t.Find("[data-linha-item='Seringa 5 ml']").TextContent.Should().Contain("130");
    }

    [Fact]
    public void Erro_da_nota_fica_na_linha_dele_e_a_linha_sai_da_nota()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-0").Count == 1);
        EscolherNoChip(t, "nf-item-0", "Seringa");
        NaFila(t, () => t.Find("#nf-qtd-0").Input("10"));
        NaFila(t, () => t.Find("#nf-custo-0").Change("0,70"));
        NaFila(t, () => t.Find("[data-acao=mais-uma-linha]").Click());
        Esperar(t, () => t.FindAll("#nf-qtd-1").Count == 1);
        NaFila(t, () => t.Find("#nf-qtd-1").Input("5"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-item-1-erro").Count == 1);
        t.FindAll("#nf-item-0-erro").Should().BeEmpty();

        NaFila(t, () => t.FindAll("[data-acao=tirar-linha]")[1].Click());
        Esperar(t, () => t.FindAll("#nf-qtd-1").Count == 0);
        t.FindAll("[data-acao=tirar-linha]").Should().BeEmpty();
    }

    [Fact]
    public void Perda_pede_confirmacao_e_o_cancelar_volta_ao_detalhe()
    {
        var perguntas = ResponderSimATudo();
        var t = Abrir();
        NaFila(t, () => t.Find("[data-linha-item='Luva de procedimento']").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=item] [data-movimentos]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=registrar-perda]").Click());
        Esperar(t, () => t.FindAll("[data-acao=cancelar-acao]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=cancelar-acao]").Click());
        Esperar(t, () => t.FindAll("[data-acao=cancelar-acao]").Count == 0);
        t.FindAll("[data-flutuante=item]").Should().ContainSingle();

        NaFila(t, () => t.Find("[data-acao=registrar-perda]").Click());
        Esperar(t, () => t.FindAll("#it-perda").Count == 1);
        NaFila(t, () => t.Find("#it-perda").Input("2"));
        NaFila(t, () => t.Find("#it-motivo").Input("Caixa molhada"));
        NaFila(t, () => t.Find("[data-acao=confirmar-acao]").Click());
        Esperar(t, () => t.FindAll("[data-movimento=Perda]").Count == 1);
        perguntas.Should().ContainSingle().Which.Should().Be("Registrar a perda?");
    }

    [Fact]
    public void Nota_com_fornecedor_pede_categoria_e_vencimento_e_lanca_a_conta_junto()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-fornecedor").Count == 1);
        t.FindAll("#nf-vencimento").Should().BeEmpty("sem fornecedor, a nota não gera conta");

        EscolherNoChip(t, "nf-item-0", "Seringa");
        NaFila(t, () => t.Find("#nf-qtd-0").Input("10"));
        NaFila(t, () => t.Find("#nf-custo-0").Change("0,70"));
        EscolherNoChip(t, "nf-fornecedor", "Distribuidora Hospitalar Exemplo");
        Esperar(t, () => t.FindAll("#nf-vencimento").Count == 1);
        if (t.Find("#nf-categoria").TextContent.Contains("Escolha a categoria", StringComparison.Ordinal)) EscolherNoChip(t, "nf-categoria", "Material médico");
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-vencimento-erro").Count == 1);

        NaFila(t, () => t.Find("#nf-vencimento").Change("10/12/2026"));
        NaFila(t, () => t.Find("[data-acao=confirmar-nota]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=nota]").Count == 0);
        Services.GetRequiredService<CDML.Web.Design.Notificacoes>().Itens.Should().Contain(n => n.Texto.Contains("conta a pagar lançada para 10/12/2026", StringComparison.Ordinal));
    }

    [Fact]
    public void Falha_ao_ler_fornecedores_avisa_com_tentar_de_novo_e_nao_diz_que_nao_ha_fornecedor()
    {
        var falhas = 1;
        Services.AddScoped<CDML.Aplicacao.Financeiro.Estoque.IServicoDeEstoque>(sp =>
            Espia.De(sp.GetRequiredService<CDML.Web.Previa.RecepcaoDaPrevia>().Estoque(sp) as CDML.Aplicacao.Financeiro.Estoque.IServicoDeEstoque,
                nameof(CDML.Aplicacao.Financeiro.Estoque.IServicoDeEstoque.OpcoesDaNotaAsync), _ => { },
                _ => falhas-- > 0 ? Task.FromException<CDML.Aplicacao.Financeiro.Estoque.OpcoesDaNota>(new InvalidOperationException("banco fora")) : null));
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("[data-falha-fornecedores]").Count == 1);
        t.FindAll("[data-sem-fornecedor]").Should().BeEmpty("falha de leitura não é falta de cadastro");
        t.FindAll("[data-acao=confirmar-nota]").Should().ContainSingle("a nota continua podendo entrar sem a conta");

        NaFila(t, () => t.Find("[data-acao=reler-fornecedores]").Click());
        Esperar(t, () => t.FindAll("#nf-fornecedor").Count == 1);
        t.FindAll("[data-falha-fornecedores]").Should().BeEmpty();
    }

    [Fact]
    public void Fornecedor_novo_se_cadastra_na_hora_e_volta_escolhido_na_nota()
    {
        var t = Abrir();
        NaFila(t, () => t.Find("[data-acao=entrada-de-nota]").Click());
        Esperar(t, () => t.FindAll("#nf-fornecedor").Count == 1);
        NaFila(t, () => t.Find("#nf-qtd-0").Input("10"));   // o que já foi digitado na nota não se perde

        NaFila(t, () => t.Find("#nf-fornecedor").Click());
        Esperar(t, () => t.FindAll("[data-escolha-cadastrar]").Count == 1);
        NaFila(t, () => t.Find("[data-escolha-cadastrar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-fornecedor]").Count == 1);
        NaFila(t, () => t.Find("#nf-novo-nome").Input("Insumos Exemplo Ltda"));

        NaFila(t, () => t.Find("[data-acao=cadastrar-e-usar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-fornecedor]").Count == 0 && t.FindAll("#nf-vencimento").Count == 1);
        t.Find("#nf-fornecedor").TextContent.Should().Contain("Insumos Exemplo Ltda");
        t.Find("#nf-qtd-0").GetAttribute("value").Should().Be("10");
    }
}
