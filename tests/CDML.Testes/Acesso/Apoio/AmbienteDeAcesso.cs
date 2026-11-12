using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Infraestrutura.Identidade;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Acesso;
using CDML.Web.Entrada.Sessao;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Acesso.Apoio;

/// <summary>
/// Os serviços de acesso de verdade sobre um PostgreSQL de verdade, com relógio, e-mail e
/// usuário atual falsos. Cada <see cref="Escopo"/> é um pedido: banco novo, mesma base.
/// </summary>
public sealed class AmbienteDeAcesso : IAsyncDisposable
{
    private readonly ServiceProvider _servicos;

    private AmbienteDeAcesso(BancoDeTeste banco, ServiceProvider servicos)
    {
        Banco = banco;
        _servicos = servicos;
    }

    public BancoDeTeste Banco { get; }

    public RelogioFalso Relogio { get; } = new();

    public UsuarioAtualFalso UsuarioAtual { get; } = new();

    public AvisoFalso Aviso { get; } = new();

    public EmailFalso Email { get; } = new();

    public static async Task<AmbienteDeAcesso> CriarAsync()
    {
        var banco = await BancoDeTeste.CriarAsync();
        AmbienteDeAcesso? ambiente = null;
        var servicos = new ServiceCollection();
        servicos.AddAcessoNaAplicacao();
        servicos.AddDbContext<BancoCdml>(o => o.UseNpgsql(banco.Conexao));
        servicos.AddScoped<IRepositorioDeAcesso, RepositorioDeAcesso>();
        servicos.AddSingleton<IHashDeSenha>(new HashDeSenhaPbkdf2(1_000));
        servicos.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        servicos.AddSingleton<IProtecaoDeSegredos, ProtecaoDeSegredos>();
        servicos.AddSingleton<IRelogio>(_ => ambiente!.Relogio);
        servicos.AddSingleton<IUsuarioAtual>(_ => ambiente!.UsuarioAtual);
        servicos.AddSingleton<IAvisoDeMudancaDeAcesso>(_ => ambiente!.Aviso);
        servicos.AddSingleton<IEnvioDeEmail>(_ => ambiente!.Email);
        ambiente = new AmbienteDeAcesso(banco, servicos.BuildServiceProvider(validateScopes: true));
        return ambiente;
    }

    public AsyncServiceScope Escopo() => _servicos.CreateAsyncScope();

    public async Task<T> ComAsync<T>(Func<IServiceProvider, Task<T>> acao)
    {
        await using var escopo = Escopo();
        return await acao(escopo.ServiceProvider);
    }

    public Task<T> EntradaAsync<T>(Func<ServicoDeEntrada, Task<T>> acao) => ComAsync(s => acao(s.GetRequiredService<ServicoDeEntrada>()));

    public Task<T> UsuariosAsync<T>(Func<ServicoDeUsuarios, Task<T>> acao) => ComAsync(s => acao(s.GetRequiredService<ServicoDeUsuarios>()));

    public CatalogoDePermissoes Catalogo => _servicos.GetRequiredService<CatalogoDePermissoes>();

    /// <summary>Lê do banco num contexto novo (o que está gravado, não o que está em memória).</summary>
    public async Task<T> LerAsync<T>(Func<BancoCdml, Task<T>> leitura)
    {
        await using var banco = Banco.NovoContexto();
        return await leitura(banco);
    }

    public Task<Usuario> UsuarioAsync(string email) =>
        LerAsync(b => b.Set<Usuario>().AsNoTracking().SingleAsync(u => u.Email == email));

    public Task<List<EventoDeAcesso>> TrilhaAsync() =>
        LerAsync(b => b.Set<EventoDeAcesso>().AsNoTracking().OrderBy(e => e.Id).ToListAsync());

    /// <summary>
    /// Cria o primeiro gestor e o leva até a sessão (senha própria + aplicativo). Devolve o
    /// segredo do aplicativo, para o teste gerar códigos, e a senha escolhida.
    /// </summary>
    public async Task<(Guid Id, byte[] Segredo, string Senha)> GestorProntoAsync(string email = "gestor@clinica.exemplo", string senha = "cafe forte com pao de queijo")
    {
        var provisoria = (await ComAsync(s => s.GetRequiredService<PreparacaoDoAcesso>().CriarPrimeiroGestorAsync("Gestor de Teste", email))).SegredoParaMostrarUmaVez!;
        return await LevarAteASessaoAsync(email, provisoria, senha);
    }

    /// <summary>Senha provisória → senha própria → aplicativo cadastrado.</summary>
    public async Task<(Guid Id, byte[] Segredo, string Senha)> LevarAteASessaoAsync(string email, string provisoria, string senha)
    {
        var passo1 = await EntradaAsync(e => e.ConferirSenhaAsync(email, provisoria, "teste"));
        var id = passo1.UsuarioId!.Value;
        await EntradaAsync(e => e.TrocarSenhaProvisoriaAsync(id, senha, senha, "teste"));
        var novo = (await EntradaAsync(e => e.NovoSegundoFatorAsync(id)))!;
        var segredo = Base32.Decodificar(novo.SegredoBase32);
        var codigo = Totp.Codigo(segredo, Totp.Passo(Relogio.Agora));
        var cadastro = await EntradaAsync(e => e.ConfirmarSegundoFatorAsync(id, novo.SegredoBase32, codigo, "teste"));
        if (cadastro.Entrada.Etapa != EtapaDaEntrada.Concluida)
        {
            throw new InvalidOperationException("O gestor de teste não chegou à sessão: " + cadastro.Entrada.Frase);
        }

        Relogio.Avancar(TimeSpan.FromSeconds(Totp.SegundosPorPasso));
        return (id, segredo, senha);
    }

    /// <summary>O usuário atual passa a ser esta pessoa, com as permissões efetivas dela (lidas do banco).</summary>
    public async Task SerAsync(Guid id)
    {
        var (usuario, perfil) = await LerAsync(async b =>
        {
            var u = await b.Set<Usuario>().AsNoTracking().SingleAsync(x => x.Id == id);
            return (u, await b.Set<Perfil>().AsNoTracking().SingleAsync(p => p.Id == u.PerfilId));
        });
        UsuarioAtual.Id = id;
        UsuarioAtual.Permissoes.Clear();
        UsuarioAtual.Permissoes.UnionWith(usuario.PermissoesEfetivas(perfil, Catalogo.Codigos));
    }

    public string CodigoAgora(byte[] segredo) => Totp.Codigo(segredo, Totp.Passo(Relogio.Agora));

    public async ValueTask DisposeAsync()
    {
        await _servicos.DisposeAsync();
        await Banco.DisposeAsync();
    }
}
