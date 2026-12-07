using CDML.Aplicacao.Recursos;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Infraestrutura.Persistencia;
using CDML.Infraestrutura.Persistencia.Financeiro;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FluentAssertions;
using Npgsql;

namespace CDML.Testes.Financeiro.Apoio;

/// <summary>Teste que precisa de PostgreSQL de verdade: pulado (com o motivo) quando CDML_TESTES_POSTGRES não está definida.</summary>
public sealed class FatoComBancoAttribute : FactAttribute
{
    public FatoComBancoAttribute()
    {
        if (string.IsNullOrWhiteSpace(AmbienteComBanco.Conexao))
        {
            Skip = "Defina CDML_TESTES_POSTGRES para rodar os testes com PostgreSQL de verdade.";
        }
    }
}

/// <summary>
/// Um banco novo por teste, copiado de um modelo criado uma vez por execução (CREATE DATABASE …
/// TEMPLATE): rápido e sem um teste enxergar o outro. Serviços reais do financeiro; falsos só para o
/// mundo de fora (relógio, usuário, calendário, extrato, PIX, arquivos).
/// </summary>
public sealed class AmbienteComBanco : IAsyncDisposable
{
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private static string? _modelo;
    private readonly ServiceProvider _provedor;
    private readonly List<IServiceScope> _escopos = [];
    private readonly string _nomeDoBanco;

