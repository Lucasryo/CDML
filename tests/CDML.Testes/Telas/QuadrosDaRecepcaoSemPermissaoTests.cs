using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// D4 (robô do dia): sem a permissão de ver a recepção, os quadros de aniversariantes e da espera do dia não aparecem e não
/// leem nada. Antes, com o perfil trocado e a tela aberta, o servidor registrava "Você não tem permissão" como erro.
/// </summary>
public class QuadrosDaRecepcaoSemPermissaoTests : ContextoDasTelas
{
    private sealed class SemRecepcao : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Dra. Exemplo";

        public bool Pode(string permissao) => false;
    }

    [Fact]
    public void Sem_a_permissao_os_quadros_nao_aparecem()
    {
        Services.AddScoped<IUsuarioAtual, SemRecepcao>();
        RenderComponent<AniversariantesDoDia>().Markup.Trim().Should().BeEmpty();
        RenderComponent<EsperaDoDiaNaRecepcao>().FindAll("[data-espera-do-dia]").Should().BeEmpty();
    }

    [Fact]
    public void Com_a_permissao_os_quadros_aparecem()
    {
        var aniversariantes = RenderComponent<AniversariantesDoDia>();
        aniversariantes.FindAll("[data-acao=aniversariantes]").Should().NotBeEmpty();
        var espera = RenderComponent<EsperaDoDiaNaRecepcao>();
        Esperar(espera, () => espera.FindAll("[data-espera-do-dia]").Count == 1);
    }
}
