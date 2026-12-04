using Bunit;
using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111 dentro das telas de verdade, na prévia (o motor de verdade sobre dados fictícios; quinta, 12/11/2026, 10h): o cartão
/// "Agora" no início de cada perfil e a história de um horário depois de uma ação. Nenhum serviço falso.
/// </summary>
public class RecepcaoAgoraNaPreviaTests : ContextoDasTelas
{
    [Fact]
    public void A_Recepcao_do_dia_abre_com_o_cartao_Agora_com_no_maximo_3_itens_cada_um_com_o_botao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-cartao-agora=Recepcao]").Count == 1);
        var itens = t.FindAll("[data-cartao-agora=Recepcao] [data-item-do-agora]");
        itens.Count.Should().BeInRange(1, RegrasDoAgora.Maximo, "a prévia tem pedido do portal esperando e horário de amanhã sem confirmar");
        itens.Select(i => i.GetAttribute("data-item-do-agora")).Should().Contain(RegrasDoAgora.PedidosDoPortal);
        itens.Should().OnlyContain(i => i.QuerySelectorAll("a.botao[href], button.botao").Length == 1, "cada item tem o botão que resolve");
        t.FindAll("[data-cartao-agora=Recepcao] .botao--principal").Should().BeEmpty("a ação principal da tela continua sendo o Agendar");
    }

    [Fact]
    public void O_Meu_dia_da_medica_tem_o_cartao()
    {
        // Que a gestão (Master, Gerente) não vê este cartão está provado no banco (ConsultorioNoBancoTests): na prévia, o Master
        // usa o mesmo id fictício da médica, então a prova aqui é só a do encaixe na tela.
        VerComoProfissional();
        var medica = RenderComponent<CDML.Web.Telas.Consultorio.MeuDia>();
        Esperar(medica, () => medica.FindAll("[data-cartao-agora=Consultorio]").Count == 1);
        medica.FindAll("[data-cartao-agora=Consultorio] [data-item-do-agora], [data-cartao-agora=Consultorio] [data-tudo-em-dia]").Should().NotBeEmpty();
        VerComoMaster();
    }

    [Fact]
    public void O_Inicio_de_quem_ve_o_financeiro_tem_o_cartao()
    {
        var t = RenderComponent<CDML.Web.Telas.Financeiro.Painel>();
        Esperar(t, () => t.FindAll("[data-cartao-agora=Gestao]").Count == 1);
        t.FindAll("[data-cartao-agora=Gestao] [data-item-do-agora], [data-cartao-agora=Gestao] [data-tudo-em-dia]").Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_historia_de_um_horario_confirmado_na_previa_aparece_com_a_frase_e_quem_fez()
    {
        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var itens = new List<CDML.Aplicacao.Recepcao.AgendamentoNaTela>();
        for (var d = 0; d < 7; d++) itens.AddRange((await agenda.FilaAsync(hoje.AddDays(d))).Itens);
        var alvo = itens.First(a => a.Situacao == SituacaoDoAgendamento.Agendado);

        // A semente não grava trilha: antes da ação, o horário não tem história e nada aparece.
        var t = RenderComponent<HistoriaDoHorario>(p => p.Add(x => x.AgendamentoId, alvo.AgendamentoId).Add(x => x.Versao, alvo.Situacao));
        t.WaitForAssertion(() => t.Markup.Trim().Should().BeEmpty());

        (await agenda.ConfirmarAsync(alvo.AgendamentoId)).Ok.Should().BeTrue();
        t.SetParametersAndRender(p => p.Add(x => x.AgendamentoId, alvo.AgendamentoId).Add(x => x.Versao, SituacaoDoAgendamento.Confirmado));
        Esperar(t, () => t.FindAll("[data-passo]").Count == 1);
        t.Find(".historia__frase").TextContent.Should().Be("Presença confirmada");
        t.Find("[data-quando-e-quem]").TextContent.Should().Contain("12/11/2026 às 10:00");
    }
}
