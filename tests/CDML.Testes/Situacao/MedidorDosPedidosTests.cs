using System.Diagnostics.Metrics;
using System.Net;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Situacao;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Situacao;

/// <summary>
/// Metas de serviço: o medidor dos pedidos HTTP fora do circuito. A rota é o MOLDE do endpoint (nunca o endereço pedido, a query
/// string nem o identificador), a classe do código é 2xx/3xx/4xx/5xx, o circuito do Blazor e o arquivo do disco ficam de fora, e a
/// exceção que escapa conta como 5xx sem ser engolida. Sem banco e sem servidor: um HttpContext de mentira.
/// </summary>
public class MedidorDosPedidosTests
{
    private static RouteEndpoint Endpoint(string molde) => new(_ => Task.CompletedTask, RoutePatternFactory.Parse(molde), 0, EndpointMetadataCollection.Empty, molde);

    [Theory]
    [InlineData("/consultorio/dicom/{importacaoId:guid}/miniatura/{imagemId}.png", "/consultorio/dicom/{id}/miniatura/{id}")]
    [InlineData("/consultorio/dicom/exame/{exameId:guid}.pdf", "/consultorio/dicom/exame/{id}")]
    [InlineData("/saude", "/saude")]
    [InlineData("/portal/documentos/imagens/{exameId:guid}.pdf", "/portal/documentos/imagens/{id}")]
    [InlineData("pacientes/{Id:guid}", "/pacientes/{id}")]
    public void A_rota_e_o_molde_do_endpoint_sem_identificador(string molde, string esperado) =>
        MedidorDosPedidos.RotaDe(Endpoint(molde), "/qualquer", 200).Should().Be(esperado);

    [Fact]
    public void O_endereco_pedido_e_a_query_string_nunca_viram_rota()
    {
        // Prova negativa: o caminho pedido leva um identificador e um nome fictícios; a rota só tem o molde.
        var rota = MedidorDosPedidos.RotaDe(Endpoint("/consultorio/dicom/exame/{exameId:guid}.pdf"), "/consultorio/dicom/exame/3f2b8c1e-7a55-4a0e-9d7c-0b1c2d3e4f50.pdf", 200);
        rota.Should().NotContain("3f2b").And.NotContain("?");
    }

    [Theory]
    [InlineData("/_blazor", 200)]
    [InlineData("/_blazor/negotiate", 200)]
    [InlineData("/_framework/blazor.web.js", 200)]
    [InlineData("/_content/pacote/arquivo.css", 404)]
    public void O_circuito_do_blazor_e_os_arquivos_internos_ficam_fora(string caminho, int status) =>
        MedidorDosPedidos.RotaDe(null, caminho, status).Should().BeNull();

    [Fact]
    public void Endpoint_com_molde_interno_fica_fora_e_sem_endpoint_so_conta_o_erro()
    {
        MedidorDosPedidos.RotaDe(Endpoint("/_blazor"), "/_blazor", 101).Should().BeNull("o circuito dura a sessão inteira");
        MedidorDosPedidos.RotaDe(null, "/css/cdml.css", 200).Should().BeNull("arquivo do disco servido sem erro");
        MedidorDosPedidos.RotaDe(null, "/css/cdml.css", 304).Should().BeNull();
        MedidorDosPedidos.RotaDe(null, "/endereco/que-nao-existe", 404).Should().Be(MedidorDosPedidos.SemRota);
        MedidorDosPedidos.RotaDe(null, "/recepcao", 500).Should().Be(MedidorDosPedidos.SemRota);
    }

    [Theory]
    [InlineData(101, "1xx")]
    [InlineData(200, "2xx")]
    [InlineData(204, "2xx")]
    [InlineData(302, "3xx")]
    [InlineData(404, "4xx")]
    [InlineData(429, "4xx")]
    [InlineData(500, "5xx")]
    [InlineData(503, "5xx")]
    [InlineData(0, "5xx")]
    public void A_classe_do_codigo(int status, string classe) => MedidorDosPedidos.ClasseDe(status).Should().Be(classe);

    /// <summary>Ouve só o medidor do tempo do pedido e guarda (ms, rota, classe) das medidas com a rota do teste.</summary>
    private sealed class Ouvinte : IDisposable
    {
        private readonly MeterListener _ouvinte = new();
        private readonly string _rota;

        public Ouvinte(string rota)
        {
            _rota = rota;
            _ouvinte.InstrumentPublished = (i, o) =>
            {
                if (i.Meter.Name == Medidores.Nome && i.Name == Medidores.DoTempoDoPedido) o.EnableMeasurementEvents(i);
            };
            _ouvinte.SetMeasurementEventCallback<double>((_, valor, etiquetas, _) =>
            {
                string? rotaVista = null, classe = null;
                foreach (var e in etiquetas)
                {
                    if (e.Key == "rota") rotaVista = e.Value as string;
                    if (e.Key == "classe") classe = e.Value as string;
                }

                if (rotaVista == _rota)
                {
                    lock (Medidas) Medidas.Add((valor, rotaVista, classe!));
                }
            });
            _ouvinte.Start();
        }

