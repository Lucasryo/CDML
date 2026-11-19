using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>As regras da recepção v8 (parte A) no domínio: orçamento e foto (a senha saiu na rodada v13). Dados fictícios.</summary>
public class RegrasDaRecepcaoV8ATests
{
    private static readonly Autor Quem = new(Guid.NewGuid(), "Recepção Fictícia");
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 9, 0, 0, TimeSpan.FromHours(-3));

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
