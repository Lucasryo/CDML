using System.Diagnostics;
using CDML.Web.Situacao;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace CDML.Testes.Situacao;

/// <summary>
/// Telemetria OpenTelemetry (docs/decisoes/observabilidade-opentelemetry.md): desligada por padrão (nada registrado), só liga com
/// a chave E o endereço, e o que sai passa pela limpeza da LGPD (lista de permitidos, molde do caminho, sem evento de exceção).
/// Só dados fictícios.
/// </summary>
public class TelemetriaTests
{
    private const string Fonte = "CDML.Testes.Telemetria";

    private static IConfiguration Configuracao(params (string Chave, string? Valor)[] pares) =>
        new ConfigurationBuilder().AddInMemoryCollection(pares.Select(p => new KeyValuePair<string, string?>(p.Chave, p.Valor))).Build();

    [Fact]
    public void Sem_configuracao_nada_e_registrado_e_nenhum_provedor_existe()
    {
        var servicos = new ServiceCollection();
        var antes = servicos.Count;

        servicos.AddTelemetria(Configuracao()).Should().Be(EstadoDaTelemetria.Desligada);

        servicos.Count.Should().Be(antes, "desligada, a telemetria não acrescenta um serviço sequer");
        using var provedor = servicos.BuildServiceProvider();
        provedor.GetService<TracerProvider>().Should().BeNull();
        provedor.GetService<MeterProvider>().Should().BeNull();
    }

    [Theory]
    [InlineData("false", "http://localhost:4317")]
    [InlineData(null, "http://localhost:4317")]
    [InlineData("true", null)]
    [InlineData("true", "  ")]
    public void So_liga_com_a_chave_e_o_endereco_juntos(string? ligada, string? endereco)
    {
        var servicos = new ServiceCollection();
        var estado = servicos.AddTelemetria(Configuracao((RegistroDaTelemetria.ChaveLigada, ligada), (RegistroDaTelemetria.ChaveEndereco, endereco)));

        estado.Should().NotBe(EstadoDaTelemetria.Ligada);
        servicos.Should().BeEmpty();
        if (ligada == "true") estado.Should().Be(EstadoDaTelemetria.LigadaSemEndereco);
    }

    [Fact]
    public void Ligada_registra_rastros_e_medidores_e_nao_manda_o_registro_para_fora()
    {
        var servicos = new ServiceCollection();
        servicos.AddLogging();

        servicos.AddTelemetria(Configuracao((RegistroDaTelemetria.ChaveLigada, "true"), (RegistroDaTelemetria.ChaveEndereco, "http://localhost:4317")))
            .Should().Be(EstadoDaTelemetria.Ligada);

        using var provedor = servicos.BuildServiceProvider();
        provedor.GetService<TracerProvider>().Should().NotBeNull();
        provedor.GetService<MeterProvider>().Should().NotBeNull();
        // O registro (log) fica no journald: nenhum provedor de registro do OpenTelemetry.
        provedor.GetServices<ILoggerProvider>().Select(p => p.GetType().FullName).Should().NotContain(n => n!.Contains("OpenTelemetry"));
    }

    [Theory]
    [InlineData(null, 0.1)]
    [InlineData("", 0.1)]
    [InlineData("metade", 0.1)]
    [InlineData("2", 0.1)]
    [InlineData("-0.5", 0.1)]
    [InlineData("0,25", 0.25)]
    [InlineData("0.25", 0.25)]
    [InlineData("1", 1.0)]
    [InlineData("0", 0.0)]
    public void Amostragem_vazia_ou_ilegivel_vale_o_padrao_de_10_por_cento(string? texto, double esperado) =>
        RegistroDaTelemetria.AmostragemDe(Configuracao((RegistroDaTelemetria.ChaveAmostragem, texto))).Should().Be(esperado);

