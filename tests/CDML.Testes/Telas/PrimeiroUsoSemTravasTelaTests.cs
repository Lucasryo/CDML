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
/// O primeiro uso sem travas, na prévia (dono, 26/11/2026): sem gaveta e sem a configuração do balcão, o Receber já tem todas as
/// formas e nada a abrir (caixa simples: a "Caixa da recepção" nasce sozinha no primeiro dinheiro), e o sino de quem configura avisa
/// o que ainda pede decisão humana, com o link da Primeira configuração.
/// </summary>
public class PrimeiroUsoSemTravasTelaTests : ContextoDasTelas
{
    [Fact]
    public async Task Sem_gaveta_nem_configuracao_o_receber_tem_todas_as_formas_sem_abrir_caixa_e_o_sino_aponta_a_primeira_configuracao()
    {
        await Services.GetRequiredService<RecepcaoDaPrevia>().ComecarPrimeiroUsoAsync(Services);

        // O Receber de um particular de hoje: nenhuma forma fica fora por falta de cadastro (a conta e a categoria nascem no recebimento).
        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(hoje);
        var particular = fila.Itens.First(a => a.ConvenioId is null);
        var cobranca = (await Services.GetRequiredService<IBalcaoNaTela>().CobrancaAsync(particular.AgendamentoId))!;
        cobranca.Formas.Should().OnlyContain(f => f.Disponivel);
        (cobranca.Impedimento ?? "").Should().NotContainEquivalentOf("caixa", "caixa simples: nada a abrir antes de receber");

        // O que pede decisão humana (a conta de verdade do PIX e dos cartões) vai ao sino de quem configura, com o link.
        var avisos = await Services.GetRequiredService<IAvisosDaCentral>().LerAsync();
        avisos.Itens.Should().Contain(a => a.Chave == "configuracao:inicial" && a.Href == "configuracao/inicial");
        avisos.Itens[0].Chave.Should().Be(CDML.Web.Ligacoes.AvisosSobreAsLeituras.ChaveDaPrimeiraConfiguracao, "no primeiro uso, no topo do sino (decisão do Chefe, 26/11)");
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

    [Fact]
    public async Task Com_o_caixa_antigo_fechado_a_chegada_do_particular_nao_fala_de_caixa_e_registra_sem_receber()
    {
        // Caixa simples (dono, 26/11/2026): não há caixa para abrir; a chegada nunca mais fala dele.
        var balcao = Services.GetRequiredService<IBalcaoNaTela>();
        if ((await balcao.TurnoAsync()).Estado == EstadoDoCaixaDoBalcao.Aberto) (await balcao.FecharCaixaAsync(490m, 0m, 0m, 0m)).Ok.Should().BeTrue();

        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        var linha = t.FindAll("tr[data-linha]").First(l => l.QuerySelector("[data-acao-rapida=receber]") is not null);
        var paciente = linha.QuerySelector("td:nth-child(2)")!.TextContent;
        NaFila(t, () => linha.Click());
        Esperar(t, () => t.FindAll("[data-receber-na-chegada] [data-acao=receber]").Count == 1);
        t.FindAll("[data-caixa-fechado]").Should().BeEmpty();
        t.FindAll("[data-acao=abrir-caixa-e-receber]").Should().BeEmpty();

        NaFila(t, () => t.FindAll("[data-receber-na-chegada] button").First(b => b.TextContent.Trim() == "Só registrar a chegada").Click());
        Esperar(t, () => t.FindAll("[data-receber-na-chegada]").Count == 0);
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje);
        fila.Itens.Should().Contain(a => paciente.Contains(a.Paciente, StringComparison.Ordinal) && a.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Chegou);
    }

    /// <summary>
    /// Achado do Qualidade (26/11/2026): no primeiro uso, a gaveta da semente (com a sessão do dia aberta) é desativada. O dinheiro
    /// na chegada caía na sessão da gaveta desativada ("conta desativada") e derrubava a tela. Agora a sessão órfã fecha sozinha e o
    /// dinheiro entra na "Caixa da recepção", criada na hora.
    /// </summary>
    [Fact]
    public async Task No_primeiro_uso_o_dinheiro_na_chegada_recebe_na_caixa_da_recepcao_criada_na_hora()
    {
        var previa = Services.GetRequiredService<RecepcaoDaPrevia>();
        await previa.ComecarPrimeiroUsoAsync(Services);
        try
        {
            var hoje = Services.GetRequiredService<IRelogio>().Hoje;
            var balcao = Services.GetRequiredService<IBalcaoNaTela>();
            var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(hoje);
            PagamentoNoBalcao? pedido = null;
            foreach (var a in fila.Itens.Where(x => x.ConvenioId is null && x.Aberto))
            {
                if ((await balcao.CobrancaAsync(a.AgendamentoId)) is { Impedimento: null, ValorSugerido: { } valor })
                {
                    pedido = new PagamentoNoBalcao(a.AgendamentoId, null, 0m, null, [new CDML.Dominio.Recepcao.ParteInformada(CDML.Dominio.Recepcao.FormaNoBalcao.Dinheiro, valor)], false, Guid.NewGuid());
                    break;
                }
            }

            pedido.Should().NotBeNull("a prévia tem um particular a chegar com preço");
            var r = await balcao.ReceberAsync(pedido!);
            r.Resultado.Ok.Should().BeTrue(r.Resultado.Mensagem + " " + string.Join(" ", r.Resultado.Erros.Values));
            var dia = await Services.GetRequiredService<IEntradasESaidasNaTela>().DiaAsync(new FiltroDoDia(hoje));
            dia.Lancamentos.Should().Contain(l => l.RecebimentoId == r.Comprovante!.RecebimentoId && l.Forma == CDML.Dominio.Recepcao.FormaNoBalcao.Dinheiro);
        }
        finally
        {
            await previa.DesfazerPrimeiroUsoAsync(Services);
        }
    }
}
