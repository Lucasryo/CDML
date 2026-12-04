using Bunit;
using CDML.Dominio.Recursos;
using CDML.Web.Moldura;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v111: a aba de uma porta some quando o recurso da tela dela está desligado (os desligados descem da moldura em cascata; a
/// porta não vai ao banco). Ligado, ou sem a moldura por cima, a aba aparece como sempre.
/// </summary>
public class PortaComRecursoDesligadoTests : ContextoDasTelas
{
    private List<string?> Abas(IReadOnlySet<string>? desligados)
    {
        var porta = RenderComponent<PortaComVisoes>(x =>
        {
            x.Add(c => c.Grupo, PortasDaAnaliseEGestao.NumerosERelatorios).Add(c => c.Ativa, "indicadores");
            if (desligados is not null) x.AddCascadingValue("RecursosDesligados", desligados);
        });
        return porta.FindAll("[data-porta] a").Select(a => a.GetAttribute("href")).ToList();
    }

    [Fact]
    public void Ligado_a_aba_aparece_e_desligado_some()
    {
        Abas(null).Should().Contain(RecursosDaGestaoV111.RotaDasMetas, "sem a moldura por cima, nada muda");
        Abas(new HashSet<string>()).Should().Contain(RecursosDaGestaoV111.RotaDasMetas).And.Contain("indicadores");

        var semMetas = Abas(new HashSet<string> { RecursosDaGestaoV111.MetasDaClinica });
        semMetas.Should().NotContain(RecursosDaGestaoV111.RotaDasMetas, "a aba de recurso desligado não aparece");
        semMetas.Should().Contain("indicadores", "as outras abas da porta seguem");
    }

    [Fact]
    public void Vale_para_qualquer_porta_e_com_uma_aba_so_a_barra_some()
    {
        // Qualquer recurso com rota numa porta: desligadas todas menos uma, a barra some (nada de aba solitária).
        var grupo = PortasDaAnaliseEGestao.NumerosERelatorios;
        var chaves = grupo.Visoes.Where(v => v.Id != "indicadores").Select(v => RotasDosRecursos.ChaveDa(v.Endereco)).ToList();
        chaves.Should().NotContainNulls("toda visão desta porta, fora Indicadores, é de um recurso com rota");
        Abas(chaves.Select(c => c!).ToHashSet()).Should().BeEmpty();
    }
}
