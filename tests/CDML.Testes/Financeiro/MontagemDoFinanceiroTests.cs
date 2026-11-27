using CDML.Web.Ligacoes;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Analise;
using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Treinamento;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Infraestrutura.Persistencia.Financeiro;
using CDML.Infraestrutura.Treinamento;
using CDML.Integracoes;
using CDML.Web;
using CDML.Web.Components;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Financeiro;

public class MontagemDoFinanceiroTests
{
    /// <summary>O contêiner montado com as mesmas chamadas do Program.cs (sem a prévia), validando tudo na montagem.</summary>
    private static WebApplication MontarComoOProgram(string pasta)
    {
        var construtor = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Testes",
            ApplicationName = typeof(App).Assembly.GetName().Name,
        });
        construtor.Host.UseDefaultServiceProvider(o =>
        {
            o.ValidateOnBuild = true;
            o.ValidateScopes = true;
        });
        construtor.Logging.ClearProviders();
        construtor.Configuration["ConnectionStrings:Clinica"] = "Host=localhost;Database=nao_usado_na_montagem";
        construtor.Configuration["Acesso:PastaDasChaves"] = Path.Combine(pasta, "chaves");
        construtor.Configuration["Arquivos:Pasta"] = Path.Combine(pasta, "arquivos");
        construtor.Configuration["Financeiro:TarefasLigadas"] = "false";
        construtor.Configuration["Cobranca:TarefaLigada"] = "false";

        construtor.Services.AddInfraestrutura(construtor.Configuration);
        construtor.Services.AddIntegracoes(construtor.Configuration);
        construtor.Services.AddAcesso(construtor.Configuration, construtor.Environment);
        construtor.Services.AddFinanceiro();
        construtor.Services.AddFaturamento();
        construtor.Services.AddAnalise();
        construtor.Services.AddRecepcao();
        construtor.Services.AddConsultorio();
        construtor.Services.AddDicom(); // imagens DICOM em PDF (v84), como no Program
        construtor.Services.AddCobranca();
        construtor.Services.AddCobrancaNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTreinamento();
        construtor.Services.AddTreinamentoNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTelas();
        construtor.Services.AddRazorComponents().AddInteractiveServerComponents();
        return construtor.Build();
    }

    [Fact]
    public async Task Conteiner_como_o_Program_resolve_as_portas_da_regua_e_os_servicos_do_financeiro()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-montagem-").FullName;
        try
        {
            await using var app = MontarComoOProgram(pasta);
            using var escopo = app.Services.CreateScope();
            var s = escopo.ServiceProvider;

            s.GetRequiredService<ILeituraDeTitulosParaCobranca>().Should().NotBeNull();
            s.GetRequiredService<IDadosDaClinicaParaCobranca>().Should().NotBeNull();
            s.GetRequiredService<IFaixasDeAtrasoDaClinica>().Should().NotBeNull();
            // Faturamento (etapa 2): os serviços que as telas usam montam com o resto.
            s.GetRequiredService<IServicoDeConvenios>().Should().NotBeNull();
            s.GetRequiredService<IServicoDeGuias>().Should().NotBeNull();
            s.GetRequiredService<IConsultasDoFaturamento>().Should().NotBeNull();
            foreach (var tipo in new[]
            {
                typeof(IServicoDeContrapartes), typeof(IServicoDeCadastrosFinanceiros), typeof(IServicoDeTitulos), typeof(IServicoDeMovimentos),
                typeof(IServicoDeCaixa), typeof(IServicoDeFechamentoDeMes), typeof(IServicoDeRecorrencias), typeof(IServicoDeAprovacoes),
                typeof(IServicoDeAnexos), typeof(IServicoDeConciliacao), typeof(IServicoDeRecibos), typeof(IServicoDeConfiguracaoDoFinanceiro),
                typeof(IServicoDoPacoteDoContador), typeof(IConsultasDoFinanceiro), typeof(IRelatoriosDoFinanceiro), typeof(IDadosDoFinanceiro),
                typeof(IArmazenamentoDeArquivos), typeof(ExecutorDaRegua), typeof(ConsultasDaCobranca),
            })
            {
                s.GetRequiredService(tipo).Should().NotBeNull($"{tipo.Name} precisa resolver no contêiner do Program.cs");
            }

            app.Services.GetServices<IHostedService>().Should().ContainSingle(h => h is TarefaDasRecorrencias);
            app.Services.GetServices<IHostedService>().Should().ContainSingle(h => h is TarefaDoFechamentoAutomatico);
            app.Services.GetRequiredService<OpcoesDasTarefasDoFinanceiro>().TarefasLigadas.Should().BeFalse();
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    /// <summary>Caixa simples (26/11/2026): a rodada é às 00h05 de Brasília (UTC−3), sempre no futuro.</summary>
    [Theory]
    [InlineData("2026-11-26T03:00:00Z", 5)]          // 00h00 em Brasília: faltam 5 min
    [InlineData("2026-11-26T03:05:00Z", 24 * 60)]    // exatamente 00h05: a próxima é amanhã
    [InlineData("2026-11-26T22:00:00Z", 5 * 60 + 5)] // 19h00 em Brasília: faltam 5h05
    public void A_tarefa_do_fechamento_roda_as_00h05_de_brasilia(string agora, int minutos) =>
        TarefaDoFechamentoAutomatico.AteAProximaRodada(DateTimeOffset.Parse(agora, System.Globalization.CultureInfo.InvariantCulture))
            .Should().Be(TimeSpan.FromMinutes(minutos));

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("qualquer", true)]
    public void Tarefas_do_financeiro_ficam_ligadas_por_padrao_e_desligam_com_Financeiro__TarefasLigadas(string? valor, bool esperado)
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-tarefas-").FullName;
        try
        {
            var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Arquivos:Pasta"] = pasta,
                ["Financeiro:TarefasLigadas"] = valor,
            }).Build();
            using var provedor = new ServiceCollection().AddPersistenciaDoFinanceiro(configuracao).BuildServiceProvider();

            provedor.GetRequiredService<OpcoesDasTarefasDoFinanceiro>().TarefasLigadas.Should().Be(esperado);
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }
}
