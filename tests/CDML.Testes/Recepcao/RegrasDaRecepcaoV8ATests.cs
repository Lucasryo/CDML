using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As regras da recepção v8 (parte A) no domínio: senha, orçamento e foto. Dados fictícios.</summary>
public class RegrasDaRecepcaoV8ATests
{
    private static readonly Autor Quem = new(Guid.NewGuid(), "Recepção Fictícia");
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Senha_tem_tres_digitos_P_na_preferencial_e_o_painel_so_ve_o_primeiro_nome_e_a_inicial()
    {
        var s = SenhaDeChegada.Emitir(Hoje, 12, "  Ana Paula Ferreira ", null, false, Quem, Agora);
        s.Codigo.Should().Be("012");
        s.NomeNoPainel.Should().Be("Ana F.");
        SenhaDeChegada.Emitir(Hoje, 3, "Rui", null, true, Quem, Agora).Codigo.Should().Be("P003");
        FluentActions.Invoking(() => SenhaDeChegada.Emitir(Hoje, 1, " ", null, false, Quem, Agora)).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void A_fila_da_senha_poe_a_preferencial_na_frente_e_depois_a_ordem_de_chegada()
    {
        var a = SenhaDeChegada.Emitir(Hoje, 1, "Bruno Exemplo", null, false, Quem, Agora);
        var b = SenhaDeChegada.Emitir(Hoje, 2, "Clara Exemplo", null, true, Quem, Agora);
        var c = SenhaDeChegada.Emitir(Hoje, 3, "Davi Exemplo", null, false, Quem, Agora);
        SenhaDeChegada.NaOrdem([a, b, c]).Select(s => s.Codigo).Should().Equal("P002", "001", "003");
    }

    [Fact]
    public void Chamar_conta_as_vezes_e_senha_encerrada_nao_volta()
    {
        var s = SenhaDeChegada.Emitir(Hoje, 1, "Bruno Exemplo", null, false, Quem, Agora);
        s.Chamar("Consultório 1", Agora.AddMinutes(5));
        s.Chamar("Consultório 1", Agora.AddMinutes(7));
        s.Chamadas.Should().Be(2);
        s.Encerrar(true, Agora.AddMinutes(30));
        FluentActions.Invoking(() => s.Chamar("Consultório 1", Agora)).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Orcamento_soma_os_itens_tira_o_desconto_e_recusa_desconto_maior_que_o_subtotal()
    {
        var o = OrcamentoDoParticular.Criar(1, null, "Paciente Fictício", null,
            [new ItemInformado(null, "Consulta em clínica médica", 1, 180m), new ItemInformado(null, "Eletrocardiograma", 2, 60.25m)], 20m, Hoje.AddDays(15), null, Hoje, Quem, Agora);
        o.Subtotal.Should().Be(300.50m);
        o.Total.Should().Be(280.50m);
        FluentActions.Invoking(() => OrcamentoDoParticular.Criar(2, null, "Paciente Fictício", null, [new ItemInformado(null, "Consulta", 1, 100m)], 100.01m, Hoje, null, Hoje, Quem, Agora))
            .Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("desconto");
        FluentActions.Invoking(() => OrcamentoDoParticular.Criar(3, null, "Paciente Fictício", null, [], 0, Hoje, null, Hoje, Quem, Agora))
            .Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("itens");
    }

    [Fact]
    public void Orcamento_vencido_nao_converte_e_convertido_nao_muda()
    {
        var o = OrcamentoDoParticular.Criar(1, Guid.NewGuid(), "Paciente Fictício", null, [new ItemInformado(null, "Consulta", 1, 150m)], 0, Hoje, null, Hoje, Quem, Agora);
        FluentActions.Invoking(() => o.Converter(Guid.NewGuid(), Hoje.AddDays(1), Agora)).Should().Throw<RegraVioladaException>().WithMessage("*venceu*");
        o.Converter(Guid.NewGuid(), Hoje, Agora);
        o.Situacao.Should().Be(SituacaoDoOrcamento.Convertido);
        FluentActions.Invoking(() => o.Recusar()).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void Foto_aceita_so_imagem_ate_512_KB()
    {
        FluentActions.Invoking(() => FotoDoPaciente.Nova(Guid.NewGuid(), [1, 2, 3], "image/gif", Quem, Agora)).Should().Throw<RegraVioladaException>();
        FluentActions.Invoking(() => FotoDoPaciente.Nova(Guid.NewGuid(), new byte[FotoDoPaciente.TamanhoMaximo + 1], "image/jpeg", Quem, Agora)).Should().Throw<RegraVioladaException>();
        FotoDoPaciente.Nova(Guid.NewGuid(), [1, 2, 3], "image/jpeg", Quem, Agora).TipoDeConteudo.Should().Be("image/jpeg");
    }
}
