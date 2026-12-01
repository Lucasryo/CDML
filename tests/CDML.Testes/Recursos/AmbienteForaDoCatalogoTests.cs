using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Recursos;

/// <summary>
/// F3 (teste de uso de 01/12/2026): o ambiente da instalação fora do catálogo (Production, Staging, Development) passava calado como
/// mais um. A partida avisa no log, e a tela de Recursos o mostra "(desconhecido)". O do catálogo não muda.
/// </summary>
public class AmbienteForaDoCatalogoTests
{
    private sealed class LogQueGuarda : ILogger
    {
        public List<(LogLevel Nivel, string Texto)> Linhas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Linhas.Add((logLevel, formatter(state, exception)));
    }

    [Fact]
    public void Fora_do_catalogo_a_partida_avisa_no_log_e_o_do_catalogo_nao()
    {
        var log = new LogQueGuarda();
        AvisoDoAmbienteDosRecursos.Avisar(new AmbienteDosRecursos("Homolog2"), log).Should().BeTrue();
        log.Linhas.Should().ContainSingle().Which.Should().Be((LogLevel.Warning,
            "Recursos: ambiente Homolog2 fora do catálogo (Production, Staging, Development): as regras por ambiente gravadas para o catálogo não valem aqui."));

        var calado = new LogQueGuarda();
        AvisoDoAmbienteDosRecursos.Avisar(new AmbienteDosRecursos("Staging"), calado).Should().BeFalse();
        calado.Linhas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Na_tela_de_recursos_o_ambiente_fora_do_catalogo_vem_marcado_desconhecido()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 30));
        a.Usuario.Entrar("Renata Exemplo", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoAcesso.ConfigurarRecursos]);
        var servico = new ServicoDeRecursos(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, new CacheDosRecursos(), new AmbienteDosRecursos("Homolog2"));
        var detalhe = (await servico.DetalheAsync(CatalogoDeRecursos.Todos[0].Chave))!;

        detalhe.Ambientes.Single(e => e.Atual).Nome.Should().Be("Homolog2 (desconhecido)");
        detalhe.Ambientes.Where(e => !e.Atual).Select(e => e.Nome).Should().Equal("Produção", "Homologação", "Desenvolvimento");
    }
}
