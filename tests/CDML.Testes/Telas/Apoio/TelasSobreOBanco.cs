using System.Data.Common;
using Bunit;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Treinamento;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Recepcao;
using CDML.Infraestrutura.Treinamento;
using CDML.Integracoes;
using CDML.Testes.Acesso.Apoio;
using CDML.Web;
using CDML.Web.Entrada;
using CDML.Web.Ligacoes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace CDML.Testes.Telas.Apoio;

/// <summary>
/// v98 (Chefe, 30/11/2026, "50 conexões com 2 ou 3 pessoas"): as telas DE VERDADE (bUnit) sobre os serviços de verdade (o registro
/// do Program.cs, na mesma ordem) e um PostgreSQL de teste, com um contador nas conexões e nos comandos SQL. O contexto do bUnit é o
/// circuito: um <see cref="Ligacoes.LimiteDeLeituras"/> para tudo o que a moldura e a tela pedem, como no navegador.
/// </summary>
public sealed class TelasSobreOBanco : TestContext
{
    private readonly BancoDeTeste _banco;
    private readonly string _pasta;

    private TelasSobreOBanco(BancoDeTeste banco, string pasta, ContadorDoBanco contador)
    {
        _banco = banco;
        _pasta = pasta;
        Contador = contador;
    }

    public ContadorDoBanco Contador { get; }

    public BancoDeTeste Banco => _banco;

    public static async Task<TelasSobreOBanco> CriarAsync(Action<IServiceCollection>? ajustar = null)
    {
        var banco = await BancoDeTeste.CriarAsync();
        var pasta = Directory.CreateTempSubdirectory("cdml-telas-banco-").FullName;
        var contador = new ContadorDoBanco();
        var t = new TelasSobreOBanco(banco, pasta, contador);
        t.JSInterop.Mode = JSRuntimeMode.Loose;
        ContextoDasTelas.DefaultWaitTimeout = TimeSpan.FromSeconds(30);

        var b = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testes", ApplicationName = typeof(RegistroDasTelas).Assembly.GetName().Name });
        b.Configuration["ConnectionStrings:Clinica"] = banco.Conexao;
        b.Configuration["Acesso:PastaDasChaves"] = pasta;
        b.Configuration["Arquivos:Pasta"] = pasta;
        b.Configuration["Cobranca:TarefaLigada"] = "false";
        b.Configuration["Financeiro:TarefasLigadas"] = "false";
        b.Services.AddInfraestrutura(b.Configuration);
        b.Services.AddIntegracoes(b.Configuration);
        b.Services.AddAcesso(b.Configuration, b.Environment);
        b.Services.AddFinanceiro();
        b.Services.AddFaturamento();
        b.Services.AddRecepcao();
        b.Services.AddConsultorio();
        b.Services.AddDicom();
        b.Services.AddAnalise();
        b.Services.AddRecursos(b.Environment.EnvironmentName);
        b.Services.AddCobranca();
        b.Services.AddCobrancaNaInfraestrutura(b.Configuration);
        b.Services.AddWhatsAppNaInfraestrutura(b.Configuration);
        b.Services.AddPedidosDoPortalNaInfraestrutura(b.Configuration);
        b.Services.AddTreinamento();
        b.Services.AddTreinamentoNaInfraestrutura(b.Configuration);
        b.Services.AddTelas();

        var original = b.Services.Last(d => d.ServiceType == typeof(DbContextOptions<BancoCdml>));
        b.Services.Remove(original);
        b.Services.Add(new ServiceDescriptor(typeof(DbContextOptions<BancoCdml>), sp =>
            new DbContextOptionsBuilder<BancoCdml>((DbContextOptions<BancoCdml>)original.ImplementationFactory!(sp)).AddInterceptors(contador).Options, original.Lifetime));
        b.Services.AddScoped<IUsuarioAtual, GestoraQuePodeTudo>();
        ajustar?.Invoke(b.Services);

        // O que o bUnit já põe (navegação, JS, renderizador) fica com o bUnit; o resto vem do registro do sistema. Sem os serviços
        // em segundo plano: a medição é da tela, não das tarefas.
        var doBunit = t.Services.Select(d => d.ServiceType).ToHashSet();
        foreach (var d in b.Services)
        {
            if (doBunit.Contains(d.ServiceType) || d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService)
                || d.ServiceType == typeof(NavigationManager) || d.ServiceType == typeof(IJSRuntime)) continue;
            t.Services.Add(d);
        }

