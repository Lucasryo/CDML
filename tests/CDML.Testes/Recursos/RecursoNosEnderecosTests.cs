using System.Net;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recursos;

/// <summary>
/// v111 (dono, 03/12/2026: "desligado some de verdade"): o endereço de arquivo de um recurso desligado responde 404; ligado,
/// responde; e a leitura do recurso que falha não tira o endereço do ar (vale o padrão, ligado).
/// </summary>
public class RecursoNosEnderecosTests
{
    private sealed class RecursosFalsos : IServicoDeRecursos
    {
        public HashSet<string> Desligados { get; } = new(StringComparer.Ordinal);

        public bool Explodir { get; set; }

        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) =>
            Explodir ? throw new InvalidOperationException("banco fora (teste)") : Task.FromResult(!Desligados.Contains(chave));

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(Desligados);
    }

    [Fact]
    public async Task Endereco_de_recurso_desligado_responde_404_e_ligado_responde()
    {
        var recursos = new RecursosFalsos();
        var construtor = WebApplication.CreateBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AddSingleton<IServicoDeRecursos>(recursos);
        await using var app = construtor.Build();
        app.MapGet("/exame", () => "imagem").SeORecursoEstiverLigado(CatalogoDeRecursos.ExamesDeImagem);
        app.MapGet("/video", () => "aula").SeORecursoEstiverLigado(CatalogoDeRecursos.Treinamento);
        await app.StartAsync();
        using var cliente = app.GetTestClient();

        (await cliente.GetAsync(new Uri("/exame", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK, "ligado por padrão");

        recursos.Desligados.Add(CatalogoDeRecursos.ExamesDeImagem);
        (await cliente.GetAsync(new Uri("/exame", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound, "desligado: o endereço some, na hora");
        (await cliente.GetAsync(new Uri("/video", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK, "só o do recurso desligado");

        // Prova negativa: ligado de novo, volta; e a leitura que falha não tira o endereço do ar.
        recursos.Desligados.Clear();
        (await cliente.GetAsync(new Uri("/exame", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        recursos.Desligados.Add(CatalogoDeRecursos.Treinamento);
        recursos.Explodir = true;
        (await cliente.GetAsync(new Uri("/video", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK, "sem ler o recurso, vale o padrão: ligado");
    }
}
