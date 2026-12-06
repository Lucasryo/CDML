using System.Reflection;
using Bunit;
using CDML.Aplicacao.Acesso;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v115 (dono, 06/12/2026): a clínica não usa régua de cobrança nem cobrança de paciente. A prova de que nada disso aparece:
/// menu, Ctrl K, catálogo de recursos e de permissões, A fazer, endereços antigos. Nenhuma tabela ou coluna foi tirada.
/// </summary>
public class SemReguaDeCobrancaTests : ContextoDasTelas
{
    private static bool Fala(string? texto) =>
        texto is not null && (texto.Contains("régua", StringComparison.OrdinalIgnoreCase) || texto.Contains("regua", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("cobrança", StringComparison.OrdinalIgnoreCase) || texto.Contains("cobranca", StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void O_menu_e_o_Ctrl_K_nao_tem_regua_nem_cobranca_nem_endereco_dela()
    {
        MenuDoSistema.Grupos.Select(g => g.Titulo).Concat(MenuDoSistema.Grupos.Select(g => g.Subtitulo)).Where(Fala).Should().BeEmpty();
        MenuDoSistema.Todos.SelectMany(i => i.Enderecos.Append(i.Rotulo)).Where(Fala).Should().BeEmpty("nem o rótulo nem o endereço de nenhum item");
        MenuDoSistema.Acoes.SelectMany(a => new[] { a.Href, a.Rotulo }).Where(Fala).Should().BeEmpty("nem as ações do Ctrl K");
        MenuDoSistema.Sinonimos.SelectMany(s => s.Value.Append(s.Key)).Where(Fala).Should().BeEmpty("nem as palavras que o Ctrl K casa");
        MenuDoSistema.Do("cobranca").Should().BeNull("o endereço antigo não acende item nenhum");
        MenuDoSistema.Do("regua").Should().BeNull();
        PortasDoFinanceiro.Todos.SelectMany(g => g.Visoes).Where(v => Fala(v.Rotulo) || Fala(v.Endereco)).Should().BeEmpty("as abas das portas também");
    }

    [Fact]
    public void O_catalogo_de_recursos_e_o_de_permissoes_nao_tem_regua()
    {
        CatalogoDeRecursos.Todos.SelectMany(r => new[] { r.Chave, r.Nome, r.Descricao, r.Onde }).Where(Fala).Should().BeEmpty("a régua deixou de ser um recurso a ligar");
        RotasDosRecursos.ChaveDa("cobranca").Should().BeNull();
        var permissoes = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        permissoes.Todas.SelectMany(p => new[] { p.Codigo, p.Rotulo, p.Descricao }).Where(Fala).Should().BeEmpty("nenhuma permissão para dar a quem não usa");
    }

    [Fact]
    public void Os_enderecos_antigos_levam_a_Contas_a_receber_sem_erro()
    {
        foreach (var caminho in new[] { "cobranca", "regua", "cobranca?aba=tarefas", "cobranca?devedor=" + Guid.Empty })
        {
            Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo(caminho);
            var t = RenderComponent<CobrancaAposentada>();
            t.FindAll("a[href]").Should().ContainSingle().Which.GetAttribute("href").Should().Be("receber", "só o caminho de saída: nenhuma tela de régua");
            Services.GetRequiredService<Bunit.TestDoubles.FakeNavigationManager>().Uri.Should().EndWith("/receber", $"{caminho} leva a Contas a receber");
        }
        typeof(CobrancaAposentada).GetCustomAttributes<Microsoft.AspNetCore.Components.RouteAttribute>().Select(r => r.Template)
            .Should().BeEquivalentTo(["/cobranca", "/regua"]);
    }
}
