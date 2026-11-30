using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Pedido do Chefe (v97, 30/11/2026), antes de o <see cref="LimiteDeLeituras"/> voltar a uma rodada: cliques rápidos com leituras em
/// fila não deixam espera presa. (1) Nenhuma operação espera vaga que ela mesma, ou o pai dela, segura: a chamada feita DENTRO de
/// uma operação (a ligação que usa outro contrato de tela) usa o limite do escopo da operação, nunca o do circuito. (2) Nenhum
/// Dispose fora de ordem: o escopo de cada chamada fecha depois que a chamada termina, e a vaga só volta depois disso; nunca há mais
/// escopos vivos com vaga que o teto. Esperas por sinal (lição 34); o prazo só evita prender a suíte.
/// </summary>
[Collection(CDML.Testes.Telas.Apoio.SemParalelo.Nome)]
public sealed class LimiteSemEsperaPresaTests
{
    // Só evita prender a suíte; no CI carregado (1.100 testes de tela juntos) 10 s não bastaram para 20 Task.Run entrarem na fila.
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(60);

    public interface IPai { Task<int> FazerAsync(); }

    public interface IFilho { Task<int> LerAsync(); }

    public interface ILeitura { Task LerAsync(); }

    /// <summary>O que o teste observa, um por teste: quem entrou, quem está vivo (escopo aberto com a ligação criada) e o portão.</summary>
    public sealed class Rastro
    {
        private readonly object _trava = new();
        private int _vivos;
        private int _filhosDentro;
        private int _maximoDeVivos;
        private int _fechadosAntesDeTerminar;

        public TaskCompletionSource Portao { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int FilhosDentro => Volatile.Read(ref _filhosDentro);

        public int Vivos { get { lock (_trava) return _vivos; } }

        public int MaximoDeVivos { get { lock (_trava) return _maximoDeVivos; } }

        public int FechadosAntesDeTerminar { get { lock (_trava) return _fechadosAntesDeTerminar; } }

        public void FilhoEntrou()
        {
            Interlocked.Increment(ref _filhosDentro);
            Mudou?.Invoke();
        }

        public event Action? Mudou;

        public void Nasceu()
        {
            lock (_trava) { _vivos++; _maximoDeVivos = Math.Max(_maximoDeVivos, _vivos); }
        }

        public void Morreu(bool terminou)
        {
            lock (_trava) { _vivos--; if (!terminou) _fechadosAntesDeTerminar++; }
        }

    }

    /// <summary>O recurso de cada escopo (como o BancoCdml): nasce com a ligação e fecha no fim do escopo, sem pressa (yield).</summary>
    public sealed class Recurso(Rastro rastro) : IAsyncDisposable
    {
        private readonly bool _ = Nascer(rastro);

        public bool Terminou { get; set; }

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            rastro.Morreu(Terminou);
        }

        private static bool Nascer(Rastro r)
        {
            r.Nasceu();
            return true;
        }
    }

    public sealed class LigacaoPai(IFilho filho, Recurso recurso) : IPai
    {
        public async Task<int> FazerAsync()
        {
            // O pai segura a vaga do circuito e chama outro contrato de tela de dentro da operação.
            var n = await filho.LerAsync().ConfigureAwait(false);
            recurso.Terminou = true;
            return n;
        }
    }

    public sealed class LigacaoFilho(Rastro rastro, Recurso recurso) : IFilho
    {
        public async Task<int> LerAsync()
        {
            rastro.FilhoEntrou();
            await rastro.Portao.Task.WaitAsync(Prazo).ConfigureAwait(false);
            recurso.Terminou = true;
            return 1;
        }
    }

    public sealed class LigacaoLeitura(Recurso recurso) : ILeitura
    {
        public async Task LerAsync()
        {
            await Task.Yield();
            recurso.Terminou = true;
        }
    }

