using CDML.Aplicacao.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v117 (Qualidade, Q13): o preço geral do tipo da tabela antiga ("Consulta (qualquer)") chegava ao recibo e a Entradas e saídas com o
/// "(qualquer)". O recibo diz o nome do tipo; o preço com tipo de atendimento próprio fica como está.
/// </summary>
public class NomeNoReciboTests
{
    [Theory]
    [InlineData("Consulta (qualquer)", "Consulta")]
    [InlineData("Procedimento ou sessão (qualquer)", "Procedimento ou sessão")]
    [InlineData("Consulta ginecológica", "Consulta ginecológica")]
    [InlineData(null, null)]
    public void O_qualquer_do_preco_geral_nao_vai_ao_recibo(string? descricao, string? esperado) =>
        ContaDoAgendamento.NomeNoRecibo(descricao).Should().Be(esperado);

    private static TipoDeAtendimentoNaTela Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento natureza, bool ativo = true) =>
        new(Guid.NewGuid(), natureza.ToString(), natureza, 30, null, null, null, ativo);

    [Fact]
    public void Sem_tipo_consulta_ativo_o_agendar_avisa_e_com_um_nao()
    {
        RegrasDoFluxoDeAgendar.SemConsulta([Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento.Retorno)]).Should().BeTrue();
        RegrasDoFluxoDeAgendar.SemConsulta([Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento.Retorno), Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta, ativo: false)]).Should().BeTrue();
        RegrasDoFluxoDeAgendar.SemConsulta([Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento.Retorno), Tipo(CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta)]).Should().BeFalse();
        RegrasDoFluxoDeAgendar.SemConsulta([]).Should().BeFalse("lista vazia tem o próprio aviso");
        RegrasDoFluxoDeAgendar.AvisoSemConsulta.Should().Contain("Serviços e preços");
    }
}
