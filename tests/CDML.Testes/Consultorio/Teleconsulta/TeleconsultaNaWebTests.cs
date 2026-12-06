using System.Reflection;
using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Portal;
using CDML.Web.Telas.Consultorio.Teleconsulta;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Consultorio.Teleconsulta;

/// <summary>
/// As portas da sala de vídeo são GET com efeito (abrem a sala e gravam na trilha): um site de fora não as dispara pelo navegador de
/// quem está logado. Só o próprio sistema (same-origin), o endereço digitado (none) ou o navegador antigo sem o cabeçalho.
/// </summary>
public class TeleconsultaNaWebTests
{
    /// <summary>O serviço que só conta as chamadas: a porta recusada não chega a ele.</summary>
    public class ServicoEspiao : DispatchProxy
    {
        public int Chamadas { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Chamadas++;
            throw new InvalidOperationException("chamou o serviço");
        }
    }

    private static DefaultHttpContext Pedido(string? secFetchSite)
    {
        var http = new DefaultHttpContext();
        var servicos = new ServiceCollection();
        servicos.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        http.RequestServices = servicos.BuildServiceProvider();
        if (secFetchSite is not null) http.Request.Headers["Sec-Fetch-Site"] = secFetchSite;
        return http;
    }

    private static async Task<int> StatusAsync(IResult r, HttpContext http)
    {
        http.Response.Body = new MemoryStream();
        await r.ExecuteAsync(http);
        return http.Response.StatusCode;
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("same-origin", true)]
    [InlineData("none", true)]
    [InlineData("cross-site", false)]
    [InlineData("same-site", false)]
    public void So_o_proprio_sistema_o_endereco_digitado_ou_o_navegador_antigo_valem(string? cabecalho, bool vale) =>
        TeleconsultaNaWeb.OrigemConfiavel(Pedido(cabecalho).Request).Should().Be(vale);

    [Fact]
    public async Task Pedido_de_outro_site_recebe_403_e_nao_abre_a_sala_do_medico_nem_a_do_paciente()
    {
        var espiao = DispatchProxy.Create<IServicoDaTeleconsulta, ServicoEspiao>();
        var limite = new LimiteDeEnviosDoPortal(new RelogioFalso(new DateOnly(2026, 11, 12)));

        var medico = Pedido("cross-site");
        (await StatusAsync(await TeleconsultaNaWeb.SalaDoMedicoAsync(Guid.NewGuid(), espiao, medico, default), medico)).Should().Be(StatusCodes.Status403Forbidden);
        var paciente = Pedido("cross-site");
        (await StatusAsync(await TeleconsultaNaWeb.SalaDoPacienteAsync(Guid.NewGuid(), espiao, limite, paciente, default), paciente)).Should().Be(StatusCodes.Status403Forbidden);
        ((ServicoEspiao)(object)espiao).Chamadas.Should().Be(0);

        // Do próprio sistema, a porta segue para o serviço.
        var doSistema = Pedido("same-origin");
        var chamar = () => TeleconsultaNaWeb.SalaDoMedicoAsync(Guid.NewGuid(), espiao, doSistema, default);
        await chamar.Should().ThrowAsync<InvalidOperationException>().WithMessage("chamou o serviço");
        ((ServicoEspiao)(object)espiao).Chamadas.Should().Be(1);
    }
}
