using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Web.Portal;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O orçamento enviado ao portal, no domínio (docs/decisoes/orcamento-aceito-no-portal.md): token opaco com hash, valores congelados
/// no envio, aceite sem volta e idempotente, vencido e revogado não aceitam. Dados fictícios.
/// </summary>
public class OrcamentoNoPortalTests
{
    private static readonly Autor Recepcao = new(Guid.NewGuid(), "Recepção Fictícia");
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3));

    private static OrcamentoDoParticular Orcamento(Guid? paciente = null, DateOnly? validoAte = null, string? observacao = "Pagamento à vista na recepção") =>
        OrcamentoDoParticular.Criar(7, paciente ?? Guid.NewGuid(), "Paciente Fictícia do Portal", null,
            [new ItemInformado(null, "Consulta em clínica médica", 1, 180m), new ItemInformado(null, "Eletrocardiograma", 2, 60.25m)], 20m,
            validoAte ?? Hoje.AddDays(10), observacao, Hoje, Recepcao, Agora);

    private static EnvioDoOrcamento Enviar(OrcamentoDoParticular o, out string token)
    {
        token = EnvioDoOrcamento.GerarToken();
        return EnvioDoOrcamento.Enviar(o, EnvioDoOrcamento.Hash(token), Hoje, Recepcao, Agora);
    }

    [Fact]
    public void O_token_e_opaco_aleatorio_e_so_o_hash_vai_para_o_envio()
    {
        var a = EnvioDoOrcamento.GerarToken();
        var b = EnvioDoOrcamento.GerarToken();
        a.Should().HaveLength(EnvioDoOrcamento.TamanhoDoToken).And.NotBe(b);
        EnvioDoOrcamento.FormaDeToken(a).Should().BeTrue();
        EnvioDoOrcamento.FormaDeToken("curto").Should().BeFalse();
        EnvioDoOrcamento.FormaDeToken(a[..42] + "!").Should().BeFalse("só base64url");
        EnvioDoOrcamento.FormaDeToken(null).Should().BeFalse();

        var e = Enviar(Orcamento(), out var token);
        e.HashDoToken.Should().Be(EnvioDoOrcamento.Hash(token)).And.HaveLength(64).And.NotContain(token);
    }

    [Fact]
    public void O_envio_congela_itens_valores_validade_condicoes_e_o_texto()
    {
        var o = Orcamento();
        var e = Enviar(o, out _);

        e.Itens().Should().BeEquivalentTo([new ItemCongeladoDoOrcamento("Consulta em clínica médica", 1, 180m, 180m), new ItemCongeladoDoOrcamento("Eletrocardiograma", 2, 60.25m, 120.50m)]);
        (e.Subtotal, e.Desconto, e.Total, e.ValidoAte, e.Condicoes).Should().Be((300.50m, 20m, 280.50m, Hoje.AddDays(10), "Pagamento à vista na recepção"));
        e.TextoCongelado.Should().Contain("Orçamento nº 7").And.Contain("2 × Eletrocardiograma: R$ 60,25 cada, R$ 120,50").And.Contain("Desconto: R$ 20,00")
            .And.Contain("Total: R$ 280,50").And.Contain("Válido até 22/11/2026").And.Contain("Condições: Pagamento à vista na recepção")
            .And.Contain("O aceite não é o pagamento");
        e.ImpressaoDoTexto.Should().Be(EnvioDoOrcamento.Hash(e.TextoCongelado));
        e.Passo.Should().Be(PassoDoOrcamentoNoPortal.Enviado);
    }

    [Fact]
    public void So_envia_orcamento_aberto_dentro_da_validade_e_de_paciente_do_cadastro()
    {
        var semCadastro = OrcamentoDoParticular.Criar(8, null, "Só o nome", null, [new ItemInformado(null, "Consulta", 1, 100m)], 0, Hoje, null, Hoje, Recepcao, Agora);
        FluentActions.Invoking(() => Enviar(semCadastro, out _)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("paciente");

        var vencido = Orcamento(validoAte: Hoje);
        FluentActions.Invoking(() => EnvioDoOrcamento.Enviar(vencido, EnvioDoOrcamento.Hash("x"), Hoje.AddDays(1), Recepcao, Agora))
            .Should().Throw<RegraVioladaException>().WithMessage("*venceu*");

        var recusado = Orcamento();
        recusado.Recusar();
        FluentActions.Invoking(() => Enviar(recusado, out _)).Should().Throw<RegraVioladaException>().WithMessage("*convertido ou recusado*");
    }

    [Fact]
    public void Aceitar_grava_hora_endereco_e_o_texto_exato_e_o_segundo_aceite_nao_muda_nada()
    {
        var o = Orcamento();
        var e = Enviar(o, out _);
        e.MarcarVisto(Agora.AddMinutes(1)).Should().BeTrue();
        e.MarcarVisto(Agora.AddMinutes(2)).Should().BeFalse("só a primeira abertura conta");
        e.Passo.Should().Be(PassoDoOrcamentoNoPortal.Visto);

        e.Aceitar(o, Hoje, Agora.AddMinutes(3), " 192.168.0.9 ").Should().BeTrue();
        (e.AceitoEm, e.EnderecoDaDecisao, e.TextoAceito, e.Passo).Should().Be((Agora.AddMinutes(3), "192.168.0.9", e.TextoCongelado, PassoDoOrcamentoNoPortal.Aceito));
        o.Situacao.Should().Be(SituacaoDoOrcamento.Aberto, "o aceite não converte: a recepção marca o horário ou vende o pacote");

        e.Aceitar(o, Hoje, Agora.AddMinutes(9), "10.0.0.1").Should().BeFalse("toque duplo e F5 não gravam de novo");
        (e.AceitoEm, e.EnderecoDaDecisao).Should().Be((Agora.AddMinutes(3), "192.168.0.9"), "o aceite não se reescreve");
        FluentActions.Invoking(() => e.Recusar(o, null, Hoje, Agora, null)).Should().Throw<RegraVioladaException>().WithMessage("*já aceitou*");
        FluentActions.Invoking(() => e.Revogar(Recepcao, Agora)).Should().Throw<RegraVioladaException>().WithMessage("*não se desfaz*");
    }

    [Fact]
    public void Orcamento_vencido_nao_pode_ser_aceito()
    {
        var o = Orcamento(validoAte: Hoje.AddDays(2));
        var e = Enviar(o, out _);
        e.Vale(Hoje.AddDays(2)).Should().BeTrue("vale até o fim do dia da validade");
        e.Aceitar(o, Hoje.AddDays(2), Agora, null).Should().BeTrue();

        var o2 = Orcamento(validoAte: Hoje.AddDays(2));
        var e2 = Enviar(o2, out _);
        e2.Vale(Hoje.AddDays(3)).Should().BeFalse();
        e2.PorQueNaoAceita(o2, Hoje.AddDays(3)).Should().Be("Este orçamento venceu em 14/11/2026. Peça um novo à recepção.");
        FluentActions.Invoking(() => e2.Aceitar(o2, Hoje.AddDays(3), Agora, null)).Should().Throw<RegraVioladaException>().WithMessage("*venceu em 14/11/2026*");
        e2.AceitoEm.Should().BeNull();
    }

    [Fact]
    public void Link_revogado_nao_aceita_nem_recusa_e_revogar_de_novo_nao_muda_nada()
    {
        var o = Orcamento();
        var e = Enviar(o, out _);
        e.Revogar(Recepcao, Agora).Should().BeTrue();
        e.Revogar(Recepcao, Agora.AddHours(1)).Should().BeFalse();
        e.RevogadoEm.Should().Be(Agora);
        e.Vale(Hoje).Should().BeFalse();
        FluentActions.Invoking(() => e.Aceitar(o, Hoje, Agora, null)).Should().Throw<RegraVioladaException>().WithMessage("*cancelado pela clínica*");
        FluentActions.Invoking(() => e.Recusar(o, null, Hoje, Agora, null)).Should().Throw<RegraVioladaException>().WithMessage("*cancelado pela clínica*");
        e.MarcarVisto(Agora).Should().BeFalse("o link cancelado não conta como visto");
    }

    [Fact]
    public void Recusar_com_motivo_marca_o_orcamento_recusado_e_e_idempotente()
    {
        var o = Orcamento();
        var e = Enviar(o, out _);
        FluentActions.Invoking(() => e.Recusar(o, new string('x', EnvioDoOrcamento.MotivoMaximo + 1), Hoje, Agora, null))
            .Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("motivo");
        o.Situacao.Should().Be(SituacaoDoOrcamento.Aberto, "a recusa recusada não mexe no orçamento");

        e.Recusar(o, "  Vou fazer em outro lugar  ", Hoje, Agora, "192.168.0.9").Should().BeTrue();
        (e.RecusadoEm, e.MotivoDaRecusa, e.Passo, o.Situacao).Should().Be((Agora, "Vou fazer em outro lugar", PassoDoOrcamentoNoPortal.Recusado, SituacaoDoOrcamento.Recusado));
        e.Recusar(o, "outro motivo", Hoje, Agora.AddMinutes(1), null).Should().BeFalse();
        e.MotivoDaRecusa.Should().Be("Vou fazer em outro lugar");
        e.PorQueNaoAceita(o, Hoje).Should().Contain("recusou");
    }

    [Fact]
    public void Orcamento_convertido_na_recepcao_nao_e_mais_aceito_pelo_link()
    {
        var o = Orcamento();
        var e = Enviar(o, out _);
        o.Converter(Guid.NewGuid(), Hoje, Agora);
        e.PorQueNaoAceita(o, Hoje).Should().Be("Este orçamento já foi resolvido na recepção.");
        FluentActions.Invoking(() => e.Aceitar(o, Hoje, Agora, null)).Should().Throw<RegraVioladaException>();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("/portal", null)]
    [InlineData("https://exemplo.invalid/portal/orcamento/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null)]
    [InlineData("//exemplo.invalid/x", null)]
    [InlineData("/portal/orcamento/curto", null)]
    [InlineData("/portal/orcamento/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "/portal/orcamento/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void A_entrada_do_portal_so_volta_para_o_link_de_um_orcamento(string? volta, string? esperado) =>
        EnderecoDoPortal.VoltaSegura(volta).Should().Be(esperado);

    [Fact]
    public void O_link_completo_usa_a_raiz_publica_e_nao_leva_dado_do_paciente()
    {
        var token = EnvioDoOrcamento.GerarToken();
        EnderecoDoPortal.Completo(new CDML.Aplicacao.Email.EnderecoPublicoDoSistema("https://clinica.exemplo.invalid/"), "http://localhost:5000/", $"/portal/orcamento/{token}")
            .Should().Be($"https://clinica.exemplo.invalid/portal/orcamento/{token}");
        EnderecoDoPortal.Completo(null, "http://localhost:5000/", $"/portal/orcamento/{token}").Should().Be($"http://localhost:5000/portal/orcamento/{token}");
    }
}
