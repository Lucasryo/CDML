using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Cada chamada a um contrato de tela roda no próprio escopo, fechado quando a tarefa termina.</summary>
[Collection(CDML.Testes.Telas.Apoio.SemParalelo.Nome)]
public sealed class PorOperacaoTests
{
    public interface IContratoDeTeste
    {
        Task<Guid> EscopoAsync();
        Task FalharAsync();
        Task<int> EsperaSincronaAsync();
        int Soma(int a, int b);
        Task SegurarAsync();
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

        /// <summary>Uma "leitura" que fica dentro (como uma conexão aberta) até o teste soltar.</summary>
        public static Segurador Seguro { get; set; } = new();

        public Task SegurarAsync() => Seguro.DentroAsync();

        /// <summary>Um serviço que espera de forma síncrona por algo que volta ao contexto de quem chamou (o erro do calendário).</summary>
        public Task<int> EsperaSincronaAsync() => Task.FromResult(VoltaAoContexto().GetAwaiter().GetResult());

        private static async Task<int> VoltaAoContexto()
        {
            await Task.Delay(10);   // sem ConfigureAwait(false): a continuação quer o contexto de quem chamou
            return 42;
        }
    }

    /// <summary>Conta quantas chamadas estão dentro ao mesmo tempo; cada uma fica dentro até <see cref="Soltar"/>.</summary>
    public sealed class Segurador
    {
        private readonly TaskCompletionSource _solta = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _dentro;
        private int _maximo;

        public int Dentro => Volatile.Read(ref _dentro);

        public int Maximo => Volatile.Read(ref _maximo);

        public event Action? Mudou;

        public void Soltar() => _solta.TrySetResult();

        public async Task DentroAsync()
        {
            var agora = Interlocked.Increment(ref _dentro);
            int antes;
            do { antes = Volatile.Read(ref _maximo); }
            while (agora > antes && Interlocked.CompareExchange(ref _maximo, agora, antes) != antes);
            Mudou?.Invoke();
            try { await _solta.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            finally { Interlocked.Decrement(ref _dentro); }
        }
    }

    private static IContratoDeTeste Montar(bool comLimite = false) => Montar(comLimite, out _);

    private static IContratoDeTeste Montar(bool comLimite, out LimiteDeLeituras? limite)
    {
        var s = new ServiceCollection();
        s.AddScoped<Recurso>();
        s.AddScoped<LigacaoDeTeste>();
        if (comLimite) s.AddScoped<LimiteDeLeituras>();
        var raiz = s.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var circuito = raiz.CreateScope().ServiceProvider;
        limite = circuito.GetService<LimiteDeLeituras>();
        return PorOperacao.Criar<IContratoDeTeste, LigacaoDeTeste>(circuito);
    }

    private const int Chamadas = 10;

    [Fact]
    public async Task Com_o_limite_do_circuito_so_o_teto_de_chamadas_fica_dentro_ao_mesmo_tempo()
    {
        var seguro = LigacaoDeTeste.Seguro = new Segurador();
        var contrato = Montar(comLimite: true, out var limite);
        var cheio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Sinal, nunca tempo (lição 34): o teto dentro e todas as outras na fila do limite.
        void Conferir()
        {
            if (seguro.Dentro == LimiteDeLeituras.PorCircuito && limite!.NaFila == Chamadas - LimiteDeLeituras.PorCircuito) cheio.TrySetResult();
        }

        seguro.Mudou += Conferir;
        limite!.FilaMudou += _ => Conferir();
        var tarefas = Enumerable.Range(0, Chamadas).Select(_ => contrato.SegurarAsync()).ToList();

        await cheio.Task.WaitAsync(TimeSpan.FromSeconds(10));
        seguro.Soltar();
        await Task.WhenAll(tarefas).WaitAsync(TimeSpan.FromSeconds(10));
        seguro.Maximo.Should().Be(LimiteDeLeituras.PorCircuito, "as chamadas de sobra esperam a vaga, sem abrir escopo de banco");
        limite.NaFila.Should().Be(0);
        LimiteDeLeituras.PorCircuito.Should().Be(3, "v98 (Chefe, 30/11/2026): menos de 4 conexões por circuito, a moldura e a tela juntas");
    }

    [Fact]
    public async Task Controle_sem_o_limite_todas_as_chamadas_ficam_dentro_ao_mesmo_tempo()
    {
        var seguro = LigacaoDeTeste.Seguro = new Segurador();
        var contrato = Montar(comLimite: false, out var limite);
        limite.Should().BeNull();
        var todas = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        seguro.Mudou += () =>
        {
            if (seguro.Dentro == Chamadas) todas.TrySetResult();
        };
        var tarefas = Enumerable.Range(0, Chamadas).Select(_ => contrato.SegurarAsync()).ToList();

        await todas.Task.WaitAsync(TimeSpan.FromSeconds(10));
        seguro.Soltar();
        await Task.WhenAll(tarefas).WaitAsync(TimeSpan.FromSeconds(10));
        seguro.Maximo.Should().Be(Chamadas, "sem o teto, o contador enxerga todas ao mesmo tempo (o que o teste de cima impede)");
    }

    [Fact]
    public async Task A_vaga_volta_mesmo_quando_a_chamada_falha()
    {
        var contrato = Montar(comLimite: true, out var limite);
        for (var i = 0; i < LimiteDeLeituras.PorCircuito + 2; i++)
            await FluentActions.Awaiting(contrato.FalharAsync).Should().ThrowAsync<InvalidOperationException>();

        (await contrato.EscopoAsync()).Should().NotBeEmpty("as falhas devolveram as vagas; a próxima chamada entra");
        limite!.NaFila.Should().Be(0);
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