        t.Services.AddSingleton<ILoggerFactory>(Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        t.Services.AddSingleton(typeof(ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        return t;
    }

    /// <summary>A configuração do semeador fictício sobre este banco (os mesmos dados do teste de uso).</summary>
    public IConfiguration ConfiguracaoDoSemeador() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:Clinica"] = _banco.Conexao,
        ["Arquivos:Pasta"] = _pasta,
        ["Financeiro:TarefasLigadas"] = "false",
        ["Cobranca:TarefaLigada"] = "false",
    }).Build();

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        _banco.DisposeAsync().AsTask().GetAwaiter().GetResult();
        try { Directory.Delete(_pasta, recursive: true); }
        catch (IOException) { }
    }

    public sealed class GestoraQuePodeTudo : IUsuarioAtual
    {
        public static readonly Guid IdFixo = Guid.Parse("0e5f0000-0000-4000-9000-000000000098");

        public Guid? Id => IdFixo;

        public string Nome => "Gestora Exemplo";

        public bool Pode(string permissao) => true;
    }
}

/// <summary>
/// Conta as conexões abertas juntas (o máximo), as abertas no total e os comandos SQL. Não segura nada. Cada conexão conta uma vez:
/// sai ao fechar OU ao ser descartada aberta (o banco descartado dentro de uma transação não passa pelo "fechou").
/// </summary>
public sealed class ContadorDoBanco : DbConnectionInterceptor, IDbCommandInterceptor
{
    private readonly HashSet<DbConnection> _vivas = new(ReferenceEqualityComparer.Instance);
    private int _maximo, _aberturas, _comandos;

    public int Abertas
    {
        get { lock (_vivas) return _vivas.Count; }
    }

    public int Maximo => Volatile.Read(ref _maximo);

    public int Aberturas => Volatile.Read(ref _aberturas);

    public int Comandos => Volatile.Read(ref _comandos);

    /// <summary>Só para a medição: quantas vezes cada texto de comando rodou (nulo = não guarda).</summary>
    public Dictionary<string, int>? Textos { get; set; }

    /// <summary>Uma conexão abriu ou fechou: o teste espera o banco sossegar por sinal (lição 34).</summary>
    public event Action? Mudou;

    public void Zerar()
    {
        Volatile.Write(ref _maximo, Abertas);
        Volatile.Write(ref _aberturas, 0);
        Volatile.Write(ref _comandos, 0);
    }

    private void Abriu(DbConnection conexao)
    {
        Interlocked.Increment(ref _aberturas);
        int agora;
        lock (_vivas)
        {
            _vivas.Add(conexao);
            agora = _vivas.Count;
        }

        int antes;
        do { antes = Volatile.Read(ref _maximo); }
        while (agora > antes && Interlocked.CompareExchange(ref _maximo, agora, antes) != antes);
        Mudou?.Invoke();
    }

    private void Saiu(DbConnection conexao)
    {
        bool estava;
        lock (_vivas) estava = _vivas.Remove(conexao);
        if (estava) Mudou?.Invoke();
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Abriu(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Abriu(connection);
        return Task.CompletedTask;
    }

    public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData) => Saiu(connection);

    public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
    {
        Saiu(connection);
        return Task.CompletedTask;
    }

    public override void ConnectionDisposed(DbConnection connection, ConnectionEndEventData eventData) => Saiu(connection);

    public override Task ConnectionDisposedAsync(DbConnection connection, ConnectionEndEventData eventData)
    {
        Saiu(connection);
        return Task.CompletedTask;
    }

    public DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
    {
        Interlocked.Increment(ref _comandos);
        if (Textos is { } t)
        {
            var texto = result.CommandText.Replace('\n', ' ');
            lock (t) t[texto] = t.GetValueOrDefault(texto) + 1;
        }

        return result;
    }
}
