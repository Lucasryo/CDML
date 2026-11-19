using Bunit;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace CDML.Testes.Implantacao;

/// <summary>A tela diz a verdade: "baixado" só depois que o navegador recebeu o arquivo; a falha fica no alto.</summary>
public sealed class ExportarOsDadosTelaTests : ContextoDasTelas
{
    private sealed class ExportacaoFixa : IExportacaoNaTela
    {
        public Task<ExportacaoGerada> GerarAsync(CancellationToken ct = default) => Task.FromResult(new ExportacaoGerada(
            new ResultadoDaAcao(true, "Os dados foram baixados: guarde o ZIP num lugar seguro.", new Dictionary<string, string>()),
            new CDML.Aplicacao.Financeiro.ArquivoGerado("cdml-exportacao.zip", "application/zip", [1, 2, 3])));
    }

    [Fact]
    public void Download_que_falha_no_navegador_vira_aviso_no_alto_e_nao_diz_baixado()
    {
        Services.AddScoped<IExportacaoNaTela>(_ => new ExportacaoFixa());
        JSInterop.SetupVoid("cdml.baixar", _ => true).SetException(new JSException("bloqueado"));
        var tela = RenderComponent<ExportarOsDados>();
        tela.Find("[data-acao=exportar]").Click();
        tela.WaitForAssertion(() => tela.Find("[data-falha]").TextContent.Should().Contain("não o baixou"));
        tela.Markup.IndexOf("data-falha", StringComparison.Ordinal).Should().BeLessThan(tela.Markup.IndexOf("data-exportacao", StringComparison.Ordinal),
            "o erro fica no alto, antes do conteúdo");
    }
}
