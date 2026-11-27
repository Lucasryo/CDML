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
        await banco.Esperar(leituras: 2, concluidas: 1);  // a releitura do aviso terminou, com o carimbo novo

        banco.Soltar();                                  // só agora a leitura velha termina
        await banco.Esperar(leituras: 2, concluidas: 2);
        await Task.Delay(50);                            // deixa a continuação da leitura velha gravar (se fosse gravar)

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
        await banco.Esperar(leituras: 2, concluidas: 1);
        banco.Soltar();

        (await obter.WaitAsync(TimeSpan.FromSeconds(10)))!.Carimbo.Should().Be(depois.CarimboDeSeguranca,
            "a mudança chegou no meio da leitura: o pedido relê em vez de devolver o que já venceu");
        (await cache.ObterAsync(antes.Id))!.Carimbo.Should().Be(depois.CarimboDeSeguranca);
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

        public Usuario Atual { get; set; } = inicial;

        public TaskCompletionSource PrimeiraLeituraComecou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Soltar() => _solta.TrySetResult();

        public async Task Esperar(int leituras, int concluidas = 0)
        {
            var limite = DateTime.UtcNow.AddSeconds(10);
            while (Volatile.Read(ref _leituras) < leituras || Volatile.Read(ref _concluidas) < concluidas)
            {
                if (DateTime.UtcNow > limite)
                {
                    throw new TimeoutException($"leituras {_leituras}, concluídas {_concluidas}");
                }

                await Task.Delay(5);
            }
        }

        public async Task<Usuario?> UsuarioAsync()
        {
            var lido = Atual;
            if (Interlocked.Increment(ref _leituras) == 1)
            {
                PrimeiraLeituraComecou.TrySetResult();
                await _solta.Task;
            }

            Interlocked.Increment(ref _concluidas);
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
