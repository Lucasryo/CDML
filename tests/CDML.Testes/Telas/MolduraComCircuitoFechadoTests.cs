using CDML.Aplicacao.Portas;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// CI da rodada/v98 (30/11/2026, RoteiroDaRecepcaoTests.Recepcao_nao_ve_dinheiro_fora_da_cobranca_dela): a Recepção troca de página
/// inteira várias vezes; o circuito velho é descartado no meio da leitura da moldura, e a leitura lia o IUsuarioAtual depois de um
/// await → ObjectDisposedException ("Unhandled exception in circuit"). A moldura lê quem está na tela UMA vez, antes de esperar, e o
/// circuito que fecha no meio vira "saiu": nada vaza para fora.
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class MolduraComCircuitoFechadoTests
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    /// <summary>O usuário do circuito, que lê o próprio escopo (como o UsuarioDaPrevia e o da sessão): descartado, ele lança.</summary>
    private sealed class UsuarioDoEscopo(IServiceProvider escopo) : IUsuarioAtual
    {
        public Guid? Id => escopo.GetRequiredService<Marcador>().Id;

        public string Nome => "Recepção Exemplo";

        public bool Pode(string permissao) => escopo.GetRequiredService<Marcador>() is not null;
    }

    private sealed class Marcador
    {
        public Guid Id { get; } = Guid.NewGuid();
    }

    /// <summary>As contagens do menu: no meio da leitura, a pessoa troca de página inteira e o circuito é descartado.</summary>
    private sealed class ContagensQueFechamOCircuito(IServiceScope circuito) : IContagensDoMenu
    {
        public Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default)
        {
            circuito.Dispose();
            return Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int> { ["receber"] = 1 });
        }
    }

    [Fact]
    public async Task Circuito_descartado_no_meio_da_leitura_da_moldura_nao_vaza_excecao()
    {
        var raiz = new ServiceCollection();
        raiz.AddScoped<Marcador>();
        IServiceScope? circuito = null;
        raiz.AddScoped<IContagensDoMenu>(_ => new ContagensQueFechamOCircuito(circuito!));
        var provedor = raiz.BuildServiceProvider();
        circuito = provedor.CreateScope();
        var usuario = new UsuarioDoEscopo(circuito.ServiceProvider);
        var moldura = new LeituraDaMoldura(circuito.ServiceProvider, usuario, new CacheDaMoldura(), new RelogioParado(), NullLogger<LeituraDaMoldura>.Instance);

        var retrato = await FluentActions.Awaiting(() => moldura.LerAsync().WaitAsync(Prazo)).Should().NotThrowAsync(
            "o circuito fechou no meio: a moldura diz \"saiu\" e não derruba nada");
        retrato.Subject.Should().NotBeNull();

        // Depois de fechado, uma leitura nova (a tela ainda pedindo) também não lança.
        await FluentActions.Awaiting(() => moldura.LerAsync(forcar: true).WaitAsync(Prazo)).Should().NotThrowAsync();
    }

    /// <summary>Guarda o nível de cada registro (para ver se a moldura avisou).</summary>
    private sealed class LogQueGuarda<T> : Microsoft.Extensions.Logging.ILogger<T>
    {
        public List<Microsoft.Extensions.Logging.LogLevel> Niveis { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Niveis.Add(logLevel);
    }

    private sealed class ContagensQueLancam : IContagensDoMenu
    {
        public Task<IReadOnlyDictionary<string, int>> LerAsync(CancellationToken ct = default) =>
            Task.FromException<IReadOnlyDictionary<string, int>>(new ObjectDisposedException("BancoCdml"));
    }

    /// <summary>
    /// Nota da Qualidade sobre o c87937f7 (v98-2): com o circuito VIVO, o mesmo ObjectDisposedException é defeito e vai ao log como
    /// Warning; com o circuito fechado, é "saiu" e fica em silêncio.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task So_avisa_no_log_quando_o_circuito_esta_vivo(bool circuitoFechado, bool avisa)
    {
        var raiz = new ServiceCollection();
        raiz.AddScoped<IContagensDoMenu, ContagensQueLancam>();
        raiz.AddScoped<CDML.Web.Ligacoes.LimiteDeLeituras>();
        using var provedor = raiz.BuildServiceProvider();
        using var circuito = provedor.CreateScope();
        var limite = circuito.ServiceProvider.GetRequiredService<CDML.Web.Ligacoes.LimiteDeLeituras>();
        if (circuitoFechado) limite.Dispose();
        var log = new LogQueGuarda<LeituraDaMoldura>();
        var moldura = new LeituraDaMoldura(circuito.ServiceProvider, new UsuarioFixo(), new CacheDaMoldura(), new RelogioParado(), log);

        await moldura.LerAsync().WaitAsync(Prazo);

        log.Niveis.Contains(Microsoft.Extensions.Logging.LogLevel.Warning).Should().Be(avisa);
    }

    private sealed class UsuarioFixo : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Recepção Exemplo";

        public bool Pode(string permissao) => true;
    }
}
