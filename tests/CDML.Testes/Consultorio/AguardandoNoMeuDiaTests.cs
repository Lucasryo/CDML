using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// Bug do dono (19/11, produção): no Meu dia, o destaque dizia "Ninguém aguardando" e o cartão "Hoje", "1 aguardando". As
/// duas contas agora vêm da mesma regra (FilaDoConsultorio): aguardando é quem chegou e ainda não foi chamado.
/// </summary>
public class AguardandoNoMeuDiaTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static LinhaDaFilaDoConsultorio Linha(string paciente, SituacaoDoAtendimentoClinico situacao, bool doUsuario = true) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), paciente, 40, new TimeOnly(9, 0), false, "Consulta", true, null, situacao, Agora.AddMinutes(-10),
            situacao == SituacaoDoAtendimentoClinico.Aguardando ? null : Agora, 0, null, 10, 0, [], Profissional: doUsuario ? "Dra. Exemplo" : "Dr. Outro Exemplo", DoUsuario: doUsuario);

    private static FilaDoConsultorio Fila(params LinhaDaFilaDoConsultorio[] linhas) => new(true, null, "Todos os profissionais", DateOnly.FromDateTime(Agora.DateTime), linhas, true);

    [Fact]
    public void Paciente_de_outro_profissional_aguardando_conta_no_cartao_e_aparece_no_destaque()
    {
        // O caso da produção: quem vê a fila de todos (ou não é o profissional do paciente) via "Ninguém aguardando" no destaque.
        var fila = Fila(Linha("Antônio Fictício Ramos", SituacaoDoAtendimentoClinico.Aguardando, doUsuario: false));

        fila.Aguardando.Should().Be(1);
        fila.Proximo.Should().NotBeNull().And.Subject.As<LinhaDaFilaDoConsultorio>().Paciente.Should().Be("Antônio Fictício Ramos");
    }

    [Fact]
    public void Aguardando_e_quem_chegou_e_nao_foi_chamado()
    {
        var fila = Fila(Linha("Chamada Exemplo", SituacaoDoAtendimentoClinico.Chamado), Linha("Na Sala Exemplo", SituacaoDoAtendimentoClinico.EmAtendimento),
            Linha("Atendida Exemplo", SituacaoDoAtendimentoClinico.Finalizado), Linha("Espera Exemplo", SituacaoDoAtendimentoClinico.Aguardando));

        (fila.Aguardando, fila.Chamados, fila.EmAtendimento).Should().Be((1, 1, 1));
        fila.Proximo!.Paciente.Should().Be("Chamada Exemplo", "quem já foi chamado ainda é a vez dele");
    }

    [Fact]
    public void O_proximo_do_usuario_vem_antes_do_de_outro_profissional()
    {
        var fila = Fila(Linha("De Outro Exemplo", SituacaoDoAtendimentoClinico.Aguardando, doUsuario: false), Linha("Meu Exemplo", SituacaoDoAtendimentoClinico.Aguardando));

        fila.Proximo!.Paciente.Should().Be("Meu Exemplo");
    }

    [Theory]
    [InlineData(new SituacaoDoAtendimentoClinico[0])]
    [InlineData(new[] { SituacaoDoAtendimentoClinico.Finalizado })]
    [InlineData(new[] { SituacaoDoAtendimentoClinico.Aguardando })]
    [InlineData(new[] { SituacaoDoAtendimentoClinico.Chamado, SituacaoDoAtendimentoClinico.Finalizado })]
    [InlineData(new[] { SituacaoDoAtendimentoClinico.EmAtendimento })]
    public void Ninguem_no_destaque_exatamente_quando_ninguem_esta_na_clinica(SituacaoDoAtendimentoClinico[] situacoes)
    {
        var fila = Fila([.. situacoes.Select((s, i) => Linha($"Paciente Exemplo {i}", s, doUsuario: i % 2 == 0))]);

        (fila.Proximo is null).Should().Be(fila.Aguardando + fila.Chamados + fila.EmAtendimento == 0);
    }

    [Fact]
    public void Na_tela_o_destaque_e_o_cartao_batem()
    {
        var t = RenderComponent<MeuDia>();
        Esperar(t, () => t.FindAll("[data-hoje] [data-conta-de=aguardando]").Count == 1);

        var aguardando = int.Parse(t.Find("[data-hoje] [data-conta-de=aguardando] .num").TextContent, System.Globalization.CultureInfo.InvariantCulture);
        var destaque = t.Find("[data-proximo]").TextContent;
        if (aguardando > 0) destaque.Should().NotContain("Ninguém aguardando", "o cartão diz que alguém aguarda");
        else if (destaque.Contains("Ninguém aguardando", StringComparison.Ordinal)) t.FindAll("[data-hoje] [data-conta-de=chamado]").Should().BeEmpty();
    }
}
