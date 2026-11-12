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