    private AmbienteComBanco(string nomeDoBanco, DateOnly hoje)
    {
        _nomeDoBanco = nomeDoBanco;
        Relogio = new RelogioFalso(hoje);
        Usuario = new UsuarioFalso("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var servicos = new ServiceCollection();
        servicos.AddDbContext<BancoCdml>(o => o.UseNpgsql(ConexaoPara(nomeDoBanco)));
        servicos.AddScoped<IDadosDoFinanceiro, DadosDoFinanceiroEf>();
        servicos.AddSingleton<CDML.Infraestrutura.Persistencia.Recepcao.ExtensoesDaBuscaParecida>();
        servicos.AddScoped<CDML.Aplicacao.Recepcao.BuscaParecida.IBuscaParecidaDePacientes, CDML.Infraestrutura.Persistencia.Recepcao.BuscaParecidaDePacientesNoPostgres>();
        // Rodada v88: a transação que junta casos de uso (o cadastro do profissional completo) e o convite de Usuários e acessos.
        servicos.AddScoped<ITransacaoDoBanco, CDML.Infraestrutura.Persistencia.TransacaoDoBancoEf>();
        servicos.AddSingleton(_ => new CDML.Aplicacao.Acesso.CatalogoDePermissoes(CDML.Aplicacao.Acesso.CatalogoDePermissoes.AssembliesDoSistema()));
        servicos.AddScoped<CDML.Aplicacao.Acesso.IRepositorioDeAcesso, CDML.Infraestrutura.Persistencia.Acesso.RepositorioDeAcesso>();
        servicos.AddSingleton<CDML.Aplicacao.Acesso.IAvisoDeMudancaDeAcesso>(new CDML.Testes.Acesso.Apoio.AvisoFalso());
        servicos.AddScoped<CDML.Aplicacao.Acesso.ServicoDeUsuarios>();
        servicos.AddScoped<CDML.Aplicacao.Portal.IContadorDeFalhasDoPortal, CDML.Infraestrutura.Persistencia.Acesso.FalhasNoBanco>();
        servicos.AddSingleton<IFeriadosLocaisCadastrados, FeriadosLocaisDoBanco>();
        servicos.AddSingleton<IRelogio>(Relogio);
        servicos.AddSingleton<IUsuarioAtual>(Usuario);
        servicos.AddSingleton<ICalendarioDeDiasUteis>(Calendario);
        servicos.AddSingleton<IImportadorDeExtrato>(Importador);
        servicos.AddSingleton<IArmazenamentoDeArquivos>(Arquivos);
        servicos.AddSingleton<IGeradorDePix>(Pix);
        servicos.AddSingleton<IEnvioDeWhatsApp>(WhatsApp);
        // O acesso do paciente ao portal (gerado no cadastro) usa o hash de senha (com poucas iterações nos testes) e o e-mail falso.
        servicos.AddSingleton<CDML.Aplicacao.Acesso.IHashDeSenha>(new CDML.Infraestrutura.Identidade.HashDeSenhaPbkdf2(1_000));
        servicos.AddSingleton<CDML.Aplicacao.Portas.IEnvioDeEmail>(Email);
        // O gerador TISS de verdade (sem rede: os XSD vêm embutidos), para o lote ser validado como em produção.
        servicos.AddSingleton<IGeradorDeLoteTiss, CDML.Integracoes.Tiss.GeradorDeLoteTiss>();
        servicos.AddFinanceiro();
        servicos.AddFaturamento();
        servicos.AddRecepcao();
        servicos.AddConsultorio();
        servicos.AddAnalise();
        servicos.AddRecursos();
        _provedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public static string? Conexao => Environment.GetEnvironmentVariable("CDML_TESTES_POSTGRES");

    public RelogioFalso Relogio { get; }

    public UsuarioFalso Usuario { get; }

    /// <summary>O e-mail que o portal do paciente manda: guarda o que saiu, sem enviar nada.</summary>
    public CDML.Testes.Acesso.Apoio.EmailFalso Email { get; } = new();

    public CalendarioFalso Calendario { get; } = new();

    public ImportadorFalso Importador { get; } = new();

    public ArmazenamentoEmMemoria Arquivos { get; } = new();

    public GeradorDePixFalso Pix { get; } = new();

    /// <summary>O WhatsApp de mentira: grava os pedidos e responde o que o teste mandar (nenhuma chamada à Meta).</summary>
    public CDML.Testes.Recepcao.WhatsAppFalso WhatsApp { get; } = new();

    public static async Task<AmbienteComBanco> CriarAsync(DateOnly? hoje = null)
    {
        var modelo = await ModeloAsync();
        var nome = "cdml_t_" + Guid.NewGuid().ToString("N")[..16];
        await ExecutarAsync($"CREATE DATABASE \"{nome}\" TEMPLATE \"{modelo}\"");
        return new AmbienteComBanco(nome, hoje ?? new DateOnly(2026, 11, 12));
    }

    /// <summary>Serviço num escopo novo (como uma requisição nova da tela).</summary>
    public T Servico<T>()
        where T : notnull
    {
        var escopo = _provedor.CreateScope();
        _escopos.Add(escopo);
        return escopo.ServiceProvider.GetRequiredService<T>();
    }

    /// <summary>Fábrica de escopos, para testar tarefas em segundo plano com os serviços reais.</summary>
    public IServiceScopeFactory Escopos => _provedor.GetRequiredService<IServiceScopeFactory>();

    /// <summary>Banco direto, para conferir o que foi gravado.</summary>
    public BancoCdml Banco() => Servico<BancoCdml>();

    public async ValueTask DisposeAsync()
    {
        foreach (var e in _escopos)
        {
            e.Dispose();
        }

        await _provedor.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await ExecutarAsync($"DROP DATABASE IF EXISTS \"{_nomeDoBanco}\" WITH (FORCE)");
    }

    // ───────────── Cenário de partida (dados fictícios) ─────────────

    public async Task<Guid> PlanoInicialAsync()
    {
        var r = await Servico<IServicoDeCadastrosFinanceiros>().CriarPlanoInicialAsync();
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return Guid.Empty;
    }

    /// <summary>Uma forma de pagamento do plano inicial (o receber em 1 clique não adivinha a forma: TOP5 item 5, v117).</summary>
    public Task<Guid> FormaAsync(TipoDeFormaDePagamento tipo = TipoDeFormaDePagamento.Pix) =>
        Banco().Set<FormaDePagamento>().Where(f => f.Tipo == tipo && f.Ativa).Select(f => f.Id).FirstAsync();

    public async Task<Guid> CategoriaAsync(string codigo)
    {
        var plano = await Servico<IServicoDeCadastrosFinanceiros>().ListarPlanoDeContasAsync(true);
        return plano.Single(c => c.Codigo == codigo).Id;
    }

    public async Task<Guid> ContaAsync(string nome, TipoDeContaFinanceira tipo = TipoDeContaFinanceira.Banco, decimal saldoInicial = 1000m, DateOnly? data = null)
    {
        var r = await Servico<IServicoDeCadastrosFinanceiros>().CriarContaAsync(new DadosDaContaFinanceira(nome, tipo, null, null, null, saldoInicial, data ?? new DateOnly(2026, 9, 1), null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    public async Task<Guid> ContraparteAsync(string nome, TipoDeContraparte tipo = TipoDeContraparte.Paciente)
    {
        var r = await Servico<IServicoDeContrapartes>().CriarAsync(new DadosDaContraparte(tipo, nome, null, null, null, null, null, null, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    /// <summary>Lança um título simples e devolve (título, primeira parcela).</summary>
    /// <summary>
    /// As especialidades do catálogo inicial no cadastro (só elas, sem os exames): o profissional, o tipo, a espera, a retenção e o
    /// retorno escolhem do cadastro, e os testes usam os nomes que a clínica atende.
    /// </summary>
    public async Task EspecialidadesDoCatalogoAsync()
    {
        var servico = Servico<CDML.Aplicacao.Cadastros.Especialidades.IServicoDeEspecialidades>();
        await Usuario.ComAsync(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar, async () =>
        {
            foreach (var e in CDML.Aplicacao.Cadastros.Especialidades.CatalogoInicialDaClinica.Padrao.Especialidades)
            {
                var r = await servico.CriarAsync(new CDML.Aplicacao.Cadastros.Especialidades.DadosDaEspecialidade(e.Nome, e.Profissional, null));
                r.Sucesso.Should().BeTrue(r.Mensagem);
            }
        });
    }

    public async Task<(Guid Titulo, Guid Parcela)> TituloAsync(Aplicacao.Financeiro.NovoTitulo novo)
    {
        var r = await Servico<IServicoDeTitulos>().LancarAsync(novo);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var detalhe = await Servico<IConsultasDoFinanceiro>().ObterTituloAsync(r.Valor);
        return (r.Valor, detalhe!.Parcelas[0].ParcelaId);
    }

    private static string ConexaoPara(string banco) => new NpgsqlConnectionStringBuilder(Conexao) { Database = banco, Pooling = true }.ConnectionString;

    private static async Task<string> ModeloAsync()
    {
        await Trava.WaitAsync();
        try
        {
            if (_modelo is not null)
            {
                return _modelo;
            }

            var nome = "cdml_modelo_" + Guid.NewGuid().ToString("N")[..12];
            await ExecutarAsync($"CREATE DATABASE \"{nome}\"");
            var opcoes = new DbContextOptionsBuilder<BancoCdml>().UseNpgsql(ConexaoPara(nome)).Options;
            await using (var banco = new BancoCdml(opcoes))
            {
                await banco.Database.EnsureCreatedAsync();
            }

            NpgsqlConnection.ClearAllPools();
            _modelo = nome;
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
            {
                try
                {
                    ExecutarAsync($"DROP DATABASE IF EXISTS \"{nome}\" WITH (FORCE)").GetAwaiter().GetResult();
                }
                catch (NpgsqlException)
                {
                    // Sem banco no fim da execução: o modelo fica para a próxima limpeza.
                }
            };
            return nome;
        }
        finally
        {
            Trava.Release();
        }
    }

    private static async Task ExecutarAsync(string sql)
    {
        var manutencao = new NpgsqlConnectionStringBuilder(Conexao) { Database = "postgres", Pooling = false }.ConnectionString;
        await using var conexao = new NpgsqlConnection(manutencao);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync();
    }
}
