using Bunit;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// O primeiro uso sem travas, na prévia (dono, 26/11/2026): sem gaveta e sem a configuração do balcão, o Master abre o caixa (a
/// "Caixa da recepção" nasce sozinha), as formas ficam todas disponíveis no Receber, e o sino de quem configura avisa o que
/// ainda pede decisão humana, com o link da Primeira configuração.
/// </summary>
public class PrimeiroUsoSemTravasTelaTests : ContextoDasTelas
{
    [Fact]
    public async Task Sem_gaveta_nem_configuracao_o_caixa_abre_o_receber_tem_todas_as_formas_e_o_sino_aponta_a_primeira_configuracao()
    {
        await Services.GetRequiredService<RecepcaoDaPrevia>().ComecarPrimeiroUsoAsync(Services);

        var t = RenderComponent<TelaDoCaixaDoBalcao>();
        Esperar(t, () => t.FindAll("[data-acao=abrir]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=abrir]").Click());
        Esperar(t, () => t.FindAll("#cx-troco").Count == 1);
        NaFila(t, () => t.Find("#cx-troco").Change("0,00"));
        NaFila(t, () => t.Find("[data-acao=confirmar-abrir]").Click());
        Esperar(t, () => t.FindAll("[data-acao=fechar]").Count == 1);
        var turno = await Services.GetRequiredService<IBalcaoNaTela>().TurnoAsync();
        (turno.Estado, turno.Gaveta).Should().Be((EstadoDoCaixaDoBalcao.Aberto, PadroesDoPrimeiroUso.NomeDaGaveta));

        // O Receber de um particular de hoje: nenhuma forma fica fora por falta de cadastro (a conta e a categoria nascem no recebimento).
        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(hoje);
        var particular = fila.Itens.First(a => a.ConvenioId is null);
        var cobranca = (await Services.GetRequiredService<IBalcaoNaTela>().CobrancaAsync(particular.AgendamentoId))!;
        cobranca.Formas.Should().OnlyContain(f => f.Disponivel);

        // O que pede decisão humana (a conta de verdade do PIX e dos cartões) vai ao sino de quem configura, com o link.
        var avisos = await Services.GetRequiredService<IAvisosDaCentral>().LerAsync();
        avisos.Itens.Should().Contain(a => a.Chave == "configuracao:inicial" && a.Href == "configuracao/inicial");
    }

    [Fact]
    public async Task O_desfazer_do_primeiro_uso_devolve_a_previa_como_estava_para_os_outros_robos()
    {
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        var antes = await balcao.TurnoAsync();
        var previa = Services.GetRequiredService<RecepcaoDaPrevia>();
        await previa.ComecarPrimeiroUsoAsync(Services);
        (await balcao.AbrirCaixaAsync(null, 0m)).Ok.Should().BeTrue();

        await previa.DesfazerPrimeiroUsoAsync(Services);
        var depois = await balcao.TurnoAsync();
        (depois.Estado, depois.Gaveta).Should().Be((antes.Estado, antes.Gaveta), "o caixa volta aberto na gaveta de antes");
        depois.Gavetas.Select(g => g.Nome).Should().BeEquivalentTo(antes.Gavetas.Select(g => g.Nome), "a gaveta criada sozinha sai; as de antes voltam");
        (await Services.GetRequiredService<ITabelaDoParticularNaTela>().LerAsync()).Contas.ContaDoPixId.Should().NotBeNull("a configuração do balcão volta");
    }
}
