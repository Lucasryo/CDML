using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>O cadastro do exame no mapa do corpo (fase 2): região conhecida, "corpo" para o sistêmico, medida antes de unidade e referência.</summary>
public class RegrasDoMapaFase2Tests
{
    private static readonly Autor Gerente = new(null, "Gerente Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 20, 15, 0, 0, TimeSpan.Zero);

    private static TipoDeAtendimentoDaAgenda Exame() => TipoDeAtendimentoDaAgenda.Criar("Ecocardiograma", TipoDeAgendamento.Exame, 30, null, null, null, Gerente, Agora);

    [Fact]
    public void Liga_o_exame_a_regiao_com_a_serie_e_aceita_o_corpo_inteiro()
    {
        var eco = Exame();
        eco.DefinirNoMapa("coracao", " FE ", "%", 54m, true, Gerente, Agora);
        (eco.RegiaoDoCorpo, eco.MedidaDaSerie, eco.UnidadeDaSerie, eco.ReferenciaDaSerie, eco.ReferenciaEhMinima).Should().Be(("coracao", "FE", "%", 54m, true));

        var glicemia = Exame();
        glicemia.DefinirNoMapa("corpo", "Glicemia", "mg/dL", 99m, false, Gerente, Agora);
        glicemia.RegiaoDoCorpo.Should().Be("corpo", "o exame sistêmico aparece no corpo inteiro");

        eco.DefinirNoMapa(null, null, null, null, false, Gerente, Agora);
        (eco.RegiaoDoCorpo, eco.MedidaDaSerie, eco.ReferenciaDaSerie).Should().Be(((string?)null, (string?)null, (decimal?)null), "fora do mapa apaga a série");
    }

    [Fact]
    public void Recusa_regiao_desconhecida_e_referencia_sem_medida_de_uma_vez()
    {
        var e = Exame();
        var acao = () => e.DefinirNoMapa("joelho", null, "%", 54m, false, Gerente, Agora);
        acao.Should().Throw<RegrasVioladasException>().Which.Erros.Select(x => x.Campo).Should().BeEquivalentTo(["regiaoDoCorpo", "medidaDaSerie"]);
        e.RegiaoDoCorpo.Should().BeNull();
    }
}
