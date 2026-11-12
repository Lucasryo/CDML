using CDML.Aplicacao.Portas;
using CDML.Integracoes;
using CDML.Integracoes.Calendario;
using CDML.Integracoes.Cnpj;
using CDML.Integracoes.Email;
using CDML.Integracoes.Extrato;
using CDML.Integracoes.Pix;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Integracoes;

public class RegistroDasIntegracoesTests
{
    private static ServiceProvider Montar(Dictionary<string, string?>? config = null) =>
        new ServiceCollection()
            .AddLogging()
            .AddSingleton<IRelogio>(new RelogioFalso())
            .AddIntegracoes(new ConfigurationBuilder().AddInMemoryCollection(config ?? []).Build())
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    [Fact]
    public void Todas_as_portas_resolvem_sem_configuracao_nenhuma()
    {
        using var provedor = Montar();
        using var escopo = provedor.CreateScope();
        var s = escopo.ServiceProvider;

        s.GetRequiredService<ICalendarioDeDiasUteis>().Should().BeOfType<CalendarioBancario>();
        s.GetRequiredService<IGeradorDePix>().Should().BeOfType<GeradorDePixEstatico>();
        s.GetRequiredService<IConsultaDeCnpj>().Should().BeOfType<ConsultaDeCnpjBrasilApi>();
        s.GetRequiredService<IEnvioDeEmail>().Should().BeOfType<EmailDesligado>();
        s.GetRequiredService<IImportadorDeExtrato>().Should().BeSameAs(s.GetRequiredService<ISugestaoDeMapeamento>());
        s.GetRequiredService<IFeriadosLocais>().Should().BeOfType<SemFeriadosLocais>();
    }

    [Fact]
    public void Clientes_http_nomeados_tem_endereco_e_tempo_limite()
    {
        using var provedor = Montar(new() { ["Cnpj:TempoLimiteEmSegundos"] = "3", ["Email:Resend:TempoLimiteEmSegundos"] = "10" });
        var fabrica = provedor.GetRequiredService<IHttpClientFactory>();

        var cnpj = fabrica.CreateClient(ConsultaDeCnpjBrasilApi.NomeDoCliente);
        cnpj.BaseAddress.Should().Be(new Uri("https://brasilapi.com.br/"));
        cnpj.Timeout.Should().Be(TimeSpan.FromSeconds(8));

        var resend = fabrica.CreateClient(EmailPeloResend.NomeDoCliente);
        resend.BaseAddress.Should().Be(new Uri("https://api.resend.com/"));
        resend.Timeout.Should().Be(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void Cadastro_de_feriados_locais_registrado_antes_vale()
    {
        using var provedor = new ServiceCollection()
            .AddSingleton<IFeriadosLocais, UmFeriadoLocal>()
            .AddLogging()
            .AddIntegracoes(new ConfigurationBuilder().Build())
            .BuildServiceProvider();
        using var escopo = provedor.CreateScope();

        escopo.ServiceProvider.GetRequiredService<ICalendarioDeDiasUteis>().EhDiaUtil(new DateOnly(2026, 1, 20)).Should().BeFalse();
    }

    [Fact]
    public void Verificacao_do_email_so_e_registrada_com_a_persistencia_do_financeiro()
    {
        var sem = new ServiceCollection().AddIntegracoes(new ConfigurationBuilder().Build());
        sem.Should().NotContain(d => d.ServiceType == typeof(IVerificacaoDoEmail));

        var com = new ServiceCollection()
            .AddScoped<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>(_ => null!)
            .AddIntegracoes(new ConfigurationBuilder().Build());
        com.Should().ContainSingle(d => d.ServiceType == typeof(IVerificacaoDoEmail) && d.ImplementationType == typeof(VerificacaoDoEmail) && d.Lifetime == ServiceLifetime.Scoped);
    }

    private sealed class UmFeriadoLocal : IFeriadosLocais
    {
        public IReadOnlyList<Feriado> DoAno(int ano) => [new Feriado(new DateOnly(ano, 1, 20), "Padroeiro fictício", false)];
    }
}
