using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using CDML.Dominio.Recepcao;

namespace CDML.Testes.Telas;

/// <summary>
/// v109 (dono, 03/12/2026): na chegada do paciente com convênio, a recepção pergunta "Como vai pagar hoje?" (Convênio ou Particular),
/// sem nada pré-escolhido; o registrar fica travado até a resposta; no convênio vem o seletor e a carteirinha; no particular a
/// carteirinha some e, no fim, o valor e o Receber. O particular sem convênio não vê pergunta. Sobre a prévia, dados fictícios.
/// </summary>
public class PerguntaDoPagamentoTelaTests : ContextoDasTelas
{
    private const string DeConvenio = "Lucas Henrique Barros";

    private IRenderedComponent<RecepcaoDoDia> Recepcao()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        return t;
    }

    private static IElement Linha(IRenderedFragment t, string paciente) =>
        t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente, StringComparison.Ordinal));

    private static IElement Principal(IRenderedFragment t) => t.Find("[data-acao=fluxo-principal]");

    [Fact]
    public void Convenio_pergunta_sem_resposta_trava_o_registrar_e_a_carteirinha_so_vem_no_convenio()
    {
        var t = Recepcao();
        NaFila(t, () => Linha(t, DeConvenio).QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-pergunta-pagamento]").Count == 1);

        t.Find("#ch-pagamento-rotulo").TextContent.Should().Contain(PerguntaDoPagamento.Rotulo);
        var escolhas = t.FindAll("[data-pergunta-pagamento] [role=radio]");
        escolhas.Select(e => e.TextContent.Trim()).Should().HaveCount(2).And.Contain("Particular").And.Contain("Convênio Fictício E", "a pílula leva só o nome da operadora");
        escolhas.Should().OnlyContain(e => e.GetAttribute("aria-checked") == "false", "nada vem pré-escolhido");
        Principal(t).HasAttribute("disabled").Should().BeTrue("o botão de seguir fica travado até escolher");
        t.Find("[data-motivo-do-botao]").TextContent.Should().Be(PerguntaDoPagamento.AvisoParaEscolher);
        t.FindAll("#ch-carteirinha").Should().BeEmpty("a carteirinha só aparece no convênio");

        NaFila(t, () => t.Find("#ch-pagamento-convenio").Click());
        Esperar(t, () => t.FindAll("#ch-carteirinha").Count == 1);
        t.Find("#ch-carteirinha").GetAttribute("value").Should().Be("AUR-0042-5523", "a carteirinha do dia vem do cadastro");
        t.FindAll("#ch-convenio").Should().ContainSingle("o seletor deixa trocar por outro convênio");
        Principal(t).HasAttribute("disabled").Should().BeFalse();

        NaFila(t, () => t.Find("#ch-pagamento-particular").Click());
        Esperar(t, () => t.FindAll("#ch-carteirinha").Count == 0);
        t.Find("#ch-pagamento-particular").GetAttribute("aria-checked").Should().Be("true");
        Principal(t).HasAttribute("disabled").Should().BeFalse();
    }

    [Fact]
    public void Particular_escolhido_registra_e_no_fim_mostra_o_valor_e_o_Receber()
    {
        var t = Recepcao();
        NaFila(t, () => Linha(t, DeConvenio).QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("#ch-pagamento-particular").Count == 1);
        NaFila(t, () => t.Find("#ch-pagamento-particular").Click());
        Esperar(t, () => !Principal(t).HasAttribute("disabled"));
        NaFila(t, () => Principal(t).Click());

        // A chegada gravou como particular: o fluxo dá lugar ao Receber do balcão, com o valor da tabela.
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada]").Count == 0 && t.FindAll("[data-receber]").Count == 1);
        t.Find("[data-receber]").TextContent.Should().Contain("R$").And.Contain("Receber");
        Linha(t, DeConvenio).TextContent.Should().Contain("Particular");
    }

    [Fact]
    public void No_detalhe_registrar_sem_responder_avisa_junto_da_pergunta_e_nao_grava()
    {
        var t = Recepcao();
        NaFila(t, () => Linha(t, DeConvenio).Click());
        Esperar(t, () => t.FindAll("[data-detalhe-grande] [data-pergunta-pagamento]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=chegada]").Click());
        Esperar(t, () => t.Find("[data-pergunta-pagamento]").Closest(".campo")!.TextContent.Contains(PerguntaDoPagamento.AvisoParaEscolher, StringComparison.Ordinal));
        Linha(t, DeConvenio).QuerySelector("[data-acao-rapida=chegada]").Should().NotBeNull("sem resposta, a chegada não foi gravada");
    }

    [Fact]
    public void Particular_sem_convenio_no_cadastro_nao_ve_a_pergunta()
    {
        var t = Recepcao();
        var particular = t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains("Particular", StringComparison.Ordinal) && l.QuerySelector("[data-acao-rapida=chegada]") is not null
            && !l.TextContent.Contains(DeConvenio, StringComparison.Ordinal));
        NaFila(t, () => particular.QuerySelector("[data-acao-rapida=chegada]")!.Click());
        Esperar(t, () => t.FindAll("[data-fluxo=fluxo-chegada] [data-chegada]").Count == 1);
        Esperar(t, () => t.FindAll("[data-chegada][data-chegada-lida]").Count == 1);
        t.FindAll("[data-pergunta-pagamento]").Should().BeEmpty("sem convênio nenhum, nada muda");
        Principal(t).HasAttribute("disabled").Should().BeFalse("lida a chegada, o registrar destrava");
    }

    [Fact]
    public void A_regra_da_pergunta_pede_operadora_ANS_e_o_seletor_separa_convenio_de_particular()
    {
        var operadora = new ConvenioDaRecepcao(Guid.NewGuid(), "Convênio Exemplo", EhOperadoraAns: true);
        var cartao = new ConvenioDaRecepcao(Guid.NewGuid(), "Cartão Exemplo", EhOperadoraAns: false);
        IReadOnlyList<ConvenioDaRecepcao> convenios = [operadora, cartao];
        var id = Guid.NewGuid();
        AgendamentoNaTela Horario(Guid? convenio) => new(id, Guid.NewGuid(), "Paciente Exemplo", null, Guid.NewGuid(), "Dra. Exemplo", new DateOnly(2026, 11, 30),
            new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta, convenio, null, false, SituacaoDoAgendamento.Confirmado,
            null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);
        DadosDaChegada Cadastro(Guid? doCadastro) => new(id, "Paciente Exemplo", null, null, null, null, null, null, null, ConvenioDoCadastroId: doCadastro);

        PerguntaDoPagamento.ConvenioDaPergunta(Horario(operadora.ConvenioId), null, convenios).Should().Be(operadora.ConvenioId, "horário pela operadora");
        PerguntaDoPagamento.ConvenioDaPergunta(Horario(null), Cadastro(operadora.ConvenioId), convenios).Should().Be(operadora.ConvenioId, "carteirinha no cadastro");
        PerguntaDoPagamento.ConvenioDaPergunta(Horario(null), Cadastro(null), convenios).Should().BeNull("particular sem convênio: sem pergunta");
        PerguntaDoPagamento.ConvenioDaPergunta(Horario(null), Cadastro(cartao.ConvenioId), convenios).Should().BeNull("o cartão sem ANS já é particular");

        PerguntaDoPagamento.Opcoes(PagamentoNaChegada.Convenio, convenios).Select(o => o.Rotulo).Should().Equal("Convênio Exemplo");
        PerguntaDoPagamento.Opcoes(PagamentoNaChegada.Particular, convenios).Select(o => o.Rotulo).Should().Equal("Particular", "Cartão Exemplo");
        PerguntaDoPagamento.Opcoes(PagamentoNaChegada.Particular, [operadora]).Should().BeEmpty("sem cartão, o particular não precisa de seletor");
    }
}
