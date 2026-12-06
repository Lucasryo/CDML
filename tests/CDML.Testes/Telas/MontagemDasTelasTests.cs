using CDML.Web.Ligacoes;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Analise;
using System.Reflection;
using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Treinamento;
using CDML.Infraestrutura;
using CDML.Infraestrutura.Cobranca;
using CDML.Infraestrutura.Treinamento;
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
    private static WebApplication MontarComoOProgram(string pasta, bool previaNoBanco = false)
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
        construtor.Services.AddDicom(); // imagens DICOM em PDF (v84), como no Program
        construtor.Services.AddCobranca();
        construtor.Services.AddCobrancaNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTreinamento();
        construtor.Services.AddTreinamentoNaInfraestrutura(construtor.Configuration);
        construtor.Services.AddTelas();
        if (previaNoBanco)
        {
            construtor.Services.AddPreviaNoBanco();
        }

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
            injetados.Should().Contain(typeof(CDML.Web.Contratos.IContasAPagar)).And.NotContain(typeof(CDML.Web.Contratos.IReguaDeCobranca), "v115: nenhuma tela injeta a régua (só a leitura dos Indicadores usa a inadimplência)");
            foreach (var tipo in injetados)
                s.GetService(tipo).Should().NotBeNull($"{tipo.Name} é injetado por uma tela e precisa resolver no contêiner do Program.cs");

            var ligacoes = typeof(App).Assembly.GetTypes()
                .Where(t => t.Namespace == "CDML.Web.Ligacoes" && t is { IsClass: true, IsAbstract: false } && (t.Name.EndsWith("SobreOMotor", StringComparison.Ordinal) || t.Name.EndsWith("SobreOServico", StringComparison.Ordinal)))
                .ToList();
            ligacoes.Select(l => l.Name).Should().BeEquivalentTo(
                "ContagensSobreOMotor", "PainelSobreOMotor", "PainelVivoSobreOMotor", "ContasAReceberSobreOMotor", "ContasAPagarSobreOMotor", "SugestoesSobreOMotor", "CaixaSobreOMotor", "ConciliacaoSobreOMotor",
                "FluxoSobreOMotor", "FechamentoSobreOMotor", "CadastrosSobreOMotor", "IntegracoesSobreOMotor", "ReguaSobreOServico", "ConveniosSobreOMotor", "PainelDoFaturamentoSobreOMotor", "GuiasSobreOMotor", "AutorizacoesSobreOMotor", "GlosasSobreOMotor", "AuditoriaSobreOMotor", "LotesSobreOMotor", "IndicadoresSobreOMotor", "ProfissionaisSobreOMotor", "CarteirinhasSobreOMotor", "RepassesSobreOMotor", "PacientesSobreOMotor", "AgendaSobreOMotor", "FilaSobreOMotor", "WhatsAppSobreOMotor", "RiscoDeFaltaSobreOMotor", "BalcaoSobreOMotor", "ContasSimplesSobreOMotor", "NotasFiscaisSobreOMotor", "EntradasESaidasSobreOMotor", "TrocaDeAtendimentoSobreOMotor", "ProcedimentosNoBalcaoSobreOMotor", "TabelaDoParticularSobreOMotor", "ServicosEPrecosSobreOMotor", "MarcacaoSobreOMotor", "PendenciasSobreOMotor", "MesaSobreOMotor", "RetencaoSobreOMotor", "EspecialidadesSobreOMotor", "ConsultorioSobreOMotor", "ExportacaoSobreOMotor", "ConsultorioV8SobreOMotor", "ImportacaoSobreOMotor", "FaltasSobreOMotor", "ReciboAnualSobreOMotor", "RelacionamentoSobreOMotor", "TermoEDocumentosSobreOMotor", "RecepcaoV8ASobreOMotor", "DocumentosSobreOMotor", "PacotesSobreOMotor", "ClinicoSobreOMotor", "EvolucoesSobreOMotor", "KitsSobreOMotor", "EscritaSobreOMotor", "PerguntasSobreOMotor", "SalaSobreOMotor", "DmedSobreOMotor", "DadosDoPacienteSobreOMotor", "AcessoDoPortalSobreOMotor", "RecadosInternosSobreOMotor", "VisaoDoConsultorioSobreOMotor", "CrmSobreOMotor", "ChatSobreOMotor", "TreinamentoSobreOMotor", "ProfissionalCompletoSobreOMotor", "ComandoDaAgendaSobreOMotor");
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

    /// <summary>
    /// B24 (bug bounty v13): a prévia sobre o banco não tem serviço falso. Cada contrato de tela resolve na ligação REAL (um escopo
    /// por operação), nenhum resolve num *DaPrevia; o usuário é o da sessão com o teto do "ver como"; o CNPJ não sai para a rede.
    /// </summary>
    [Fact]
    public async Task Previa_no_banco_usa_o_motor_real_em_toda_tela_e_so_acrescenta_o_ver_como()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-telas-").FullName;
        try
        {
            await using var app = MontarComoOProgram(pasta, previaNoBanco: true);
            using var escopo = app.Services.CreateScope();
            var s = escopo.ServiceProvider;

            foreach (var tipo in Injetados())
            {
                var servico = s.GetService(tipo);
                servico.Should().NotBeNull($"{tipo.Name} é injetado por uma tela e precisa resolver na prévia sobre o banco");
                servico!.GetType().Name.Should().NotEndWith("DaPrevia", $"{tipo.Name} não pode cair num serviço falso da prévia: os números têm de sair do banco");
            }

            s.GetRequiredService<CDML.Web.Contratos.IFluxoDeCaixa>().Should()
                .BeAssignableTo<CDML.Web.Ligacoes.OperacaoNoProprioEscopo<CDML.Web.Contratos.IFluxoDeCaixa, CDML.Web.Ligacoes.FluxoSobreOMotor>>();
            s.GetRequiredService<CDML.Aplicacao.Portas.IUsuarioAtual>().Should().BeOfType<CDML.Web.Previa.UsuarioComVerComo>();
            s.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Should().NotBeNull("o seletor \"ver como\" continua na prévia");
            var cnpj = await s.GetRequiredService<CDML.Aplicacao.Portas.IConsultaDeCnpj>().ConsultarAsync("00000000000191");
            cnpj.Desfecho.Should().Be(CDML.Aplicacao.Portas.DesfechoExterno.NaoConfigurado, "na prévia nada sai para a internet");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }
}
