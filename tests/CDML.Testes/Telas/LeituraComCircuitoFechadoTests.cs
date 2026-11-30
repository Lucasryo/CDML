using CDML.Web.Design;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// CI da rodada/v98 (30/11/2026): "Contas: leitura da lista falhou" e "Equipe: lista não lida" quando a pessoa trocava de página
/// inteira. A chamada que o circuito fechado não roda (CircuitoFechadoException) é "saiu" para a Leitura: nem falha, nem log.
/// </summary>
public class LeituraComCircuitoFechadoTests
{
    [Fact]
    public async Task Circuito_fechado_nao_vira_falha_nem_log()
    {
        var leitura = new Leitura<int>();
        var logados = new List<Exception>();
        await leitura.CarregarAsync(_ => Task.FromException<int>(new CircuitoFechadoException()), null, () => DateTimeOffset.UnixEpoch, logados.Add);

        logados.Should().BeEmpty("a pessoa saiu da tela: não é falha para o suporte");
        leitura.Estado.Should().NotBe(EstadoDaLeitura.Falha);
        leitura.FalhouEm.Should().BeNull();
    }

    /// <summary>A prova do contrário: uma falha de verdade continua falha, com log.</summary>
    [Fact]
    public async Task Falha_de_verdade_continua_falha()
    {
        var leitura = new Leitura<int>();
        var logados = new List<Exception>();
        await leitura.CarregarAsync(_ => Task.FromException<int>(new InvalidOperationException("banco fora (fictício)")), null, () => DateTimeOffset.UnixEpoch, logados.Add);

        logados.Should().ContainSingle();
        leitura.Estado.Should().Be(EstadoDaLeitura.Falha);
    }
}
