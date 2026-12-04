using Bunit;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Portal.DepoisDaConsulta;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Web.Portal.DepoisDaConsulta;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111, o que a página "Depois da consulta" do portal desenha (bUnit; os dados são fictícios e vêm prontos, como o serviço os
/// entrega): os itens combinados com os endereços que já existem, "Nada pendente desta consulta." sem item, a pergunta
/// "Como foi a consulta?" com a nota de 0 a 10 e o comentário limitado, e o atalho só nas consultas realizadas.
/// </summary>
public class DepoisDaConsultaTelaTests : ContextoDasTelas
{
    private static readonly DateOnly Hoje = new(2026, 12, 3);
    private static readonly Guid Consulta = Guid.NewGuid();
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Guid Receita = Guid.NewGuid();
    private static readonly Guid Recibo = Guid.NewGuid();

    private sealed class SemToken : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
    }

    public DepoisDaConsultaTelaTests()
        : base(previa: false)
    {
        Services.AddSingleton<AntiforgeryStateProvider>(new SemToken());
    }

    private static RetornoCombinado Retorno(DateOnly? marcadoPara = null, bool vencido = false) =>
        new(new DateOnly(2027, 1, 3), "Dra. Lívia Exemplo", Profissional, marcadoPara, vencido, new DateOnly(2026, 12, 27), OrigemDoRetorno.PedidoDoProfissional);

    private static ResumoDepoisDaConsulta Resumo(RetornoCombinado? retorno = null, bool comItens = true, decimal falta = 0m) => new(Consulta, new DateOnly(2026, 12, 1),
        new TimeOnly(14, 30), "Dra. Lívia Exemplo", "Consulta",
        comItens ? [new DocumentoNoPortal("receita", Receita, "Receita", new DateOnly(2026, 12, 1), "Dra. Lívia Exemplo")] : [],
        retorno,
        comItens ? [new PagamentoDaConsulta(Recibo, 42, new DateOnly(2026, 12, 1), 180m)] : [],
        falta,
        comItens ? new ConsultaNoPortal(Guid.NewGuid(), new DateOnly(2026, 12, 28), new TimeOnly(9, 0), "Dra. Lívia Exemplo", "Retorno", "Marcada", true, true, false) : null,
        null);

    private IRenderedComponent<ResumoDaConsultaNoPortal> Desenhar(ResumoDepoisDaConsulta resumo, bool marcar = true, bool pedido = true, bool pagar = true) =>
        RenderComponent<ResumoDaConsultaNoPortal>(p => p.Add(x => x.Resumo, resumo).Add(x => x.Hoje, Hoje).Add(x => x.MarcarLigado, marcar)
            .Add(x => x.PedidoLigado, pedido).Add(x => x.PagarLigado, pagar));

    [Fact]
    public void Mostra_o_que_ficou_combinado_com_os_enderecos_que_ja_existem()
    {
        var t = Desenhar(Resumo(Retorno(), falta: 70m));

        t.Find("[data-quando]").TextContent.Should().Be("terça-feira, 01/12 · 14:30");
        t.Find("[data-com]").TextContent.Should().Be("Consulta com Dra. Lívia Exemplo");
        t.Find("[data-documento=receita]").GetAttribute("href").Should().Be($"/portal/documentos/receita/{Receita}", "o documento abre pela rota que o portal já tem");
        t.Find("[data-retorno]").GetAttribute("data-retorno").Should().Be("aberto");
        t.Find("[data-voltar-ate]").TextContent.Should().Be("Voltar até 03/01/2027", "o ano aparece porque não é o ano de hoje");
        var pedir = t.Find("[data-acao=pedir-retorno]");
        pedir.TextContent.Should().Be("Pedir horário");
        pedir.GetAttribute("href").Should().Be($"/portal/consultas?profissional={Profissional}&tipo=Retorno&dia=2026-12-27#marcar", "leva ao pedido de horário que já existe");
        pedir.ClassList.Should().Contain("botao--toque");
        t.Find("[data-pago]").TextContent.Should().Contain("R$ 180,00").And.Contain("01/12/2026");
        t.Find("[data-acao=recibo]").GetAttribute("href").Should().Be($"/portal/documentos/recibo/{Recibo}");
        t.Find("[data-falta-pagar]").TextContent.Should().Contain("R$ 70,00");
        t.Find("[data-acao=pagar]").GetAttribute("href").Should().Be("/portal/pagar");
        t.Find("[data-proxima]").TextContent.Should().Contain("segunda-feira, 28/12 · 09:00").And.Contain("Retorno com Dra. Lívia Exemplo");
        t.FindAll("[data-nada-pendente]").Should().BeEmpty();
        t.FindAll("a.botao").Should().OnlyContain(b => b.ClassList.Contains("botao--toque"), "todo botão do portal tem 48 px de toque");
        t.Markup.Should().NotContain("{").And.NotContain("}", "nenhuma chave de modelo vai para a tela");
    }

    [Fact]
    public void Sem_itens_diz_nada_pendente_desta_consulta()
    {
        var t = Desenhar(Resumo(comItens: false));

        t.Find("[data-nada-pendente]").TextContent.Should().Be("Nada pendente desta consulta.");
        t.FindAll("[data-documentos], [data-retorno], [data-pagamento], [data-proxima]").Should().BeEmpty();
        t.Find("[data-quando]").TextContent.Should().Contain("01/12", "a data e o profissional aparecem sempre");
    }

    [Fact]
    public void O_retorno_muda_com_a_situacao_marcado_vencido_e_marcacao_desligada()
    {
        var marcado = Desenhar(Resumo(Retorno(marcadoPara: new DateOnly(2026, 12, 28))));
        marcado.Find("[data-retorno]").GetAttribute("data-retorno").Should().Be("marcado");
        marcado.Find("[data-retorno]").TextContent.Should().Contain("Retorno marcado para 28/12");
        marcado.FindAll("[data-acao=pedir-retorno]").Should().BeEmpty();

        var vencido = Desenhar(Resumo(Retorno(vencido: true)));
        vencido.Find("[data-voltar-ate]").TextContent.Should().StartWith("O prazo para voltar acabou em");
        vencido.FindAll("[data-acao=pedir-retorno]").Should().ContainSingle("vencido, ainda dá para pedir um horário");

        var semMarcar = Desenhar(Resumo(Retorno(), falta: 70m), marcar: false, pagar: false);
        semMarcar.FindAll("[data-acao=pedir-retorno]").Should().BeEmpty("com a marcação pelo portal desligada, o botão some junto");
        semMarcar.Find("[data-retorno-pela-recepcao]").TextContent.Should().Be("Para marcar, ligue para a recepção.");
        semMarcar.FindAll("[data-acao=pagar]").Should().BeEmpty("com o PIX do portal desligado, não oferece a aba Pagar");

        Desenhar(Resumo(Retorno()), pedido: false).Find("[data-acao=pedir-retorno]").TextContent.Should().Be("Marcar o retorno");
    }

    private IRenderedComponent<ComoFoiAConsulta> Pergunta(PerguntaDaConsulta? pergunta, bool enviada = false, string? erro = null, int? nota = null, string? comentario = null) =>
        RenderComponent<ComoFoiAConsulta>(p => p.Add(x => x.Pergunta, pergunta).Add(x => x.Enviada, enviada).Add(x => x.Erro, erro).Add(x => x.Nota, nota)
            .Add(x => x.Comentario, comentario));

    [Fact]
    public void A_recusa_aparece_mesmo_sem_o_formulario_e_no_envio_o_formulario_fica_montado_escondido()
    {
        // Aberta no 7º dia e enviada no 8º: a pergunta já fechou, mas a página diz por quê.
        var foraDoPrazo = RenderComponent<ComoFoiAConsulta>(p => p.Add(x => x.Pergunta, new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), false, null))
            .Add(x => x.Erro, "O prazo para responder terminou.").Add(x => x.EmEnvio, true));
        foraDoPrazo.Find("[data-erro-avaliacao]").TextContent.Should().Be("O prazo para responder terminou.");
        foraDoPrazo.FindAll("[data-como-foi]").Should().BeEmpty();
        foraDoPrazo.Find("form").HasAttribute("hidden").Should().BeTrue("o formulário segue montado só para o envio ser atendido");

        // Toque duplo: a recusa e a nota já dada; fora de um envio, nenhum formulário.
        var dobrado = RenderComponent<ComoFoiAConsulta>(p => p.Add(x => x.Pergunta, new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), true, 9))
            .Add(x => x.Erro, "Você já respondeu sobre esta consulta. Obrigado.").Add(x => x.EmEnvio, true));
        dobrado.Find("[data-erro-avaliacao]").TextContent.Should().StartWith("Você já respondeu");
        dobrado.Find("[data-avaliacao-respondida]").TextContent.Should().Contain("nota 9");
        Pergunta(new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), true, 9)).FindAll("form").Should().BeEmpty();
    }

    [Fact]
    public void A_pergunta_tem_a_nota_de_zero_a_dez_o_comentario_limitado_e_pode_pular()
    {
        var t = Pergunta(new PerguntaDaConsulta(true, new DateOnly(2026, 12, 8), false, null));

        t.Find("[data-como-foi] h2").TextContent.Should().Be("Como foi a consulta?");
        var notas = t.FindAll("input[type=radio][name='Avaliacao.Nota']");
        notas.Select(n => n.GetAttribute("value")).Should().Equal(Enumerable.Range(0, 11).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        notas.Should().OnlyContain(n => !n.HasAttribute("checked"), "nenhuma nota vem escolhida: o sistema não palpita");
        var comentario = t.Find("textarea[name='Avaliacao.Comentario']");
        comentario.GetAttribute("maxlength").Should().Be(AvaliacaoDaConsulta.ComentarioMaximo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        comentario.ClassList.Should().Contain("portal__entrada-texto", "campo com letra de 16 px");
        t.Find("label[for=pd-comentario]").TextContent.Should().Contain("opcional");
        t.Find("#pd-comentario-dica").TextContent.Should().Contain("08/12");
        t.FindAll("button[type=submit]").Select(b => (b.GetAttribute("name"), b.GetAttribute("value"), b.TextContent))
            .Should().Equal(("Avaliacao.Acao", "pular", "Agora não"), ("Avaliacao.Acao", "enviar", "Enviar"));
        t.FindAll("button").Should().OnlyContain(b => b.ClassList.Contains("botao--toque"));
        t.Find("form").GetAttribute("method").Should().Be("post");
    }

    [Fact]
    public void O_erro_fica_junto_e_nao_apaga_o_que_o_paciente_ja_escolheu()
    {
        var t = Pergunta(new PerguntaDaConsulta(true, new DateOnly(2026, 12, 8), false, null), erro: "O comentário tem até 300 letras. Escreva mais curto.", nota: 4, comentario: "Esperei muito");

        t.Find("[data-erro-avaliacao]").TextContent.Should().Contain("300 letras");
        t.FindAll("input[type=radio]").Single(n => n.HasAttribute("checked")).GetAttribute("value").Should().Be("4");
        t.Find("textarea").TextContent.Should().Be("Esperei muito");
    }

    [Fact]
    public void Respondida_fora_do_prazo_ou_pulada_nao_mostra_o_formulario()
    {
        Pergunta(null).Markup.Trim().Should().BeEmpty("fora do prazo ou com o recurso desligado, a pergunta não aparece");
        Pergunta(new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), true, null)).Markup.Trim().Should().BeEmpty("quem escolheu Agora não não é perguntado de novo");
        var respondida = Pergunta(new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), true, 9));
        respondida.FindAll("form").Should().BeEmpty();
        respondida.Find("[data-avaliacao-respondida]").TextContent.Should().Be("Você deu nota 9 a esta consulta. Obrigado por responder.");
        Pergunta(new PerguntaDaConsulta(false, new DateOnly(2026, 12, 8), true, 9), enviada: true).Find("[data-avaliacao-enviada]").TextContent.Should().StartWith("Obrigado.");
    }

    [Theory]
    [InlineData("Realizada", true, true)]
    [InlineData("Realizada", false, false)]
    [InlineData("Marcada", true, false)]
    [InlineData("Falta", true, false)]
    [InlineData("Cancelada", true, false)]
    public void O_atalho_so_aparece_na_consulta_realizada_com_o_recurso_ligado(string situacao, bool ligado, bool aparece)
    {
        var consulta = new ConsultaNoPortal(Consulta, new DateOnly(2026, 12, 1), new TimeOnly(14, 30), "Dra. Lívia Exemplo", "Consulta", situacao, false, true, true);
        var t = RenderComponent<AtalhoDepoisDaConsulta>(p => p.Add(x => x.Consulta, consulta).Add(x => x.Ligado, ligado));

        t.FindAll("[data-depois-da-consulta]").Should().HaveCount(aparece ? 1 : 0);
        if (aparece) t.Find("a").GetAttribute("href").Should().Be($"/portal/depois/{Consulta}");
    }
}
