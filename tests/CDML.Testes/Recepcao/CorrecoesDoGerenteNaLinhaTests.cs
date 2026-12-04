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
    [InlineData(S.Atendido, -1, false, false, new[] { C.TrocarConvenio })]
    [InlineData(S.Atendido, -1, true, false, new C[0])]
    [InlineData(S.Faltou, 0, false, false, new C[0])]
    [InlineData(S.Faltou, -1, false, false, new[] { C.DesfazerFalta })]
    [InlineData(S.Cancelado, -1, false, false, new C[0])]
    public void Cada_situacao_tem_as_suas_correcoes(S situacao, int dias, bool guiaCriada, bool semHorario, C[] esperado) =>
        CorrecoesDoGerenteNaLinha.Possiveis(situacao, Hoje.AddDays(dias), Hoje, guiaCriada, semHorario).Should().Equal(esperado);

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
