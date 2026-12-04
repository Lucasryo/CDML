using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Infraestrutura.Cobranca;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using static CDML.Testes.Cobranca.Fabrica;

namespace CDML.Testes.Cobranca;

public class TarefaDaReguaTests
{
    private static ServiceProvider Montar(RepositorioEmMemoria repositorio, TitulosFalsos titulos, EmailFalso email, Dictionary<string, string?>? config = null)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(config ?? []).Build();
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddCobranca();
        servicos.AddCobrancaNaInfraestrutura(configuracao);

        // O que quem integra liga: portas do financeiro, da clínica e das integrações.
        servicos.AddSingleton<IRepositorioDaCobranca>(repositorio);
        servicos.AddSingleton<ILeituraDeTitulosParaCobranca>(titulos);
        servicos.AddSingleton<IDadosDaClinicaParaCobranca>(new ClinicaFalsa());
        servicos.AddSingleton<IGeradorDePix>(new PixFalso());
        servicos.AddSingleton<IEnvioDeEmail>(email);
        servicos.AddSingleton<ICalendarioDeDiasUteis>(new CalendarioFalso());
        servicos.AddSingleton<IRelogio>(RelogioFalso.Em(2027, 3, 8));
        servicos.AddSingleton<IUsuarioAtual>(UsuarioFalso.ComTudo());
        return servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    [Fact]
    public async Task Tarefa_registrada_roda_uma_rodada_pelo_conteiner()
    {
        var repositorio = new RepositorioEmMemoria();
        var titulos = new TitulosFalsos();
        titulos.Parcelas.Add(Parcela(D(11)));
        var email = new EmailFalso();
        await using var provedor = Montar(repositorio, titulos, email);

        await using (var escopo = provedor.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<ConfiguracaoDaRegua>().LigarAsync(true)).Ok.Should().BeTrue();
        }

        var tarefa = provedor.GetServices<IHostedService>().OfType<TarefaDaReguaDeCobranca>().Single();
        await tarefa.RodarUmaVezAsync(CancellationToken.None);

        email.Enviadas.Should().ContainSingle();
        provedor.GetRequiredService<OpcoesDaReguaDeCobranca>().IntervaloEmMinutos.Should().Be(10);
    }

    /// <summary>
    /// v111 (dono, 03/12/2026: "desligado some de verdade"): com a régua desligada em Configuração › Recursos, a rodada de fundo
    /// não manda nada; ligada de novo, manda (vale na rodada seguinte, sem reiniciar). Falha ao ler o recurso: ligado.
    /// </summary>
    [Theory]
    [InlineData(false, false, 0, "régua desligada em Recursos: a rotina de fundo não age")]
    [InlineData(true, false, 1, "ligada: a rodada envia")]
    [InlineData(false, true, 1, "a leitura do recurso falhou: vale o padrão, ligado")]
    public async Task Com_o_recurso_da_regua_desligado_a_rodada_nao_envia_e_ligado_ou_sem_leitura_envia(bool ligado, bool explodir, int enviadas, string porque)
    {
        var repositorio = new RepositorioEmMemoria();
        var titulos = new TitulosFalsos();
        titulos.Parcelas.Add(Parcela(D(11)));
        var email = new EmailFalso();
        var recursos = new RecursosFalsos { Ligado = ligado, Explodir = explodir };
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        var servicos = new ServiceCollection();
        servicos.AddLogging();
        servicos.AddCobranca();
        servicos.AddCobrancaNaInfraestrutura(configuracao);
        servicos.AddSingleton<IRepositorioDaCobranca>(repositorio);
        servicos.AddSingleton<ILeituraDeTitulosParaCobranca>(titulos);
        servicos.AddSingleton<IDadosDaClinicaParaCobranca>(new ClinicaFalsa());
        servicos.AddSingleton<IGeradorDePix>(new PixFalso());
        servicos.AddSingleton<IEnvioDeEmail>(email);
        servicos.AddSingleton<ICalendarioDeDiasUteis>(new CalendarioFalso());
        servicos.AddSingleton<IRelogio>(RelogioFalso.Em(2027, 3, 8));
        servicos.AddSingleton<IUsuarioAtual>(UsuarioFalso.ComTudo());
        servicos.AddSingleton<CDML.Aplicacao.Recursos.IServicoDeRecursos>(recursos);
        await using var provedor = servicos.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using (var escopo = provedor.CreateAsyncScope())
        {
            (await escopo.ServiceProvider.GetRequiredService<ConfiguracaoDaRegua>().LigarAsync(true)).Ok.Should().BeTrue();
        }

        var tarefa = provedor.GetServices<IHostedService>().OfType<TarefaDaReguaDeCobranca>().Single();
        await tarefa.RodarUmaVezAsync(CancellationToken.None);
        email.Enviadas.Should().HaveCount(enviadas, porque);
        if (!explodir) recursos.Perguntas.Should().Equal([(CDML.Dominio.Recursos.CatalogoDeRecursos.ReguaDeCobranca, (Guid?)null)], "pergunta pelo ambiente, sem usuário");
    }

    private sealed class RecursosFalsos : CDML.Aplicacao.Recursos.IServicoDeRecursos
    {
        public bool Ligado { get; set; }

        public bool Explodir { get; set; }

        public List<(string Chave, Guid? Usuario)> Perguntas { get; } = [];

        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => EstaLigadoParaAsync(chave, null, ct);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default)
        {
            if (Explodir) throw new InvalidOperationException("banco fora (teste)");
            Perguntas.Add((chave, usuarioId));
            return Task.FromResult(Ligado);
        }

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }

    [Fact]
    public async Task Rodada_que_falha_nao_derruba_a_tarefa()
    {
        var tarefa = new TarefaDaReguaDeCobranca(new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new OpcoesDaReguaDeCobranca(), NullLogger<TarefaDaReguaDeCobranca>.Instance);

        var acao = () => tarefa.RodarUmaVezAsync(CancellationToken.None);

        await acao.Should().NotThrowAsync("sem o executor registrado, a rodada falha, fica no registro e a próxima tenta de novo");
    }

    [Fact]
    public void Intervalo_e_desligamento_vem_da_configuracao()
    {
        using var provedor = Montar(new RepositorioEmMemoria(), new TitulosFalsos(), new EmailFalso(),
            new() { ["Cobranca:IntervaloEmMinutos"] = "3", ["Cobranca:TarefaLigada"] = "false" });

        var opcoes = provedor.GetRequiredService<OpcoesDaReguaDeCobranca>();

        opcoes.Should().Be(new OpcoesDaReguaDeCobranca(3, false));
    }
}
