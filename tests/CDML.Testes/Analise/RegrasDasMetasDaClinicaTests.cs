using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Dominio.Analise;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v111, "Metas da clínica": as regras puras, em tabela. O ritmo (a receita no fim do mês pela oferta que já passou), a situação
/// de cada linha (as faltas são teto) e a recomendação da vez, na ordem das regras. Os números de entrada são os do RDO
/// (MetasDaClinicaNoBancoTests prova que batem).
/// </summary>
public class RegrasDasMetasDaClinicaTests
{
    private static NumerosDoRdo N(decimal? ocupacao = 80m, decimal? faltas = 10m, decimal? ticket = 150m, decimal? receita = 5000m, int agendados = 80, int faltasContadas = 8,
        int ofertados = 100, int vagos = 20) => new(ocupacao, faltas, ticket, receita, agendados, faltasContadas, ofertados, vagos);

    private static ValoresDaMeta Metas(decimal? ocupacao = 75m, decimal? faltas = 15m, decimal? ticket = 140m, decimal? receita = 10000m) => new(ocupacao, faltas, ticket, receita);

    [Theory]
    [InlineData(5000, 100, 200, 10000)]   // metade da oferta passou: dobra
    [InlineData(4100, 100, 200, 8200)]
    [InlineData(5000, 100, 100, 5000)]    // a oferta do mês já passou toda: é o que entrou
    [InlineData(5000, 30, 100, 16666.67)]
    public void A_projecao_e_pela_oferta_que_ja_passou(decimal receita, int ofertadosAteHoje, int ofertadosDoMes, decimal esperado) =>
        RegrasDasMetasDaClinica.Projecao(N(receita: receita, ofertados: ofertadosAteHoje), ofertadosDoMes).Should().Be(esperado);

    [Fact]
    public void Sem_oferta_passada_ou_sem_receita_nao_ha_projecao_e_mes_encerrado_e_o_que_entrou()
    {
        RegrasDasMetasDaClinica.Projecao(N(ofertados: 0), 200).Should().BeNull("sem horário ofertado até hoje não há ritmo a medir");
        RegrasDasMetasDaClinica.Projecao(N(receita: null), 200).Should().BeNull();
        RegrasDasMetasDaClinica.Projecao(N(receita: 4000m, ofertados: 50), 200, mesEncerrado: true).Should().Be(4000m);
    }

    [Theory]
    [InlineData(8200, 10000, false, "No ritmo atual, fecha o mês em 82% da meta (R$ 8.200,00).")]
    [InlineData(9999.99, 10000, false, "No ritmo atual, fecha o mês em 99% da meta (R$ 9.999,99).")]   // para baixo: 100% só com a meta alcançada
    [InlineData(12000, 10000, false, "No ritmo atual, fecha o mês em 120% da meta (R$ 12.000,00).")]
    [InlineData(8200, 10000, true, "O mês fechou em 82% da meta (R$ 8.200,00).")]
    public void O_ritmo_diz_em_quanto_da_meta_o_mes_fecha(decimal projecao, decimal meta, bool encerrado, string esperado) =>
        Normal(RegrasDasMetasDaClinica.Ritmo(projecao, meta, encerrado)).Should().Be(esperado);

    [Fact]
    public void Sem_meta_de_receita_o_ritmo_diz_so_o_valor_e_sem_projecao_nao_ha_ritmo()
    {
        Normal(RegrasDasMetasDaClinica.Ritmo(8200m, null)).Should().Be("No ritmo atual, a receita fecha o mês em R$ 8.200,00.");
        RegrasDasMetasDaClinica.Ritmo(null, 10000m).Should().BeNull();
    }

