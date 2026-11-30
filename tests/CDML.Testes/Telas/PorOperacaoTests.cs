using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Cada chamada a um contrato de tela roda no próprio escopo, fechado quando a tarefa termina.</summary>
public sealed class PorOperacaoTests
{
    public interface IContratoDeTeste
    {
        Task<Guid> EscopoAsync();
        Task FalharAsync();
        Task<int> EsperaSincronaAsync();
        int Soma(int a, int b);
    }

    public sealed class Recurso : IDisposable
    {
        public Guid Id { get; } = Guid.NewGuid();
        public bool Fechado { get; private set; }
        public void Dispose() => Fechado = true;
    }

    public sealed class LigacaoDeTeste(Recurso recurso) : IContratoDeTeste
    {
        public static List<Recurso> Vistos { get; } = [];

        public async Task<Guid> EscopoAsync()
        {
            Vistos.Add(recurso);
            await Task.Yield();
            recurso.Fechado.Should().BeFalse("o escopo só fecha depois que a tarefa termina");
            return recurso.Id;
        }

        public async Task FalharAsync()
        {
            await Task.Yield();
            throw new InvalidOperationException("falhou de propósito");
        }

        public int Soma(int a, int b) => a + b;

        /// <summary>Um serviço que espera de forma síncrona por algo que volta ao contexto de quem chamou (o erro do calendário).</summary>
        public Task<int> EsperaSincronaAsync() => Task.FromResult(VoltaAoContexto().GetAwaiter().GetResult());

        private static async Task<int> VoltaAoContexto()
        {
            await Task.Delay(10);   // sem ConfigureAwait(false): a continuação quer o contexto de quem chamou
            return 42;
        }
    }

    private static IContratoDeTeste Montar()
    {
        var s = new ServiceCollection();
        s.AddScoped<Recurso>();
        s.AddScoped<LigacaoDeTeste>();
        var raiz = s.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        return PorOperacao.Criar<IContratoDeTeste, LigacaoDeTeste>(raiz.CreateScope().ServiceProvider);
    }

    [Fact]
    public async Task Cada_chamada_abre_um_escopo_novo_e_fecha_ao_terminar()
    {
        LigacaoDeTeste.Vistos.Clear();
        var contrato = Montar();

        var a = await contrato.EscopoAsync();
        var b = await contrato.EscopoAsync();

        a.Should().NotBe(b);
        LigacaoDeTeste.Vistos.Should().HaveCount(2).And.OnlyContain(r => r.Fechado);
        contrato.Soma(2, 3).Should().Be(5);
    }

    /// <summary>Contexto de uma thread só, como o do renderizador do Blazor.</summary>
    private sealed class UmaThreadSo : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.BlockingCollection<(SendOrPostCallback, object?)> _fila = [];
        public override void Post(SendOrPostCallback d, object? state) => _fila.Add((d, state));
        public void Rodar(Task tarefa)
        {
            tarefa.ContinueWith(_ => _fila.CompleteAdding(), TaskScheduler.Default);
            foreach (var (d, s) in _fila.GetConsumingEnumerable()) d(s);
        }
    }

    [Fact]
    public async Task Espera_sincrona_dentro_do_servico_nao_trava_a_tela()
    {
        var contrato = Montar();
        var resultado = new TaskCompletionSource<int>();
        // A "tela": uma thread com um contexto de uma thread só, como o renderizador do Blazor. Em segundo plano: se travar,
        // o teste falha pelo prazo em vez de prender a suíte.
        var tela = new Thread(() =>
        {
            var ctx = new UmaThreadSo();
            SynchronizationContext.SetSynchronizationContext(ctx);
            var tarefa = Clicar();
            ctx.Rodar(tarefa);

            async Task Clicar()
            {
                try { resultado.TrySetResult(await contrato.EsperaSincronaAsync()); }
                catch (Exception e) { resultado.TrySetException(e); }
            }
        }) { IsBackground = true };
        tela.Start();

        // WaitAsync e não WhenAny + Delay: o tempo limite não deixa relógio rodando depois (CA2027).
        var valor = await resultado.Task.WaitAsync(TimeSpan.FromSeconds(5));
        valor.Should().Be(42, "a chamada roda fora do contexto da tela e não espera a própria thread");
    }

    [Fact]
    public async Task Erro_da_ligacao_chega_a_tela_como_e_sem_embrulho()
    {
        var contrato = Montar();
        await FluentActions.Awaiting(contrato.FalharAsync).Should().ThrowAsync<InvalidOperationException>().WithMessage("falhou de propósito");
    }
}