    /// <param name="limiteDoCircuitoParaTodos">O defeito plantado (o controle): um limite só para tudo, o filho espera a vaga do pai.</param>
    private static (IServiceProvider Circuito, Rastro Rastro) Montar(bool limiteDoCircuitoParaTodos = false)
    {
        var s = new ServiceCollection();
        s.AddSingleton<Rastro>();
        s.AddScoped<Recurso>();
        s.AddScoped<LigacaoPai>();
        s.AddScoped<LigacaoFilho>();
        s.AddScoped<LigacaoLeitura>();
        // Como o Ligar do RegistroDasTelas: o contrato é o intermediário PorOperacao, resolvido no escopo de quem pede.
        s.AddScoped(sp => PorOperacao.Criar<IPai, LigacaoPai>(sp));
        s.AddScoped(sp => PorOperacao.Criar<IFilho, LigacaoFilho>(sp));
        s.AddScoped(sp => PorOperacao.Criar<ILeitura, LigacaoLeitura>(sp));
        if (limiteDoCircuitoParaTodos) s.AddSingleton<LimiteDeLeituras>();
        else s.AddScoped<LimiteDeLeituras>();
        var raiz = s.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = !limiteDoCircuitoParaTodos });
        return (raiz.CreateScope().ServiceProvider, raiz.GetRequiredService<Rastro>());
    }

    [Fact]
    public async Task Com_todas_as_vagas_presas_pelos_pais_os_filhos_entram_e_as_leituras_em_fila_terminam()
    {
        var (circuito, rastro) = Montar();
        var limite = circuito.GetRequiredService<LimiteDeLeituras>();
        var pai = circuito.GetRequiredService<IPai>();
        var leitura = circuito.GetRequiredService<ILeitura>();
        var filhosDentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rastro.Mudou += () =>
        {
            if (rastro.FilhosDentro == LimiteDeLeituras.PorCircuito) filhosDentro.TrySetResult();
        };

        // Os pais pegam todas as vagas do circuito e, de dentro, chamam o filho. Os 4 filhos dentro com o portão fechado são 8
        // operações vivas: só é possível se o filho NÃO disputa a vaga do circuito (o controle abaixo prova o contrário).
        var pais = Enumerable.Range(0, LimiteDeLeituras.PorCircuito).Select(_ => pai.FazerAsync()).ToList();
        await filhosDentro.Task.WaitAsync(Prazo);

        // Agora os cliques rápidos: com as vagas presas pelos pais, todos esperam na fila.
        const int Cliques = 20;
        var naFila = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        limite.FilaMudou += n =>
        {
            if (n == Cliques) naFila.TrySetResult();
        };
        var cliques = Enumerable.Range(0, Cliques).Select(_ => leitura.LerAsync()).ToList();
        await naFila.Task.WaitAsync(Prazo);

        rastro.Portao.SetResult();
        (await Task.WhenAll(pais).WaitAsync(Prazo)).Should().AllBeEquivalentTo(1);
        await Task.WhenAll(cliques).WaitAsync(Prazo);
        limite.NaFila.Should().Be(0, "nenhuma espera ficou presa");
    }

    /// <summary>
    /// A prova do contrário: com um limite só para tudo (o filho disputa a vaga do circuito), os pais seguram as vagas e os filhos
    /// nunca entram, a espera presa que o teste de cima não deixa acontecer.
    /// </summary>
    [Fact]
    public async Task Controle_com_um_limite_so_para_tudo_o_filho_espera_a_vaga_do_pai_para_sempre()
    {
        var (circuito, rastro) = Montar(limiteDoCircuitoParaTodos: true);
        var pai = circuito.GetRequiredService<IPai>();
        var filhosDentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rastro.Mudou += () =>
        {
            if (rastro.FilhosDentro == LimiteDeLeituras.PorCircuito) filhosDentro.TrySetResult();
        };

        _ = Enumerable.Range(0, LimiteDeLeituras.PorCircuito).Select(_ => pai.FazerAsync()).ToList();

        await FluentActions.Awaiting(() => filhosDentro.Task.WaitAsync(TimeSpan.FromSeconds(2))).Should().ThrowAsync<TimeoutException>(
            "com o filho na mesma fila do pai, pais e filhos não cabem juntos: algum pai espera o filho que espera a vaga do pai");
        rastro.Portao.SetResult();
    }

    /// <summary>
    /// v98 (Qualidade, nota a): o circuito fecha (a pessoa saiu da tela) com uma chamada esperando vaga. Antes, o Dispose do
    /// SemaphoreSlim não soltava o WaitAsync e a chamada, com o escopo dela, ficava presa para sempre. Agora ela termina como
    /// CANCELADA (CircuitoFechadoException) e NÃO roda: o provedor do circuito já foi descartado (CI da rodada, 30/11: rodar depois
    /// do fechamento dava ObjectDisposedException e "leitura falhou" nas telas). Quem chega depois também não roda.
    /// </summary>
    [Fact]
    public async Task Circuito_que_fecha_com_chamada_na_fila_solta_a_chamada()
    {
        var (circuito, rastro) = Montar();
        var limite = circuito.GetRequiredService<LimiteDeLeituras>();
        var filho = circuito.GetRequiredService<IFilho>();
        var leitura = circuito.GetRequiredService<ILeitura>();
        var cheio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rastro.Mudou += () =>
        {
            if (rastro.FilhosDentro == LimiteDeLeituras.PorCircuito) cheio.TrySetResult();
        };
        var presos = Enumerable.Range(0, LimiteDeLeituras.PorCircuito).Select(_ => filho.LerAsync()).ToList();
        await cheio.Task.WaitAsync(Prazo);

        var naFila = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        limite.FilaMudou += n =>
        {
            if (n == 1) naFila.TrySetResult();
        };
        var esperando = leitura.LerAsync();
        await naFila.Task.WaitAsync(Prazo);

        limite.Dispose();   // o circuito fechou

        var vivosAntes = rastro.Vivos;
        await FluentActions.Awaiting(() => esperando.WaitAsync(Prazo)).Should().ThrowAsync<CircuitoFechadoException>(
            "a chamada que esperava vaga termina (cancelada) quando o circuito fecha, sem ficar presa");
        esperando.IsCanceled.Should().BeTrue("é cancelamento, não falha: o Blazor e a Leitura tratam como \"saiu\"");
        rastro.Vivos.Should().Be(vivosAntes, "a chamada não rodou: nenhum escopo novo resolveu a ligação contra o circuito morto");
        limite.NaFila.Should().Be(0);
        (await limite.EntrarAsync().WaitAsync(Prazo)).Should().BeFalse("quem chega depois do fechamento não pega vaga e não roda");
        await FluentActions.Awaiting(() => leitura.LerAsync().WaitAsync(Prazo)).Should().ThrowAsync<CircuitoFechadoException>();
        rastro.Portao.SetResult();
        await Task.WhenAll(presos.Select(p => p.ContinueWith(_ => { }, TaskScheduler.Default))).WaitAsync(Prazo);
    }

    [Fact]
    public async Task Cliques_rapidos_nunca_tem_mais_escopos_vivos_que_o_teto_e_cada_escopo_fecha_depois_da_chamada()
    {
        var (circuito, rastro) = Montar();
        var limite = circuito.GetRequiredService<LimiteDeLeituras>();
        var leitura = circuito.GetRequiredService<ILeitura>();

        // Cinco rajadas de 20 cliques, sem esperar uma terminar para disparar a outra.
        var cliques = new List<Task>();
        for (var rajada = 0; rajada < 5; rajada++)
        {
            cliques.AddRange(Enumerable.Range(0, 20).Select(_ => leitura.LerAsync()));
            await Task.Yield();
        }

        await Task.WhenAll(cliques).WaitAsync(Prazo);
        rastro.MaximoDeVivos.Should().BeLessThanOrEqualTo(LimiteDeLeituras.PorCircuito,
            "a vaga só volta depois que o escopo fecha: nunca há mais escopos vivos com vaga que o teto");
        rastro.FechadosAntesDeTerminar.Should().Be(0, "nenhum escopo fecha antes de a chamada terminar");
        limite.NaFila.Should().Be(0);
    }
}
