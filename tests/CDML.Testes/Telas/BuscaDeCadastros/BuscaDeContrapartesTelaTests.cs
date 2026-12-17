using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Cadastros;

namespace CDML.Testes.Telas.BuscaDeCadastros;

/// <summary>A busca de Cadastros › Clientes e fornecedores não sai da tela enquanto lê: trocar a lista pelo "carregando" tirava o
/// campo (e o foco) na primeira letra. Uma leitura por vez, e a última coisa digitada é a que vale.</summary>
public class BuscaDeContrapartesTelaTests : ContextoDasTelas
{
    [Fact]
    public void O_campo_de_busca_continua_na_tela_durante_a_leitura_e_o_ultimo_texto_e_o_lido()
    {
        LeituraSegurada? lida = null;
        Services.AddScoped<ICadastros>(sp => lida = new LeituraSegurada(ActivatorUtilities.CreateInstance<CadastrosDaPrevia>(sp)));
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/cadastros?aba=contrapartes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("#cp-busca").Count == 1);

        lida!.Portao = new TaskCompletionSource();
        NaFila(t, () => t.Find("#cp-busca").Input("a"));
        t.FindAll("#cp-busca").Should().ContainSingle("o campo não pode ser trocado pelo carregando");
        t.FindAll("[data-estado=carregando]").Should().BeEmpty();
        NaFila(t, () => t.Find("#cp-busca").Input("au"));
        lida.Buscas.Should().Equal(["", "a"], "enquanto uma leitura está no ar, não começa outra");

        lida.Portao.SetResult();
        Esperar(t, () => lida.Buscas.Count == 3);
        lida.Buscas.Should().Equal("", "a", "au");
        t.Find("#cp-busca").GetAttribute("value").Should().Be("au");
    }

    private sealed class LeituraSegurada(ICadastros real) : ICadastros
    {
        public TaskCompletionSource? Portao { get; set; }

        public List<string> Buscas { get; } = [];

        public async Task<IReadOnlyList<Contraparte>> ContrapartesAsync(string busca, CancellationToken ct = default)
        {
            Buscas.Add(busca);
            if (Portao is { } portao) await portao.Task;
            return await real.ContrapartesAsync(busca, ct);
        }

        public Task<IReadOnlyList<ContaFinanceira>> ContasAsync(CancellationToken ct = default) => real.ContasAsync(ct);
        public Task<ResultadoDaAcao> SalvarContaAsync(ContaFinanceira conta, CancellationToken ct = default) => real.SalvarContaAsync(conta, ct);
        public Task<IReadOnlyList<Categoria>> CategoriasAsync(CancellationToken ct = default) => real.CategoriasAsync(ct);
        public Task<ResultadoDaAcao> SalvarCategoriaAsync(Categoria categoria, CancellationToken ct = default) => real.SalvarCategoriaAsync(categoria, ct);
        public Task<ResultadoDaAcao> CarregarPlanoInicialAsync(CancellationToken ct = default) => real.CarregarPlanoInicialAsync(ct);
        public Task<IReadOnlyList<CentroDeCusto>> CentrosAsync(CancellationToken ct = default) => real.CentrosAsync(ct);
        public Task<ResultadoDaAcao> SalvarCentroAsync(CentroDeCusto centro, CancellationToken ct = default) => real.SalvarCentroAsync(centro, ct);
        public Task<ResultadoDaAcao> SalvarContraparteAsync(Contraparte contraparte, CancellationToken ct = default) => real.SalvarContraparteAsync(contraparte, ct);
        public Task<RespostaDeCnpj> ConsultarCnpjAsync(string cnpj, CancellationToken ct = default) => real.ConsultarCnpjAsync(cnpj, ct);
    }
}
