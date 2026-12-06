using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v115, revisão do PR #24: com Orçamentos OU o portal do paciente desligados, o rodapé do orçamento não oferece "Gerar link" (o
/// servidor recusaria); o porquê fica escrito na seção "No portal do paciente". Com os dois ligados, o botão volta (a prova de que o
/// teste enxerga o botão). Sobre a prévia, dados fictícios. Prova negativa (feita): sem o "Desligado" do andamento, os dois caem.
/// </summary>
public class EnvioDoOrcamentoDesligadoTelaTests : ContextoDasTelas
{
    private sealed class SemToken : AntiforgeryStateProvider
    {
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => null;
    }

    /// <summary>Tudo ligado, menos a chave escolhida pelo teste (nula: tudo ligado).</summary>
    private sealed class Recursos(string? desligado) : CDML.Aplicacao.Recursos.IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != desligado);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => Task.FromResult(chave != desligado);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(desligado is null ? new HashSet<string>() : new HashSet<string> { desligado });
    }

    private void Desligar(string? chave)
    {
        Services.AddSingleton<AntiforgeryStateProvider>(new SemToken());
        Services.Replace(ServiceDescriptor.Scoped<CDML.Aplicacao.Recursos.IServicoDeRecursos>(_ => new Recursos(chave)));
    }

    private async Task<IRenderedComponent<Orcamentos>> DetalheAsync()
    {
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        (await Services.GetRequiredService<IAcessoDoPortalNaTela>().GerarAsync(paciente.PacienteId)).Sucesso.Should().BeTrue();
        var itens = new List<ItemInformado> { new(null, "Consulta fictícia desligada", 1, 120m) };
        (await Services.GetRequiredService<IRecepcaoV8ANaTela>().CriarOrcamentoAsync(new NovoOrcamento(paciente.PacienteId, null, null, itens, 0, new DateOnly(2026, 11, 20), null))).Ok
            .Should().BeTrue();
        var t = RenderComponent<Orcamentos>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Any(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("tr[data-linha]").First(l => l.TextContent.Contains(paciente.Nome, StringComparison.Ordinal)).Click());
        Esperar(t, () => t.FindAll(".flutua__pe").Count == 1 && t.FindAll("[data-no-portal]").Count == 1);
        return t;
    }

    [Theory]
    [InlineData(CatalogoDeRecursos.Orcamentos)]
    [InlineData(CatalogoDeRecursos.PortalDoPaciente)]
    public async Task Com_um_dos_dois_desligado_o_gerar_link_nao_aparece_e_o_porque_fica_escrito(string chave)
    {
        Desligar(chave);
        var t = await DetalheAsync();
        Esperar(t, () => t.FindAll("[data-por-que-nao-envia]").Count == 1);
        t.Find("[data-por-que-nao-envia]").TextContent.Should().Contain("desligados").And.Contain("Configuração › Recursos");
        t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]").Should().BeEmpty("o servidor recusaria: o botão não aparece");
    }

    [Fact]
    public async Task Com_os_dois_ligados_o_gerar_link_aparece()
    {
        Desligar(null);
        var t = await DetalheAsync();
        Esperar(t, () => t.FindAll(".flutua__pe [data-acao=enviar-ao-portal]").Count == 1);
        t.FindAll("[data-por-que-nao-envia]").Should().BeEmpty();
    }
}
