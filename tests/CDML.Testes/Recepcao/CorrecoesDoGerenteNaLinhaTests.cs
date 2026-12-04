using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using FluentAssertions;
using S = CDML.Dominio.Recepcao.SituacaoDoAgendamento;
using C = CDML.Aplicacao.Recepcao.TipoDeCorrecao;

namespace CDML.Testes.Recepcao;

/// <summary>v111: quais correções do gerente cabem em cada linha (regra pura). Hoje é quinta, 12/11/2026.</summary>
public class CorrecoesDoGerenteNaLinhaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [Theory]
    [InlineData(S.Agendado, 0, false, false, new[] { C.AtendidoForaDoSistema })]
    [InlineData(S.Confirmado, -3, false, false, new[] { C.AtendidoForaDoSistema })]
    [InlineData(S.Agendado, 1, false, false, new C[0])]
    [InlineData(S.Chegou, 0, false, false, new[] { C.DesfazerChegada, C.AtendidoForaDoSistema, C.TrocarConvenio })]
    [InlineData(S.Chegou, 0, false, true, new[] { C.AtendidoForaDoSistema, C.TrocarConvenio })]
    [InlineData(S.EmAtendimento, 0, false, false, new[] { C.AtendidoForaDoSistema, C.TrocarConvenio })]
    [InlineData(S.Atendido, -1, false, false, new[] { C.TrocarConvenio, C.DesfazerAtendido })]
    [InlineData(S.Atendido, -1, true, false, new C[0])]
    [InlineData(S.Faltou, 0, false, false, new C[0])]
    [InlineData(S.Faltou, -1, false, false, new[] { C.DesfazerFalta })]
    [InlineData(S.Cancelado, -1, false, false, new C[0])]
    [InlineData(S.Cancelado, 0, false, false, new[] { C.DesfazerCancelamento })]
    [InlineData(S.Cancelado, 2, false, true, new C[0])]
    public void Cada_situacao_tem_as_suas_correcoes(S situacao, int dias, bool guiaCriada, bool semHorario, C[] esperado) =>
        CorrecoesDoGerenteNaLinha.Possiveis(situacao, Hoje.AddDays(dias), Hoje, guiaCriada, semHorario).Should().Equal(esperado);

    [Theory]
    [InlineData(S.Agendado, 3, true, new[] { C.DesfazerRemarcacao })]
    [InlineData(S.Confirmado, 0, true, new[] { C.AtendidoForaDoSistema, C.DesfazerRemarcacao })]
    [InlineData(S.Agendado, 3, false, new C[0])]
    [InlineData(S.Chegou, 0, true, new[] { C.DesfazerChegada, C.AtendidoForaDoSistema, C.TrocarConvenio })]
    [InlineData(S.Cancelado, 3, true, new[] { C.DesfazerCancelamento })]
    public void A_remarcacao_so_se_desfaz_de_quem_foi_remarcado_e_ainda_esta_marcado(S situacao, int dias, bool remarcado, C[] esperado) =>
        CorrecoesDoGerenteNaLinha.Possiveis(situacao, Hoje.AddDays(dias), Hoje, guiaCriada: false, semHorario: false, remarcado).Should().Equal(esperado);

    [Fact]
    public void Toda_correcao_tem_rotulo_e_a_frase_do_que_acontece()
    {
        foreach (var tipo in Enum.GetValues<C>())
        {
            CorrecoesDoGerenteNaLinha.Rotulo(tipo).Should().NotBeNullOrWhiteSpace();
            CorrecoesDoGerenteNaLinha.OQueAcontece(tipo).Should().EndWith(".");
        }

        Enum.GetValues<C>().Select(CorrecoesDoGerenteNaLinha.Rotulo).Should().OnlyHaveUniqueItems();
    }
}
