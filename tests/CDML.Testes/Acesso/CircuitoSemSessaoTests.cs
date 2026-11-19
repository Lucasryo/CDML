using System.Net;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;

namespace CDML.Testes.Acesso;

/// <summary>
/// Auditoria de segurança (19/11/2026, ponta do servidor): cada circuito do Blazor ocupa memória no servidor. Quem não
/// entrou não pode abrir circuito; as telas de entrada e o portal do paciente são páginas de servidor, sem circuito.
/// </summary>
public class CircuitoSemSessaoTests
{
    private static readonly int[] Recusas = [302, 401, 403];

    [FatoComPostgres]
    public async Task Sem_sessao_o_circuito_do_Blazor_nao_abre()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        using var cliente = hospedeiro.NovoClienteSemSessao();

        using var resposta = await cliente.PostAsync("/_blazor/negotiate?negotiateVersion=1", new StringContent(string.Empty));

        resposta.StatusCode.Should().NotBe(HttpStatusCode.OK, "sem sessão, o hub do Blazor não negocia conexão (cada circuito ocupa memória)");
        ((int)resposta.StatusCode).Should().BeOneOf(Recusas, "a política de reserva pede sessão em toda rota que não diz [AllowAnonymous]");
    }
}
