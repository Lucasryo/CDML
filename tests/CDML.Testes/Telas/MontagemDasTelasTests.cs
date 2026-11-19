using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Analise;
using System.Reflection;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Integracoes;
using CDML.Web;
using CDML.Web.Components;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Telas;

/// <summary>
/// O contêiner das telas como o Program.cs monta (SEM a prévia), com ValidateOnBuild: cada serviço que uma tela, a moldura
/// ou um componente injeta resolve, e cada ligação real (Ligacoes/) resolve com os serviços do motor, da régua e das integrações.
/// </summary>
public sealed class MontagemDasTelasTests
{
    private static WebApplication MontarComoOProgram(string pasta)
    {
        var construtor = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testes", ApplicationName = typeof(App).Assembly.GetName().Name });
        construtor.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });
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
        construtor.Services.AddCobranca();
        construtor.Services.AddCobrancaNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTelas();
        construtor.Services.AddRazorComponents().AddInteractiveServerComponents();
        return construtor.Build();
    }

    /// <summary>Tudo o que um componente das telas, da moldura e do design system pede com [Inject] (a entrada é testada à parte).</summary>
    private static IEnumerable<Type> Injetados() => typeof(App).Assembly.GetTypes()
        .Where(t => typeof(ComponentBase).IsAssignableFrom(t) && t.Namespace is { } ns && !ns.StartsWith("CDML.Web.Entrada", StringComparison.Ordinal))
        .SelectMany(t => t.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        .Where(p => p.GetCustomAttribute<InjectAttribute>() is not null)
        .Select(p => p.PropertyType)
        .Distinct();

    [Fact]
    public async Task Cada_servico_que_as_telas_injetam_e_cada_ligacao_real_resolvem_sem_a_previa()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-telas-").FullName;
        try
        {
            await using var app = MontarComoOProgram(pasta);
            using var escopo = app.Services.CreateScope();
            var s = escopo.ServiceProvider;

            var injetados = Injetados().ToList();
            injetados.Should().Contain(typeof(CDML.Web.Contratos.IContasAPagar)).And.Contain(typeof(CDML.Web.Contratos.IReguaDeCobranca));
            foreach (var tipo in injetados)
                s.GetService(tipo).Should().NotBeNull($"{tipo.Name} é injetado por uma tela e precisa resolver no contêiner do Program.cs");

            var ligacoes = typeof(App).Assembly.GetTypes()
                .Where(t => t.Namespace == "CDML.Web.Ligacoes" && t is { IsClass: true, IsAbstract: false } && (t.Name.EndsWith("SobreOMotor", StringComparison.Ordinal) || t.Name.EndsWith("SobreOServico", StringComparison.Ordinal)))
                .ToList();
            ligacoes.Select(l => l.Name).Should().BeEquivalentTo(
                "ContagensSobreOMotor", "PainelSobreOMotor", "PainelVivoSobreOMotor", "ContasAReceberSobreOMotor", "ContasAPagarSobreOMotor", "SugestoesSobreOMotor", "CaixaSobreOMotor", "ConciliacaoSobreOMotor",
                "FluxoSobreOMotor", "FechamentoSobreOMotor", "CadastrosSobreOMotor", "IntegracoesSobreOMotor", "ReguaSobreOServico", "ConveniosSobreOMotor", "PainelDoFaturamentoSobreOMotor", "GuiasSobreOMotor", "AutorizacoesSobreOMotor", "GlosasSobreOMotor", "AuditoriaSobreOMotor", "LotesSobreOMotor", "IndicadoresSobreOMotor", "ProfissionaisSobreOMotor", "CarteirinhasSobreOMotor", "RepassesSobreOMotor", "PacientesSobreOMotor", "AgendaSobreOMotor", "FilaSobreOMotor", "WhatsAppSobreOMotor", "BalcaoSobreOMotor", "TabelaDoParticularSobreOMotor", "MarcacaoSobreOMotor", "PendenciasSobreOMotor", "MesaSobreOMotor", "RetencaoSobreOMotor", "EspecialidadesSobreOMotor", "ExamesEmParceriaSobreOMotor", "ConsultorioSobreOMotor", "ExportacaoSobreOMotor", "ConsultorioV8SobreOMotor", "ImportacaoSobreOMotor", "FaltasSobreOMotor", "ReciboAnualSobreOMotor", "RelacionamentoSobreOMotor", "TermoEDocumentosSobreOMotor", "RecepcaoV8ASobreOMotor", "DocumentosSobreOMotor", "PacotesSobreOMotor", "ClinicoSobreOMotor", "TriagemSobreOMotor", "SalaSobreOMotor", "DmedSobreOMotor", "DadosDoPacienteSobreOMotor");
            foreach (var l in ligacoes)
                s.GetService(l).Should().NotBeNull($"a ligação {l.Name} precisa dos serviços reais registrados");

            s.GetRequiredService<CDML.Web.Contratos.IContasAPagar>().Should()
                .BeAssignableTo<CDML.Web.Ligacoes.OperacaoNoProprioEscopo<CDML.Web.Contratos.IContasAPagar, CDML.Web.Ligacoes.ContasAPagarSobreOMotor>>("sem a prévia, a tela fala com o real, um escopo por operação");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }
}