    [Theory]
    [InlineData("/saude", false)]
    [InlineData("/_blazor", false)]
    [InlineData("/_blazor/negotiate", false)]
    [InlineData("/_framework/blazor.web.js", false)]
    [InlineData("/css/tokens.0a1b2c3d4e.css", false)]
    [InlineData("/fontes/inter.woff2", false)]
    [InlineData("/favicon.ico", false)]
    [InlineData("/sw.js", false)]
    [InlineData("/manifest.webmanifest", false)]
    [InlineData("/", true)]
    [InlineData("/recepcao/caixa", true)]
    [InlineData("/saudeemdia", true)]
    [InlineData("/dicom/{id}/exame.pdf", true)]
    public void Saude_blazor_e_estaticos_nao_viram_rastro(string caminho, bool rastreia) =>
        LimpezaDosRastros.DeveRastrear(caminho).Should().Be(rastreia);

    [Fact]
    public void A_limpeza_apaga_o_que_nao_e_permitido_e_troca_o_caminho_pelo_molde()
    {
        using var ouvinte = OuvinteQueGravaTudo();
        using var fonte = new ActivitySource(Fonte);
        using var rastro = fonte.StartActivity("Microsoft.AspNetCore.Hosting.HttpRequestIn", ActivityKind.Server)!;
        ColocarDadosSensiveis(rastro);
        rastro.DisplayName = "GET /pacientes/3f2b8c1e-7a55-4a0e-9d7c-0b1c2d3e4f50/ficha";
        rastro.SetStatus(ActivityStatusCode.Error, "Paciente Fulana de Tal, CPF 000.000.000-00, não encontrado");

        LimpezaDosRastros.Limpar(rastro);

        rastro.TagObjects.Select(t => t.Key).Should().OnlyContain(k => LimpezaDosRastros.Permitidos.Contains(k));
        rastro.GetTagItem("url.path").Should().Be("/pacientes/{id}/ficha");
        rastro.GetTagItem("http.route").Should().Be("/pacientes/{id}/ficha");
        rastro.GetTagItem("http.request.method").Should().Be("GET");
        rastro.GetTagItem("http.response.status_code").Should().Be(500);
        rastro.DisplayName.Should().Be("GET /pacientes/{id}/ficha");
        rastro.Status.Should().Be(ActivityStatusCode.Error);
        rastro.StatusDescription.Should().BeNull("a descrição do erro é a mensagem da exceção, que pode ter dado de pessoa");
        TextoDe(rastro).Should().NotContainAny("Fulana", "000.000.000-00", "fulana@exemplo.invalid", "nome=", "SELECT", "Bearer", "sessao=", "/var/run");
    }

    [Fact]
    public void Na_chamada_para_fora_fica_o_nome_do_servico_chamado_e_o_endereco_inteiro_e_apagado()
    {
        using var ouvinte = OuvinteQueGravaTudo();
        using var fonte = new ActivitySource(Fonte);
        using var rastro = fonte.StartActivity("System.Net.Http.HttpRequestOut", ActivityKind.Client)!;
        rastro.SetTag("http.request.method", "POST");
        rastro.SetTag("server.address", "api.servico.exemplo");
        rastro.SetTag("url.full", "https://api.servico.exemplo/v1/enviar?para=fulana@exemplo.invalid&chave=segredo-ficticio");

        LimpezaDosRastros.Limpar(rastro);

        rastro.GetTagItem("server.address").Should().Be("api.servico.exemplo");
        rastro.GetTagItem("url.full").Should().BeNull();
        rastro.DisplayName.Should().Be("POST");
    }

