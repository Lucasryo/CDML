using System.Collections.Concurrent;
using System.Reflection;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Telas;

/// <summary>
/// v101 (CI ac37419d): o robô abriu a Agenda e saiu no meio da leitura; o escopo da conexão já tinha sido descartado quando a Agenda
/// resolveu o serviço dos pedidos do portal (depois de um await), e a parte "Esta tela" quebrou no registro (fail: ParteSegura ·
/// ObjectDisposedException: IServiceProvider). Aqui: a primeira leitura fica pendente, o provedor é descartado (a conexão fechou),
/// a leitura termina; nada pode escapar da tela nem virar aviso no registro. Sobre a prévia.
/// </summary>
public class SaidaDaTelaTests : ContextoDasTelas
{
    private readonly ConcurrentQueue<(LogLevel Nivel, string Categoria, string Texto)> _registro = new();

    [Fact]
    public async Task A_agenda_que_perde_a_conexao_no_meio_da_leitura_termina_em_silencio()
    {
        Services.AddSingleton<ILoggerProvider>(new Registro(_registro));
        var pendente = new TaskCompletionSource<IReadOnlyList<CDML.Aplicacao.Recepcao.ProfissionalNaAgenda>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var original = Services.Last(d => d.ServiceType == typeof(IAgendaNaTela));
        Services.Replace(ServiceDescriptor.Scoped<IAgendaNaTela>(sp => ProfissionaisPendentes.Criar(
            (IAgendaNaTela)(original.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, original.ImplementationType!)), pendente.Task)));

        RenderComponent<Agenda>();
        // A pessoa saiu: a tela sai do circuito e o escopo dele é descartado (o servidor não desenha mais nada dela).
        DisposeComponents();
        await Services.DisposeAsync();
        pendente.SetResult([]);
        // A continuação roda no despachante da tela; espera ela terminar sem tempo fixo (a fila do despachante esvazia).
        for (var i = 0; i < 20; i++) await Renderer.Dispatcher.InvokeAsync(() => { });

        (Renderer.UnhandledException.IsCompleted ? (await Renderer.UnhandledException).ToString() : "").Should().BeEmpty("a leitura que terminou depois da saída não pode quebrar a tela (fail: ParteSegura)");
        _registro.Where(r => r.Categoria.EndsWith(".Agenda", StringComparison.Ordinal) && r.Nivel >= LogLevel.Warning && r.Texto.Contains("pedidos do portal", StringComparison.Ordinal))
            .Should().BeEmpty("sair da tela não é defeito: nada de aviso");
    }

    [Fact]
    public void A_saida_da_tela_fica_em_silencio_e_a_falha_de_verdade_vai_ao_aviso()
    {
        var registro = new ConcurrentQueue<(LogLevel, string, string)>();
        using var fabrica = LoggerFactory.Create(b => b.AddProvider(new Registro(registro)));
        var log = fabrica.CreateLogger("Teste");
        SaidaDaTela.Avisar(log, new ObjectDisposedException("IServiceProvider"), "x").Should().BeTrue();
        SaidaDaTela.Avisar(log, new OperationCanceledException(), "x").Should().BeTrue();
        registro.Should().BeEmpty();
        SaidaDaTela.Avisar(log, new InvalidOperationException("banco fora"), "Agenda: convênios não lidos").Should().BeTrue();
        registro.Should().ContainSingle(r => r.Item1 == LogLevel.Warning && r.Item3.Contains("convênios", StringComparison.Ordinal));
    }

    private sealed class Registro(ConcurrentQueue<(LogLevel, string, string)> linhas) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Linha(linhas, categoryName);

        public void Dispose()
        {
        }

        private sealed class Linha(ConcurrentQueue<(LogLevel, string, string)> linhas, string categoria) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                linhas.Enqueue((logLevel, categoria, formatter(state, exception)));
        }
    }
}

/// <summary>Os profissionais da agenda ficam pendentes até o teste soltar (o resto passa direto ao serviço da prévia).</summary>
public class ProfissionaisPendentes : DispatchProxy
{
    private IAgendaNaTela? _real;
    private Task<IReadOnlyList<CDML.Aplicacao.Recepcao.ProfissionalNaAgenda>>? _pendente;

    public static IAgendaNaTela Criar(IAgendaNaTela real, Task<IReadOnlyList<CDML.Aplicacao.Recepcao.ProfissionalNaAgenda>> pendente)
    {
        var p = Create<IAgendaNaTela, ProfissionaisPendentes>();
        var c = (ProfissionaisPendentes)(object)p;
        (c._real, c._pendente) = (real, pendente);
        return p;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);
        return targetMethod.Name == nameof(IAgendaNaTela.ProfissionaisAsync) ? _pendente : targetMethod.Invoke(_real, args);
    }
}