        public List<(double Ms, string Rota, string Classe)> Medidas { get; } = [];

        public void Dispose() => _ouvinte.Dispose();
    }

    private static string RotaUnica() => "/rota-do-teste-" + new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + (Convert.ToInt32(c.ToString(), 16) % 26))).ToArray())[..16];

    [Fact]
    public async Task Mede_o_pedido_com_a_rota_e_a_classe_e_a_excecao_conta_como_5xx_sem_ser_engolida()
    {
        var rota = RotaUnica();
        using var ouvinte = new Ouvinte(rota);
        using var situacao = new SituacaoDoSistema(TimeProvider.System);
        var falhasAntes = situacao.Retrato().PedidosComFalha;

        var ok = new DefaultHttpContext();
        ok.Request.Path = rota;
        ok.Request.QueryString = new QueryString("?nome=Fulana");
        ok.SetEndpoint(Endpoint(rota));
        await MedidorDosPedidos.MedirAsync(ok, h => { h.Response.StatusCode = 204; return Task.CompletedTask; });

        var naoAchou = new DefaultHttpContext();
        naoAchou.SetEndpoint(Endpoint(rota));
        await MedidorDosPedidos.MedirAsync(naoAchou, h => { h.Response.StatusCode = 404; return Task.CompletedTask; });

        var quebra = new DefaultHttpContext();
        quebra.SetEndpoint(Endpoint(rota));
        var acao = () => MedidorDosPedidos.MedirAsync(quebra, _ => throw new InvalidOperationException("falha fictícia"));
        await acao.Should().ThrowAsync<InvalidOperationException>("medir nunca engole a exceção");

        ouvinte.Medidas.Select(m => m.Classe).Should().Equal("2xx", "4xx", "5xx");
        ouvinte.Medidas[0].Ms.Should().BeGreaterThanOrEqualTo(0, "o tempo vem do Stopwatch, sem relógio injetável; sem espera no teste, só não pode ser negativo");
        var retrato = situacao.Retrato();
        var linha = retrato.Paginas.Single(p => p.Tela == rota);
        linha.Vezes.Should().Be(3);
        (linha.P50Ms <= linha.P95Ms && linha.P95Ms <= linha.P99Ms && linha.P99Ms <= linha.MaiorMs).Should().BeTrue("os percentis crescem");
        (retrato.PedidosComFalha - falhasAntes).Should().BeGreaterThanOrEqualTo(1, "o 5xx conta à parte, para os erros por mil");
    }

    [Fact]
    public void Os_percentis_50_95_e_99_pelo_posto_mais_proximo()
    {
        var cem = Enumerable.Range(1, 100).Select(n => (double)n).ToList();
        SituacaoDoSistema.Percentil(cem, 50).Should().Be(50);
        SituacaoDoSistema.Percentil(cem, 95).Should().Be(95);
        SituacaoDoSistema.Percentil(cem, 99).Should().Be(99);
        SituacaoDoSistema.Percentil([7], 99).Should().Be(7);
        SituacaoDoSistema.Percentil([], 50).Should().Be(0);
    }

    [FatoComPostgres]
    public async Task Na_cadeia_de_verdade_mede_a_pagina_pelo_molde_e_deixa_de_fora_o_script_e_o_endereco_pedido()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?> { [HospedeiroDeTeste.ChaveComoNaProducao] = "true" });
        using var navegador = hospedeiro.NovoNavegador();

        (await navegador.AbrirAsync("/entrar?voltar=%2Facessos")).Situacao.Should().Be(HttpStatusCode.OK);
        (await navegador.AbrirAsync("/_framework/blazor.web.js")).Situacao.Should().Be(HttpStatusCode.OK);
        await navegador.AbrirAsync("/endereco-que-nao-existe");   // sem sessão, vai para a entrada; com ela, "não encontrada"

        var paginas = hospedeiro.Servicos.GetRequiredService<SituacaoDoSistema>().Retrato().Paginas;
        paginas.Should().Contain(p => p.Tela == "/entrar", "a primeira carga da página conta pelo molde da rota");
        paginas.Should().NotContain(p => p.Tela.Contains('?') || p.Tela.Contains("voltar", StringComparison.Ordinal), "a query string nunca entra");
        paginas.Should().NotContain(p => p.Tela.Contains("_framework", StringComparison.Ordinal) || p.Tela.Contains("_blazor", StringComparison.Ordinal));
        paginas.Should().NotContain(p => p.Tela.Contains("endereco-que-nao-existe", StringComparison.Ordinal), "o endereço pedido nunca vira rota: só o molde do endpoint");
    }
}
