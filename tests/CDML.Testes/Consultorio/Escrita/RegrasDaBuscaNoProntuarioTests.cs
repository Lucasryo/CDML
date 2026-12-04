using CDML.Aplicacao.Consultorio.Escrita;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Escrita;

/// <summary>"Buscar no prontuário" (v111), as regras sem banco: o termo aceito, o trecho com o termo no meio, a página e a contagem.</summary>
public class RegrasDaBuscaNoProntuarioTests
{
    [Theory]
    [InlineData("  cefaleia  ", "cefaleia")]
    [InlineData("dor   de\tcabeça", "dor de cabeça")]
    [InlineData("ab", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void O_termo_e_limpo_e_tem_minimo(string? digitado, string? esperado) => RegrasDaBuscaNoProntuario.Termo(digitado).Should().Be(esperado);

    [Theory]
    [InlineData("Paciente com cefaléia há 3 dias.", "cefaleia", "Paciente com ", "cefaléia", " há 3 dias.")]
    [InlineData("CEFALEIA intensa.", "cefaléia", "", "CEFALEIA", " intensa.")]
    [InlineData("Dor.\nSem cefaleia\nhoje.", "cefaleia", "Dor. Sem ", "cefaleia", " hoje.")]
    [InlineData("Uso de AAS 100 mg.", "aas 100", "Uso de ", "AAS 100", " mg.")]
    [InlineData("Paciente \U0001F600 com cefaléia.", "cefaleia", "Paciente \U0001F600 com ", "cefaléia", ".")]
    public void O_trecho_acha_sem_acento_nem_caixa_e_devolve_o_texto_de_verdade(string texto, string termo, string antes, string achado, string depois) =>
        RegrasDaBuscaNoProntuario.Trecho(texto, termo).Should().Be((antes, achado, depois));

    [Fact]
    public void O_trecho_corta_longe_do_termo_com_reticencias_e_e_nulo_sem_o_termo()
    {
        var texto = new string('a', 200) + " cefaleia " + new string('b', 200);
        var t = RegrasDaBuscaNoProntuario.Trecho(texto, "cefaleia")!.Value;
        t.Antes.Should().StartWith("…").And.HaveLength(RegrasDaBuscaNoProntuario.Raio + 1);
        t.Depois.Should().EndWith("…").And.HaveLength(RegrasDaBuscaNoProntuario.Raio + 1);
        RegrasDaBuscaNoProntuario.Trecho("Sem a palavra.", "cefaleia").Should().BeNull();
        RegrasDaBuscaNoProntuario.Trecho(null, "cefaleia").Should().BeNull();
    }

    [Fact]
    public void A_pagina_vem_do_mais_novo_ao_mais_antigo_de_dez_em_dez_e_para_no_limite()
    {
        var base0 = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var achados = Enumerable.Range(0, 60).Select(i => new AchadoNoProntuario(TipoDoAchado.Evolucao, Guid.NewGuid(), null, null, null, base0.AddDays(i), "Dra. Ana Exemplo",
            "Evolução", "", "dor", "")).ToList();

        var p1 = RegrasDaBuscaNoProntuario.Paginar("dor", achados, 60, 1, soEvolucoes: false);
        (p1.Total, p1.Itens.Count, p1.TemMais, p1.Limitado).Should().Be((60, 10, true, true));
        p1.Itens[0].Em.Should().Be(base0.AddDays(59), "o mais novo primeiro");
        RegrasDaBuscaNoProntuario.Contagem(p1).Should().Be("60 registros; aqui, os 50 mais novos");

        var p5 = RegrasDaBuscaNoProntuario.Paginar("dor", achados, 60, 5, soEvolucoes: false);
        (p5.Itens.Count, p5.TemMais).Should().Be((10, false), "a quinta página fecha os 50");
        p5.Itens[^1].Em.Should().Be(base0.AddDays(10), "os dez mais antigos ficam de fora do limite");
        RegrasDaBuscaNoProntuario.Paginar("dor", achados, 60, 6, soEvolucoes: false).Itens.Should().BeEmpty();

        var poucos = RegrasDaBuscaNoProntuario.Paginar("dor", achados.Take(5).ToList(), 5, 1, soEvolucoes: true);
        (RegrasDaBuscaNoProntuario.Contagem(poucos), poucos.TemMais, poucos.Limitado, poucos.SoEvolucoes).Should().Be(("5 registros", false, false, true));
        RegrasDaBuscaNoProntuario.Contagem(RegrasDaBuscaNoProntuario.Paginar("dor", [], 0, 1, false)).Should().Be("Nenhum registro");
        RegrasDaBuscaNoProntuario.Contagem(RegrasDaBuscaNoProntuario.Paginar("dor", achados.Take(1).ToList(), 1, 1, false)).Should().Be("1 registro");
    }
}