    [Fact]
    public void Pela_configuracao_real_o_que_chega_ao_exportador_ja_vem_limpo_e_o_rastro_com_excecao_nao_sai()
    {
        var exportados = new List<Activity>();
        using (var provedor = ConfiguracaoReal(1.0, exportados))
        {
            using var fonte = new ActivitySource(Fonte);
            using (var limpo = fonte.StartActivity("pedido", ActivityKind.Server)!)
            {
                ColocarDadosSensiveis(limpo);
            }

            using (var comExcecao = fonte.StartActivity("consulta-ao-banco", ActivityKind.Client)!)
            {
                comExcecao.SetTag("db.query.text", "SELECT * FROM pacientes WHERE nome = 'Fulana de Tal'");
                comExcecao.AddException(new InvalidOperationException("duplicate key: (cpf)=(000.000.000-00) da Fulana de Tal"));
            }

            provedor.ForceFlush();
        }

        exportados.Should().ContainSingle().Which.OperationName.Should().Be("pedido");
        var saiu = exportados[0];
        saiu.TagObjects.Select(t => t.Key).Should().OnlyContain(k => LimpezaDosRastros.Permitidos.Contains(k));
        TextoDe(saiu).Should().NotContainAny("Fulana", "000.000.000-00", "nome=", "SELECT", "Bearer", "sessao=");
    }

    [Fact]
    public void Com_amostragem_zero_nenhum_rastro_sai()
    {
        var exportados = new List<Activity>();
        using (var provedor = ConfiguracaoReal(0.0, exportados))
        {
            using var fonte = new ActivitySource(Fonte);
            for (var i = 0; i < 50; i++)
            {
                using var rastro = fonte.StartActivity("pedido", ActivityKind.Server);
            }

            provedor.ForceFlush();
        }

        exportados.Should().BeEmpty();
    }

    [Fact]
    public void Os_medidores_do_cdml_entram_nos_medidores_exportados()
    {
        var nomes = new List<string>();
        using (var provedor = RegistroDaTelemetria.ConfigurarMedidores(Sdk.CreateMeterProviderBuilder())
                   .AddReader(new BaseExportingMetricReader(new CapturaDeMedidores(nomes))).Build())
        {
            Medidores.Erros.Add(1, new KeyValuePair<string, object?>("tela", "/tela-do-teste-da-telemetria"));
            provedor.ForceFlush();
        }

        nomes.Should().Contain(Medidores.DosErros);
    }

    [Fact]
    public void Nos_medidores_das_bibliotecas_o_ip_e_o_endereco_sao_apagados_e_nos_do_cdml_fica_a_tela()
    {
        var pontos = new List<(string Medidor, string[] Chaves)>();
        using var fora = new System.Diagnostics.Metrics.Meter("Teste.Biblioteca.Da.Telemetria");
        var pedidos = fora.CreateCounter<long>("teste.biblioteca.pedidos");
        using (var provedor = RegistroDaTelemetria.ConfigurarMedidores(Sdk.CreateMeterProviderBuilder().AddMeter(fora.Name))
                   .AddReader(new BaseExportingMetricReader(new CapturaDePontos(pontos))).Build())
        {
            pedidos.Add(1,
                new KeyValuePair<string, object?>("http.route", "/recepcao/caixa"),
                new KeyValuePair<string, object?>("network.peer.address", "ip-ficticio-de-quem-acessa"),
                new KeyValuePair<string, object?>("server.address", "sistema.clinica.exemplo"),
                new KeyValuePair<string, object?>("enduser.id", "fulana@exemplo.invalid"));
            Medidores.Erros.Add(1, new KeyValuePair<string, object?>("tela", "/tela-da-visao-da-telemetria"));
            provedor.ForceFlush();
        }

        pontos.Where(p => p.Medidor == "teste.biblioteca.pedidos").SelectMany(p => p.Chaves).Distinct().Should().BeEquivalentTo(["http.route"]);
        pontos.Where(p => p.Medidor == Medidores.DosErros).SelectMany(p => p.Chaves).Should().Contain("tela");
    }

