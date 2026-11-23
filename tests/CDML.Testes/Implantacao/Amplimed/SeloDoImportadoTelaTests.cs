using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Telas.Consultorio.Evolucoes;
using FluentAssertions;

namespace CDML.Testes.Implantacao.Amplimed;

/// <summary>O selo "Importado da Amplimed" na folha A4 da evolução (dono, 23/11/2026): só no atendimento que veio de lá. Dados fictícios.</summary>
public class SeloDoImportadoTelaTests : ContextoDasTelas
{
    private static EvolucaoAnterior Evolucao(string? importadoDe) => new(Guid.NewGuid(), new DateTimeOffset(2025, 3, 10, 9, 0, 0, TimeSpan.FromHours(-3)), Guid.NewGuid(),
        "Dra. Alfa Fictícia", "Consulta", null, null, null, null, "Queixa e história\nTexto fictício.", [], [], false, importadoDe);

    [Fact]
    public void Folha_da_evolucao_importada_mostra_o_selo_e_a_feita_aqui_nao()
    {
        var importada = RenderComponent<EvolucaoNaFolha>(p => p.Add(x => x.E, Evolucao("Amplimed")).Add(x => x.Paciente, "Paciente Fictício"));
        importada.Find("[data-importado]").TextContent.Should().Contain("Importado da Amplimed").And.Contain("só de leitura");

        var daqui = RenderComponent<EvolucaoNaFolha>(p => p.Add(x => x.E, Evolucao(null)).Add(x => x.Paciente, "Paciente Fictício"));
        daqui.FindAll("[data-importado]").Should().BeEmpty();
    }
}
