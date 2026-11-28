using System.Reflection;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Acesso;
using CDML.Web.Entrada.Sessao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDML.Testes.Acesso;

/// <summary>
/// Rodada v86 (Qualidade, 27/11/2026): EntradaPeloNavegadorTests caía no CI ("/entrar?voltar=%2Facessos" logo depois do primeiro
/// acesso; "/sair/todas" sem a sessão) e nunca aqui. Causa: uma releitura do cache que COMEÇOU antes da troca do carimbo (senha nova,
/// aplicativo cadastrado) terminava DEPOIS do <see cref="CacheDeAcessos.Mudou"/> e gravava a foto velha com a hora de agora; por um
/// minuto o cookie novo não batia com a foto e a sessão era recusada. No CI lento as releituras se cruzam; aqui quase nunca.
/// </summary>
public class CacheDeAcessosTests
{
    [Fact]
    public async Task Releitura_que_comecou_antes_da_mudanca_nao_grava_o_carimbo_velho()
    {
        var antes = new Usuario("Pessoa Fictícia", "ficticia@exemplo.invalid", Guid.Empty, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var depois = new Usuario("Pessoa Fictícia", "ficticia@exemplo.invalid", Guid.Empty, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = new BancoLento(antes);
        var cache = Montar(banco);

        cache.Tentar(antes.Id);                         // a releitura de fundo lê o carimbo velho e fica presa no "banco"
        await banco.PrimeiraLeituraComecou.Task.WaitAsync(TimeSpan.FromSeconds(10));

        banco.Atual = depois;                            // a senha foi trocada e salva: carimbo novo
        cache.Mudou(antes.Id);                           // aviso de mudança: vence a foto e relê
        await banco.AteConcluir(1);                      // a releitura do aviso terminou, com o carimbo novo

        banco.Soltar();                                  // só agora a leitura velha termina
        await banco.AteConcluir(3);                      // a leitura velha viu a mudança, não gravou e leu de novo (3ª leitura)

        (await cache.ObterAsync(antes.Id))!.Carimbo.Should().Be(depois.CarimboDeSeguranca,
            "a leitura que começou antes do aviso de mudança não vale; a sessão nova não pode cair por ela");
    }

    [Fact]
    public async Task Obter_durante_uma_mudanca_devolve_o_que_o_banco_tem_depois_dela()
    {
        var antes = new Usuario("Pessoa Fictícia", "ficticia@exemplo.invalid", Guid.Empty, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var depois = new Usuario("Pessoa Fictícia", "ficticia@exemplo.invalid", Guid.Empty, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = new BancoLento(antes);
        var cache = Montar(banco);

        var obter = cache.ObterAsync(antes.Id);          // a leitura do pedido lê o carimbo velho e fica presa
        await banco.PrimeiraLeituraComecou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        banco.Atual = depois;
        cache.Mudou(antes.Id);
        await banco.AteConcluir(1);
        banco.Soltar();

        (await obter.WaitAsync(TimeSpan.FromSeconds(10)))!.Carimbo.Should().Be(depois.CarimboDeSeguranca,
            "a mudança chegou no meio da leitura: o pedido relê em vez de devolver o que já venceu");
        (await cache.ObterAsync(antes.Id))!.Carimbo.Should().Be(depois.CarimboDeSeguranca);
    }

    /// <summary>
    /// Rodada v90 (Qualidade, 28/11/2026): o teste de cima caía por tempo no CI e na máquina carregada (3 vezes). O cache voltava ao
    /// CONTEXTO de quem chamou a cada await; no teste, o do xUnit, que tem poucas linhas e estava ocupado com outros testes; na tela, o
    /// circuito do Blazor da pessoa. A conferência da sessão não pode esperar quem chamou ficar livre: o cache usa ConfigureAwait(false).
    /// Aqui o contexto de quem chama NUNCA roda nada: a leitura tem de terminar mesmo assim.
    /// </summary>
    [Fact]
    public async Task Obter_termina_mesmo_com_o_contexto_de_quem_chamou_ocupado()
    {
        var antes = new Usuario("Pessoa Fictícia", "ficticia@exemplo.invalid", Guid.Empty, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = new BancoLento(antes);
        var cache = Montar(banco);

        Task<FotoDeAcesso?> obter;
        var deQuemChamou = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new ContextoOcupado());
        try
        {
            obter = cache.ObterAsync(antes.Id);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(deQuemChamou);
        }

        await banco.PrimeiraLeituraComecou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        banco.Soltar();
        (await obter.WaitAsync(TimeSpan.FromSeconds(10)))!.Carimbo.Should().Be(antes.CarimboDeSeguranca,
            "o cache não depende de quem chamou estar livre");
    }

    /// <summary>O contexto de quem chamou, ocupado para sempre: guarda o que pedem e nunca roda.</summary>
    private sealed class ContextoOcupado : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }

        public override void Send(SendOrPostCallback d, object? state) => throw new InvalidOperationException("ocupado");
    }

    private static CacheDeAcessos Montar(BancoLento banco)
    {
        var servicos = new ServiceCollection().AddSingleton(banco.Porta()).BuildServiceProvider();
        return new CacheDeAcessos(servicos.GetRequiredService<IServiceScopeFactory>(), new CatalogoDePermissoes(Array.Empty<Type>()),
            TimeProvider.System, NullLogger<CacheDeAcessos>.Instance);
    }

    /// <summary>O repositório de acesso só com o que o cache usa; a primeira leitura do usuário fica presa até <see cref="Soltar"/>.</summary>
    private sealed class BancoLento(Usuario inicial)
    {
        private readonly TaskCompletionSource _solta = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Perfil _perfil = new("Financeiro", todasAsPermissoes: false, PerfilDePartida.Nenhum, []);
        private int _leituras;
        private int _concluidas;
        private readonly TaskCompletionSource[] _concluiu = [.. Enumerable.Range(0, 8).Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))];

        public Usuario Atual { get; set; } = inicial;

        public TaskCompletionSource PrimeiraLeituraComecou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Soltar() => _solta.TrySetResult();

        /// <summary>Até <paramref name="n"/> leituras terminarem (sinal, não espera de tempo).</summary>
        public Task AteConcluir(int n) => _concluiu[n].Task.WaitAsync(TimeSpan.FromSeconds(10));

        public async Task<Usuario?> UsuarioAsync()
        {
            var lido = Atual;
            if (Interlocked.Increment(ref _leituras) == 1)
            {
                PrimeiraLeituraComecou.TrySetResult();
                await _solta.Task.ConfigureAwait(false);   // o banco não volta ao contexto de quem chamou; o cache é que é testado
            }

            var n = Interlocked.Increment(ref _concluidas);
            if (n < _concluiu.Length) _concluiu[n].TrySetResult();
            return lido;
        }

        public IRepositorioDeAcesso Porta()
        {
            var porta = DispatchProxy.Create<IRepositorioDeAcesso, Porta>();
            ((Porta)(object)porta).Banco = this;
            return porta;
        }

        public Task<Perfil?> PerfilAsync() => Task.FromResult<Perfil?>(_perfil);
    }

    /// <summary>Repassa UsuarioAsync e PerfilAsync ao banco lento; o resto não é usado pelo cache.</summary>
    public class Porta : DispatchProxy
    {
        internal object Banco { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            ArgumentNullException.ThrowIfNull(targetMethod);
            var banco = (BancoLento)Banco;
            return targetMethod.Name switch
            {
                nameof(IRepositorioDeAcesso.UsuarioAsync) => banco.UsuarioAsync(),
                nameof(IRepositorioDeAcesso.PerfilAsync) => banco.PerfilAsync(),
                _ => throw new NotSupportedException(targetMethod.Name),
            };
        }
    }
}