    [Fact]
    public void Registro_em_json_so_com_a_chave_e_o_padrao_continua_o_de_hoje()
    {
        static string? Formatador(IConfiguration configuracao, out bool ligou)
        {
            var servicos = new ServiceCollection();
            var resultado = false;
            servicos.AddLogging(r => resultado = RegistroDaTelemetria.UsarRegistroEmJson(r, configuracao));
            ligou = resultado;
            using var provedor = servicos.BuildServiceProvider();
            return provedor.GetService<IOptions<ConsoleLoggerOptions>>()?.Value.FormatterName;
        }

        Formatador(Configuracao((RegistroDaTelemetria.ChaveFormatoDoRegistro, "json")), out var ligou).Should().Be("json");
        ligou.Should().BeTrue();
        Formatador(Configuracao(), out var padrao);
        padrao.Should().BeFalse();
    }

    private static TracerProvider ConfiguracaoReal(double amostragem, List<Activity> exportados) =>
        RegistroDaTelemetria.ConfigurarRastros(Sdk.CreateTracerProviderBuilder().AddSource(Fonte), amostragem)
            .AddProcessor(new SimpleActivityExportProcessor(new CapturaDeRastros(exportados)))
            .Build()!;

    private static void ColocarDadosSensiveis(Activity rastro)
    {
        rastro.SetTag("http.request.method", "GET");
        rastro.SetTag("url.path", "/pacientes/3f2b8c1e-7a55-4a0e-9d7c-0b1c2d3e4f50/ficha");
        rastro.SetTag("http.route", "/pacientes/{Id:guid}/ficha");
        rastro.SetTag("url.query", "?nome=Fulana%20de%20Tal&cpf=000.000.000-00");
        rastro.SetTag("url.full", "https://sistema.clinica.exemplo/pacientes/3f2b/ficha?nome=Fulana");
        rastro.SetTag("http.request.header.authorization", "Bearer token-ficticio");
        rastro.SetTag("http.request.header.cookie", "sessao=valor-ficticio");
        rastro.SetTag("client.address", "ip-ficticio-de-quem-acessa");
        rastro.SetTag("server.address", "sistema.clinica.exemplo");
        rastro.SetTag("user_agent.original", "Navegador/1.0");
        rastro.SetTag("enduser.id", "fulana@exemplo.invalid");
        rastro.SetTag("db.query.text", "SELECT * FROM pacientes WHERE cpf = '000.000.000-00'");
        rastro.SetTag("db.npgsql.data_source", "Host=/var/run/postgresql;Database=cdml");
        rastro.SetTag("http.response.status_code", 500);
    }

    private static string TextoDe(Activity rastro) =>
        rastro.DisplayName + " " + rastro.StatusDescription + " " + string.Join(" ", rastro.TagObjects.Select(t => $"{t.Key}={t.Value}"));

    private static ActivityListener OuvinteQueGravaTudo()
    {
        var ouvinte = new ActivityListener
        {
            ShouldListenTo = f => f.Name == Fonte,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(ouvinte);
        return ouvinte;
    }

    private sealed class CapturaDeRastros(List<Activity> exportados) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> lote)
        {
            foreach (var rastro in lote) exportados.Add(rastro);
            return ExportResult.Success;
        }
    }

    private sealed class CapturaDePontos(List<(string Medidor, string[] Chaves)> pontos) : BaseExporter<Metric>
    {
        public override ExportResult Export(in Batch<Metric> lote)
        {
            foreach (var medidor in lote)
            {
                foreach (ref readonly var ponto in medidor.GetMetricPoints())
                {
                    var chaves = new List<string>();
                    foreach (var atributo in ponto.Tags) chaves.Add(atributo.Key);
                    pontos.Add((medidor.Name, [.. chaves]));
                }
            }

            return ExportResult.Success;
        }
    }

    private sealed class CapturaDeMedidores(List<string> nomes) : BaseExporter<Metric>
    {
        public override ExportResult Export(in Batch<Metric> lote)
        {
            foreach (var medidor in lote) nomes.Add(medidor.Name);
            return ExportResult.Success;
        }
    }
}