    public static TheoryData<string, NumerosDoRdo, NumerosDoRdo?, ValoresDaMeta, decimal?, string?, string, string, string?, string?> Recomendacoes => new()
    {
        // Faltas acima do teto vencem tudo.
        { "faltas", N(faltas: 31m, ocupacao: 50m), N(ocupacao: 90m), Metas(), 5000m, null, "faltas", "Faltas em 31%, acima da meta de 15%", "Ver quem confirmar", "recepcao/rodada" },
        // Ocupação abaixo da meta e 18% menor que a do mês passado, do profissional.
        { "ocupação caiu", N(ocupacao: 65.6m, vagos: 34), N(ocupacao: 80m), Metas(), 9500m, "Dra. Ana Fictícia", "ocupacao-caiu", "A ocupação de Dra. Ana Fictícia caiu 18%: 34 horários vagos", "Abrir a agenda", "recepcao/agenda" },
        // Abaixo da meta, mas a queda foi pequena (menos de 10%): diz a meta, não a queda.
        { "ocupação abaixo", N(ocupacao: 62m, vagos: 1), N(ocupacao: 64m), Metas(), 9500m, null, "ocupacao", "Ocupação em 62%, abaixo da meta de 75%: 1 horário vago", "Abrir a agenda", "recepcao/agenda" },
        // Sem mês passado para comparar: também a meta.
        { "ocupação sem base", N(ocupacao: 62m, vagos: 38), null, Metas(), 9500m, null, "ocupacao", "Ocupação em 62%, abaixo da meta de 75%: 38 horários vagos", "Abrir a agenda", "recepcao/agenda" },
        // Agenda e faltas em dia, a receita fecha em 82% da meta.
        { "receita", N(), N(), Metas(), 8200m, null, "receita", "No ritmo atual, a receita fecha o mês em 82% da meta", "Chamar pacientes de volta", "recepcao/retencao" },
        // Receita em 90% ou mais não avisa; o ticket abaixo, sim.
        { "ticket", N(ticket: 120m), N(), Metas(ticket: 150m), 9000m, null, "ticket", "Ticket médio em R$ 120,00, abaixo da meta de R$ 150,00", "Ver os preços", "configuracao/servicos-e-precos" },
        { "em dia", N(), N(), Metas(), 9000m, null, "em-dia", "Tudo dentro das metas do mês.", null, null },
        { "sem meta", N(faltas: 50m), N(), new ValoresDaMeta(null, null, null, null), 100m, null, "sem-meta", "Sem meta neste mês: informe as metas para ver a recomendação.", null, null },
        // Sem dado (sem agenda no mês) não vira recomendação: nada de palpite.
        { "sem dado", N(ocupacao: null, faltas: null, ticket: null, receita: null), null, Metas(), null, null, "em-dia", "Tudo dentro das metas do mês.", null, null },
        // No teto exato, as faltas estão dentro.
        { "faltas no teto", N(faltas: 15m), N(), Metas(), 9000m, null, "em-dia", "Tudo dentro das metas do mês.", null, null },
    };

    [Theory]
    [MemberData(nameof(Recomendacoes))]
    public void Uma_recomendacao_por_regra_na_ordem(string caso, NumerosDoRdo atual, NumerosDoRdo? mesPassado, ValoresDaMeta metas, decimal? projecao, string? profissional,
        string regra, string frase, string? acao, string? href)
    {
        var r = RegrasDasMetasDaClinica.Recomendar(atual, mesPassado, metas, projecao, profissional);
        (r.Regra, Normal(r.Frase), r.Acao, r.Href).Should().Be((regra, frase, acao, href), caso);
        r.Frase.Should().NotContain("{").And.NotContain("}");
    }

    [Theory]
    [InlineData(65.6, 80, 18)]
    [InlineData(72, 80, 10)]
    [InlineData(80, 80, null)]
    [InlineData(85, 80, null)]
    [InlineData(50, 0, null)]
    public void A_queda_e_relativa_ao_mes_passado(decimal atual, decimal antes, int? esperado) => RegrasDasMetasDaClinica.Queda(atual, antes).Should().Be(esperado);

