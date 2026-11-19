using Bunit;
using CDML.Web.Telas.Consultorio.Clinico;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>O aviso ao vivo da notificação de receita (L6) no campo de medicamentos: aparece enquanto digita, só para o que pede.</summary>
public class AvisoDeNotificacaoTelaTests : ContextoDasTelas
{
    [Fact]
    public void Avisa_so_as_linhas_que_pedem_notificacao()
    {
        RenderComponent<AvisoDeNotificacao>(p => p.Add(x => x.Itens, "Dipirona 500 mg\nAmoxicilina 500 mg")).Markup.Trim().Should().BeEmpty();
        var t = RenderComponent<AvisoDeNotificacao>(p => p.Add(x => x.Itens, "Dipirona 500 mg\nClonazepam 2 mg à noite"));
        t.Find("[data-aviso-notificacao]").TextContent.Should().Contain("\"Clonazepam 2 mg à noite\" pede notificação azul (B)").And.NotContain("Dipirona");
    }
}
