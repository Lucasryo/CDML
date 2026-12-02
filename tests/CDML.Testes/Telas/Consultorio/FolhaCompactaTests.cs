using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio.Evolucoes;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A folha compacta (dono, 02/12/2026, depois da 1ª evolução real impressa em 2 páginas com meia folha vazia): sem "Impresso
/// por" nem rodapé na folha, sem o rótulo "Evolução" repetido embaixo do título, a evolução marcada para caber numa página
/// (cdml-folha.js) e o texto sem linhas em branco seguidas. A prova no papel é o robô EvolucaoNumaPaginaTests (page.pdf).
/// </summary>
public class FolhaCompactaTests : ContextoDasTelas
{
    private static EvolucaoAnterior Evolucao(string? texto, string? queixa = null) =>
        new(Guid.NewGuid(), new DateTimeOffset(2026, 12, 2, 13, 0, 0, TimeSpan.Zero), Guid.NewGuid(), "Dra. Clara Fictícia", "Consulta", null, null,
            queixa, null, texto, [], [], true, Registro: "CRM 00000/RJ");

    [Fact]
    public void Linhas_em_branco_seguidas_viram_uma_e_o_texto_gravado_nao_muda()
    {
        TextoLivreNaFolha.Compacto("#RETORNO  \r\n\r\n\r\n\r\nSEM QUEIXAS\n\n\nCD: RETORNO EM 6 MESES\n\n").Should()
            .Be("#RETORNO\n\nSEM QUEIXAS\n\nCD: RETORNO EM 6 MESES");
        TextoLivreNaFolha.Compacto("linha 1\nlinha 2").Should().Be("linha 1\nlinha 2", "quebra simples é do texto do médico");
        TextoLivreNaFolha.Compacto("  \n\n ").Should().BeNull();
    }

    [Fact]
    public void A_evolucao_na_folha_cabe_numa_pagina_sem_rotulo_repetido_nem_pe_de_quem_imprimiu()
    {
        var f = RenderComponent<EvolucaoNaFolha>(p => p.Add(x => x.E, Evolucao("Paciente fictícia retorna.\n\n\n\nCD: retorno.")).Add(x => x.Paciente, "Paciente Fictícia"));

        var folha = f.Find("[data-folha-evolucao]");
        folha.HasAttribute("data-folha-cabe").Should().BeTrue("a evolução inteira numa página (cdml-folha.js reduz a letra em degraus)");
        f.FindAll("h3").Should().BeEmpty("o título já diz Evolução");
        f.Find(".documento-clinico__texto").TextContent.Should().Be("Paciente fictícia retorna.\n\nCD: retorno.");
        f.Markup.Should().NotContain("Impresso por").And.NotContain("data-gerada-por");
    }

    [Fact]
    public void Com_queixa_antes_do_texto_o_rotulo_evolucao_separa_as_partes()
    {
        var f = RenderComponent<EvolucaoNaFolha>(p => p.Add(x => x.E, Evolucao("Texto fictício.", queixa: "Dor fictícia")).Add(x => x.Paciente, "Paciente Fictícia"));
        f.FindAll("h3").Select(h => h.TextContent).Should().Equal("Queixa", "Evolução");
    }
}