    [Fact]
    public void As_linhas_comparam_com_a_meta_o_mes_passado_e_a_media_dos_tres_meses()
    {
        var tres = new[] { N(ocupacao: 70m, receita: 4000m), N(ocupacao: 90m, receita: 6000m), N(ocupacao: null, receita: null, ticket: null, faltas: null) };
        var l = RegrasDasMetasDaClinica.Montar(N(ocupacao: 80m, faltas: 20m, ticket: 150m, receita: 5000m), tres[0], tres, Metas(ocupacao: 75m, faltas: 15m, ticket: 200m, receita: 10000m), 200, null);

        var ocupacao = l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Ocupacao);
        (ocupacao.Atual, ocupacao.Meta, ocupacao.MesPassado, ocupacao.MediaDosTresMeses, ocupacao.Situacao, ocupacao.Atingido)
            .Should().Be(((decimal?)80m, (decimal?)75m, (decimal?)70m, (decimal?)80m, SituacaoDaMeta.Dentro, (int?)106), "a média ignora o mês sem dado: (70 + 90) ÷ 2");
        ocupacao.Apoio.Should().Be("80 de 100 horários");
        ocupacao.ApoioDaMedia.Should().Be("média de 2 meses com dado");
        var faltas = l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Faltas);
        (faltas.Situacao, faltas.Atingido, faltas.Apoio).Should().Be((SituacaoDaMeta.Fora, (int?)null, "8 de 80 agendados"), "a meta das faltas é teto: acima dela está fora");
        l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Ticket).Situacao.Should().Be(SituacaoDaMeta.Fora);
        var receita = l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Receita);
        (receita.Rotulo, receita.Atingido, receita.MediaDosTresMeses).Should().Be(("Receita (recebido)", (int?)50, (decimal?)5000m));
        l.ProjecaoDaReceita.Should().Be(10000m);
        Normal(l.Ritmo).Should().Be("No ritmo atual, fecha o mês em 100% da meta (R$ 10.000,00).");
        l.Recomendacao.Regra.Should().Be("faltas");
    }

    [Fact]
    public void Mes_so_com_a_grade_nao_entra_na_media_de_nenhuma_linha()
    {
        // v123, R3-12: o mês com grade e nada marcado dá 0% e R$ 0 no RDO; não é dado e não divide a média.
        var soGrade = N(ocupacao: 0m, faltas: null, ticket: null, receita: 0m, agendados: 0, faltasContadas: 0, ofertados: 100, vagos: 100);
        var tres = new[] { N(ocupacao: 60m, receita: 3000m), soGrade, N(ocupacao: 40m, receita: 6000m) };
        var l = RegrasDasMetasDaClinica.Montar(N(), tres[0], tres, Metas(), 200, null);

        soGrade.TemDado.Should().BeFalse();
        l.Linhas.Select(x => (x.Indicador, x.MediaDosTresMeses, x.MesesNaMedia)).Should().Equal(
            (IndicadorDaMeta.Ocupacao, (decimal?)50m, 2), (IndicadorDaMeta.Faltas, (decimal?)10m, 2), (IndicadorDaMeta.Ticket, (decimal?)150m, 2), (IndicadorDaMeta.Receita, (decimal?)4500m, 2));
        RegrasDasMetasDaClinica.Montar(N(), tres[0], [tres[0], N(), tres[2]], Metas(), 200, null).Linhas.Should().OnlyContain(x => x.ApoioDaMedia == null, "com os 3 meses, o título da coluna basta");
        RegrasDasMetasDaClinica.Media([soGrade], n => n.Receita).Should().Be(((decimal?)null, 0));
        new LinhaDaMeta(IndicadorDaMeta.Receita, "Receita", TipoDaColuna.Dinheiro, null, null, null, null, SituacaoDaMeta.SemDado, null, null, 1).ApoioDaMedia
            .Should().Be("média de 1 mês com dado");
    }

    [Fact]
    public void Sem_meta_a_linha_diz_sem_meta_e_sem_dado_diz_sem_dado()
    {
        var l = RegrasDasMetasDaClinica.Montar(N(ocupacao: null, ofertados: 0), null, [], new ValoresDaMeta(70m, null, null, null), 0, "Dr. Caio Fictício");
        l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Ocupacao).Situacao.Should().Be(SituacaoDaMeta.SemDado);
        l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Ocupacao).Apoio.Should().Be("sem horário ofertado");
        l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Faltas).Situacao.Should().Be(SituacaoDaMeta.SemMeta);
        l.Linhas.Single(x => x.Indicador == IndicadorDaMeta.Receita).Rotulo.Should().Be("Receita (produzido)", "no profissional, a receita é o que ele produziu");
        l.Ritmo.Should().BeNull();
    }

    [Fact]
    public void A_meta_valida_as_faixas_e_a_receita_da_clinica_fica_em_indicadores()
    {
        var autor = new CDML.Dominio.Financeiro.Autor(Guid.NewGuid(), "Gerente Fictícia");
        var agora = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(-3));
        var dia = new DateOnly(2026, 12, 4);
        var m = MetaDaClinica.Definir(dia, null, new ValoresDaMeta(75.04m, 15m, 150m, null), autor, agora);
        (m.Mes, m.DaClinica, m.OcupacaoMinima).Should().Be((new DateOnly(2026, 12, 1), true, (decimal?)75.0m));
        FluentActions.Invoking(() => MetaDaClinica.Definir(dia, null, new ValoresDaMeta(101m, null, null, null), autor, agora)).Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>();
        FluentActions.Invoking(() => MetaDaClinica.Definir(dia, null, new ValoresDaMeta(null, 0m, null, null), autor, agora)).Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>();
        FluentActions.Invoking(() => MetaDaClinica.Definir(dia, null, new ValoresDaMeta(null, null, null, 9000m), autor, agora)).Should().Throw<CDML.Dominio.Financeiro.RegraVioladaException>()
            .WithMessage("*Indicadores*");
        MetaDaClinica.Definir(dia, Guid.NewGuid(), new ValoresDaMeta(null, null, null, 9000m), autor, agora).Receita.Should().Be(9000m);
    }

    [Theory]
    [InlineData(2026, 12, 1, 2026, 11, 1, 2026, 11, 30)]   // R2-5: o mês passado inteiro, também no dia 4 ou 18
    [InlineData(2026, 3, 1, 2026, 2, 1, 2026, 2, 28)]
    [InlineData(2026, 1, 3, 2025, 10, 1, 2025, 10, 31)]
    public void O_mes_anterior_e_o_mes_inteiro(int a, int m, int antes, int ai, int mi, int di, int af, int mf, int df)
    {
        ServicoDasMetasDaClinica.MesInteiroAntes(new DateOnly(a, m, 1), antes).Should().Be((new DateOnly(ai, mi, di), new DateOnly(af, mf, df)));
    }

    /// <summary>O espaço do "R$" muda com a máquina (NBSP): o teste compara com espaço comum.</summary>
    private static string? Normal(string? s) => s?.Replace(' ', ' ').Replace(' ', ' ');
}
