using System.Data.Common;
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
using CDML.Web.Contratos;
using CDML.Web.Entrada;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Telas;

/// <summary>
/// v96 (Chefe, 30/11/2026): o banco da produção ficou sem conexão livre 20 vezes desde 20/11, sempre em horário de uso; o Servidor
/// mediu 28 conexões abertas no mesmo segundo ao abrir uma tela. Cada chamada a um contrato de tela abre o próprio escopo e o próprio
/// BancoCdml (PorOperacao); a tela com Task.WhenAll, a moldura e os componentes filhos chamavam juntos. Agora o circuito tem um teto
/// (<see cref="LimiteDeLeituras"/>). Aqui, num PostgreSQL de verdade e com o registro do Program.cs, todas as leituras que a moldura, a
/// Recepção do dia e a Ficha do paciente fazem ao abrir saem AO MESMO TEMPO (o pior caso), e um interceptador conta as conexões
/// abertas juntas. Para a contagem não depender da velocidade da máquina, cada conexão aberta fica presa até o teste soltar: o teste
/// solta quando já não há como abrir outra (as que têm vaga estão presas no banco; as outras, na fila do limite).
/// </summary>
[Collection(CDML.Testes.Telas.Apoio.SemParalelo.Nome)]
public sealed class ConexoesAoMesmoTempoNoBancoTests
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(30);

    [FatoComPostgres]
    public async Task Abrir_a_Recepcao_do_dia_e_a_Ficha_nunca_passa_do_teto_de_conexoes_ao_mesmo_tempo()
    {
        var contador = new ContadorDeConexoes();
        await using var app = await AplicacaoAsync(contador, comLimite: true);
        await using var circuito = app.Services.CreateAsyncScope();
        var limite = circuito.ServiceProvider.GetRequiredService<LimiteDeLeituras>();

        var leituras = LeiturasAoAbrir(circuito.ServiceProvider);
        var concluidas = 0;
        var semComoAbrirOutra = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Ninguém mais consegue abrir conexão: as vagas estão todas presas no banco e o resto espera na fila (ou já terminou sem ir ao banco).
        void Conferir()
        {
            if (contador.Abertas >= LimiteDeLeituras.PorCircuito && contador.Abertas + limite.NaFila + Volatile.Read(ref concluidas) >= leituras.Count)
                semComoAbrirOutra.TrySetResult();
        }

        contador.Mudou += Conferir;
        limite.FilaMudou += _ => Conferir();
        var tarefas = leituras.Select(async ler =>
        {
            try { await ler().ConfigureAwait(false); }
            finally
            {
                Interlocked.Increment(ref concluidas);
                Conferir();
            }
        }).ToList();

        await semComoAbrirOutra.Task.WaitAsync(Prazo);
        contador.Maximo.Should().Be(LimiteDeLeituras.PorCircuito, "com as vagas presas no banco, as outras leituras esperam na fila, sem conexão");
        limite.NaFila.Should().BeGreaterThan(0, "a página pede mais leituras do que o teto: alguma espera a vez");

        contador.Soltar();
        await Task.WhenAll(tarefas).WaitAsync(Prazo);
        contador.Maximo.Should().BeLessThanOrEqualTo(LimiteDeLeituras.PorCircuito,
            "a página inteira (moldura, Recepção do dia e Ficha) abre no máximo o teto de conexões ao mesmo tempo, por circuito");
        contador.Abertas.Should().Be(0, "toda conexão voltou ao pool");
        contador.Maximo.Should().BeLessThan(4, "v98 (Chefe, 30/11/2026): menos de 4 conexões por circuito");
    }

    /// <summary>
    /// A prova do contrário: sem o limite, as mesmas leituras abrem juntas bem mais conexões que o teto. O contador enxerga o
    /// problema da produção, e o teste de cima reprovaria sem o <see cref="LimiteDeLeituras"/>.
    /// </summary>
    [FatoComPostgres]
    public async Task Controle_sem_o_limite_a_mesma_pagina_passa_do_teto()
    {
        var contador = new ContadorDeConexoes();
        await using var app = await AplicacaoAsync(contador, comLimite: false);
        await using var circuito = app.Services.CreateAsyncScope();
        circuito.ServiceProvider.GetService<LimiteDeLeituras>().Should().BeNull();

        var leituras = LeiturasAoAbrir(circuito.ServiceProvider);
        var acima = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        contador.Mudou += () =>
        {
            if (contador.Abertas >= LimiteDeLeituras.PorCircuito + 3) acima.TrySetResult();
        };
        var tarefas = leituras.Select(ler => ler()).ToList();

        await acima.Task.WaitAsync(Prazo);
        contador.Soltar();
        await Task.WhenAll(tarefas).WaitAsync(Prazo);
        contador.Maximo.Should().BeGreaterThan(LimiteDeLeituras.PorCircuito, "sem o teto, cada chamada abre a própria conexão ao mesmo tempo");
    }

    /// <summary>
    /// O que abre junto ao entrar na Recepção do dia e na Ficha: a moldura (contagens do menu, recursos desligados, chat), a Recepção
    /// do dia (LerApoioAsync + fila + mesa + pacotes) e a Ficha (recursos, pacotes, ficha, histórico, anexos, horários).
    /// </summary>
    private static List<Func<Task>> LeiturasAoAbrir(IServiceProvider circuito)
    {
        var hoje = new DateOnly(2026, 11, 30);
        var paciente = Guid.NewGuid();
        var contagens = circuito.GetRequiredService<CDML.Web.Moldura.IContagensDoMenu>();
        var recursos = circuito.GetRequiredService<CDML.Aplicacao.Recursos.IServicoDeRecursos>();
        var chat = circuito.GetRequiredService<IChatNaTela>();
        var fila = circuito.GetRequiredService<IFilaNaTela>();
        var agenda = circuito.GetRequiredService<IAgendaNaTela>();
        var pacientes = circuito.GetRequiredService<IPacientesNaTela>();
        var mesa = circuito.GetRequiredService<IMesaNaTela>();
        var pacotes = circuito.GetRequiredService<IPacotesNaTela>();
        var consultorio = circuito.GetRequiredService<IConsultorioNaTela>();
        return
        [
            () => contagens.LerAsync(), () => recursos.DesligadosAsync(), () => chat.NaoLidasAsync(),
            () => fila.SalasAsync(), () => fila.ConfiguracaoAsync(), () => agenda.AvisosAsync(), () => pacientes.ConveniosAsync(),
            () => agenda.ProfissionaisAsync(), () => agenda.FilaAsync(hoje), () => mesa.MesaAsync(hoje), () => pacotes.CatalogoAsync(true),
            () => recursos.EstaLigadoAsync(CDML.Dominio.Recursos.CatalogoDeRecursos.Crm), () => pacotes.DoPacienteAsync(paciente),
            () => pacientes.ObterAsync(paciente), () => consultorio.HistoricoAsync(paciente), () => consultorio.AnexosAsync(paciente),
            () => agenda.DoPacienteAsync(paciente),
        ];
    }

    /// <summary>Conta as conexões abertas ao mesmo tempo; cada uma aberta fica presa até <see cref="Soltar"/>.</summary>
    private sealed class ContadorDeConexoes : DbConnectionInterceptor
    {
        private readonly TaskCompletionSource _solta = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _abertas;
        private int _maximo;

        public int Abertas => Volatile.Read(ref _abertas);

        public int Maximo => Volatile.Read(ref _maximo);

        public event Action? Mudou;

        public void Soltar() => _solta.TrySetResult();

        private void Abriu()
        {
            var agora = Interlocked.Increment(ref _abertas);
            int antes;
            do { antes = Volatile.Read(ref _maximo); }
            while (agora > antes && Interlocked.CompareExchange(ref _maximo, agora, antes) != antes);
            Mudou?.Invoke();
        }

        private void Fechou()
        {
            Interlocked.Decrement(ref _abertas);
            Mudou?.Invoke();
        }

        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Abriu();
            // Presa até o teste soltar (o prazo só evita prender a suíte se algo der errado).
            try { await _solta.Task.WaitAsync(Prazo, cancellationToken).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }

        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Abriu();

        public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
        {
            Fechou();
            return Task.CompletedTask;
        }

        public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData) => Fechou();
    }

    /// <summary>A aplicação com os registros do Program.cs, na mesma ordem, sobre um banco de teste, com o contador nas conexões.</summary>
    private static async Task<AplicacaoDeTeste> AplicacaoAsync(ContadorDeConexoes contador, bool comLimite)
    {
        var banco = await BancoDeTeste.CriarAsync();
        var pasta = Directory.CreateTempSubdirectory("cdml-chaves-").FullName;
        var b = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testes", ApplicationName = typeof(RegistroDasTelas).Assembly.GetName().Name });
        b.Configuration["ConnectionStrings:Clinica"] = banco.Conexao;
        b.Configuration["Acesso:PastaDasChaves"] = pasta;
        b.Configuration["Cobranca:TarefaLigada"] = "false";
        b.Configuration["Financeiro:TarefasLigadas"] = "false";
        b.Logging.ClearProviders();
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
        if (!comLimite) b.Services.RemoveAll<LimiteDeLeituras>();

        // O contador entra nas opções do BancoCdml que o AddInfraestrutura registrou (mesma conexão, mais o interceptador).
        var original = b.Services.Last(d => d.ServiceType == typeof(DbContextOptions<BancoCdml>));
        b.Services.Remove(original);
        b.Services.Add(new ServiceDescriptor(typeof(DbContextOptions<BancoCdml>), sp =>
            new DbContextOptionsBuilder<BancoCdml>((DbContextOptions<BancoCdml>)original.ImplementationFactory!(sp)).AddInterceptors(contador).Options, original.Lifetime));

        b.Services.AddScoped<IUsuarioAtual, QuemPodeTudo>();
        return new AplicacaoDeTeste(b.Build(), banco, pasta);
    }

    private sealed class QuemPodeTudo : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Gestora Exemplo";

        public bool Pode(string permissao) => true;
    }

    private sealed class AplicacaoDeTeste(WebApplication app, BancoDeTeste banco, string pasta) : IAsyncDisposable
    {
        public IServiceProvider Services => app.Services;

        public async ValueTask DisposeAsync()
        {
            await app.DisposeAsync();
            await banco.DisposeAsync();
            Directory.Delete(pasta, recursive: true);
        }
    }
}
