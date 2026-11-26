using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Abrir o caixa sem gaveta cadastrada, na prévia (dono, 26/11/2026): quem cadastra contas cadastra a gaveta na hora e abre o caixa
/// no mesmo ato; a recepção sabe quem resolve, e o sino de quem cadastra avisa.
/// </summary>
public class GavetaNaHoraTelaTests : ContextoDasTelas
{
    private async Task<IRenderedComponent<TelaDoCaixaDoBalcao>> AbrirSemGavetaAsync()
    {
        // A prévia abre o caixa da pessoa logada às 07:50: fecha (às cegas) e tira as gavetas.
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        if ((await balcao.TurnoAsync()).Estado == EstadoDoCaixaDoBalcao.Aberto) (await balcao.FecharCaixaAsync(490m, 0m, 0m, 0m)).Ok.Should().BeTrue();
        Services.GetRequiredService<RecepcaoDaPrevia>().TirarAsGavetas(Services).Should().BeGreaterThan(0);
        var t = RenderComponent<TelaDoCaixaDoBalcao>();
        Esperar(t, () => t.FindAll("[data-acao=abrir]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=abrir]").Click());
        Esperar(t, () => t.FindAll("[data-sem-gaveta]").Count == 1);
        return t;
    }

    [Fact]
    public async Task Master_sem_gaveta_cadastra_a_gaveta_e_abre_o_caixa_no_mesmo_pop_out()
    {
        var t = await AbrirSemGavetaAsync();
        t.Find("[data-sem-gaveta]").TextContent.Should().Contain("Ainda não há gaveta cadastrada");
        t.Find("[data-acao=confirmar-abrir]").HasAttribute("disabled").Should().BeTrue("sem gaveta, o caminho é cadastrar");

        NaFila(t, () => t.Find("[data-acao=cadastrar-gaveta]").Click());
        Esperar(t, () => t.FindAll("[data-gaveta-nova]").Count == 1);
        t.Find("#cx-nome-gaveta").GetAttribute("value").Should().Be(ServicoDoBalcao.NomePadraoDaGaveta, "o sistema preenche o que sabe");
        NaFila(t, () => t.Find("#cx-troco").Change("50,00"));
        NaFila(t, () => t.Find("[data-acao=cadastrar-e-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=abrir-caixa]").Count == 0 && t.FindAll("[data-acao=fechar]").Count == 1);
        var turno = await Services.GetRequiredService<IBalcaoNaTela>().TurnoAsync();
        (turno.Estado, turno.Gaveta).Should().Be((EstadoDoCaixaDoBalcao.Aberto, ServicoDoBalcao.NomePadraoDaGaveta));
    }

    [Fact]
    public async Task Recepcao_sem_gaveta_le_quem_resolve_e_o_sino_de_quem_cadastra_avisa()
    {
        Services.GetRequiredService<VerComoNaPrevia>().Escolher(UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var t = await AbrirSemGavetaAsync();
        t.Find("[data-sem-gaveta]").TextContent.Should().Contain("Configuração › Cadastros › Contas financeiras › Nova conta, tipo Caixa (dinheiro)");
        t.FindAll("[data-acao=cadastrar-gaveta]").Should().BeEmpty("a recepção não cadastra conta");
        NaFila(t, () => t.Find("#cx-troco").Change("50,00"));
        NaFila(t, () => t.Find("[data-acao=confirmar-abrir]").Click());
        Esperar(t, () => t.Markup.Contains(ServicoDoBalcao.FraseSemGavetaParaARecepcao, StringComparison.Ordinal) && t.FindAll("[data-acao=confirmar-abrir]").Count == 1);

        VerComoMaster();
        var pedida = await Services.GetRequiredService<IBalcaoNaTela>().GavetaPedidaAsync();
        pedida.Should().NotBeNull("o sino de quem cadastra avisa: a recepção tentou abrir o caixa");
    }
}
