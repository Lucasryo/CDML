using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>O kit por diagnóstico sem banco (dono, 22/11/2026): conferência de uma vez, a limpeza das listas e a busca por nome ou CID.</summary>
public class KitDeDiagnosticoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Fact]
    public void Confere_tudo_de_uma_vez_e_pede_ao_menos_uma_parte()
    {
        var erros = FluentActions.Invoking(() => KitDeDiagnostico.Criar(Guid.NewGuid(), new DadosDoKit(" ", ["X"], null, null, null, null, 0, false), Agora))
            .Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo);
        erros.Should().BeEquivalentTo(["nome", "cids", "retornoEmDias"]);
        FluentActions.Invoking(() => KitDeDiagnostico.Criar(Guid.NewGuid(), new DadosDoKit("Vazio", null, null, null, null, null, null, false), Agora))
            .Should().Throw<RegrasVioladasException>().Which.Erros.Single().Campo.Should().Be("textoDaEvolucao");
    }

    [Fact]
    public void Limpa_as_listas_sem_partir_a_posologia_e_acha_pelo_nome_ou_pelo_cid()
    {
        var k = KitDeDiagnostico.Criar(Guid.NewGuid(), new DadosDoKit("Hipertensão – controle", ["i10; i 11.9", "I10"], "  PA: ___  ",
            ["Losartana 50 mg; 1 comprimido de 12/12 h\n", "", "Hidroclorotiazida 25 mg — 1 de manhã"], " ", ["Creatinina; Potássio", "creatinina"], 90, true), Agora);
        k.Cids.Should().Equal("I10", "I11.9");
        k.ItensDaReceita.Should().Equal("Losartana 50 mg; 1 comprimido de 12/12 h", "Hidroclorotiazida 25 mg — 1 de manhã");
        k.Exames.Should().Equal("Creatinina", "Potássio");
        (k.TextoDaEvolucao, k.Orientacoes, k.Compartilhado).Should().Be(("PA: ___", (string?)null, true));
        k.Atende("hipertens").Should().BeTrue();
        k.Atende("I11").Should().BeTrue("o começo do CID acha");
        k.Atende("J06").Should().BeFalse();
        k.Atende(null).Should().BeTrue();
    }
}
