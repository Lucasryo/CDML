using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// "O corpo no tempo" e "Antes e depois" (v111), as regras puras em tabela: a comparação de duas datas do mapa do corpo em
/// conjuntos de regiões (apareceu, sumiu, continua), o que conta como marcada, a frase de cada linha e a ordem das fotos.
/// Dados fictícios.
/// </summary>
public class CorpoNoTempoTests
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    private static HashSet<string> Conjunto(string regioes) =>
        regioes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);

    [Theory]
    [InlineData("", "", "")]
    [InlineData("", "coracao", "coracao:Apareceu")]
    [InlineData("coracao", "", "coracao:Sumiu")]
    [InlineData("coracao", "coracao", "coracao:Continua")]
    [InlineData("carotidas,figado", "figado,pulmoes", "carotidas:Sumiu;figado:Continua;pulmoes:Apareceu")]
    [InlineData("carotidas,figado,rins", "pele", "carotidas:Sumiu;figado:Sumiu;pele:Apareceu;rins:Sumiu")]
    [InlineData("pele,rins", "rins,pele", "pele:Continua;rins:Continua")]
    public void A_comparacao_em_conjuntos_diz_o_que_apareceu_o_que_sumiu_e_o_que_continua(string antes, string depois, string esperado)
    {
        var mudancas = CorpoNoTempo.Comparar(Conjunto(antes), Conjunto(depois));
        string.Join(';', mudancas.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => $"{m.Key}:{m.Value}")).Should().Be(esperado);
    }

    private static AchadoPorRegiaoNaTela Achado(string regiao, EstadoDaRegiao estado, DateTimeOffset em, LadoDoCorpo? lado = null, bool adendo = false)
    {
        var r = RegioesDoCorpo.Achar(regiao)!;
        return new AchadoPorRegiaoNaTela(Guid.NewGuid(), r.Chave, r.Nome, r.Ordem, "Achado fictício.", lado, estado, null, "Dra. Ana Exemplo", em, adendo);
    }

    private static DateTimeOffset Em(int mes, int dia, int hora = 10, int ano = 2026) => new(ano, mes, dia, hora, 0, 0, Brasilia);

    [Theory]
    [InlineData(EstadoDaRegiao.SemAlteracao, false)]
    [InlineData(EstadoDaRegiao.Acompanhar, true)]
    [InlineData(EstadoDaRegiao.Alterado, true)]
    public void Marcada_e_a_regiao_em_acompanhar_ou_alterada_sem_alteracao_nao_e_marcacao(EstadoDaRegiao estado, bool marcada) =>
        CorpoNoTempo.Marcadas([Achado("coracao", estado, Em(11, 3))]).Contains("coracao").Should().Be(marcada);

    [Fact]
    public void O_adendo_mais_novo_decide_se_a_regiao_esta_marcada_naquele_atendimento()
    {
        var assinado = Achado("figado", EstadoDaRegiao.Alterado, Em(11, 3, 10));
        var adendo = Achado("figado", EstadoDaRegiao.SemAlteracao, Em(11, 3, 16), adendo: true);
        CorpoNoTempo.Marcadas([assinado]).Should().Equal("figado");
        CorpoNoTempo.Marcadas([adendo, assinado]).Should().BeEmpty("o adendo corrigiu para sem alteração, seja qual for a ordem da lista");
    }

    [Fact]
    public void A_linha_do_tempo_vai_da_data_mais_antiga_para_a_mais_nova_e_so_aparece_com_outra_data()
    {
        var atual = Guid.NewGuid();
        var (antigo, meio, vazio) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var evolucoes = new[]
        {
            new EvolucaoNoMapa(meio, Em(11, 3), "Dra. Ana Exemplo", null, [Achado("coracao", EstadoDaRegiao.Acompanhar, Em(11, 3))]),
            new EvolucaoNoMapa(vazio, Em(10, 20), "Dra. Ana Exemplo", null, []),
            // 23h30 em Brasília já é dia 2 em UTC: o dia é o da clínica.
            new EvolucaoNoMapa(antigo, new DateTimeOffset(2026, 10, 2, 2, 30, 0, TimeSpan.Zero), "Dra. Ana Exemplo", null, [Achado("pele", EstadoDaRegiao.Alterado, Em(10, 1))]),
        };

        var dias = CorpoNoTempo.Dias(evolucoes, atual, Em(11, 12), []);
        dias.Select(d => (d.AtendimentoId, d.Dia, d.Atual)).Should().Equal(
            (antigo, new DateOnly(2026, 10, 1), false), (meio, new DateOnly(2026, 11, 3), false), (atual, new DateOnly(2026, 11, 12), true));
        CorpoNoTempo.TemOutrasDatas(dias).Should().BeTrue();
        CorpoNoTempo.Comparaveis(dias).Select(d => d.AtendimentoId).Should().Equal([antigo, meio], "o atendimento de hoje, sem avaliação, não entra na comparação");

        var so = CorpoNoTempo.Dias([evolucoes[1]], atual, Em(11, 12), [Achado("coracao", EstadoDaRegiao.Alterado, Em(11, 12))]);
        so.Should().ContainSingle().Which.Atual.Should().BeTrue();
        CorpoNoTempo.TemOutrasDatas(so).Should().BeFalse("sem marcação anterior, o controle não aparece");
    }

    [Fact]
    public void Comparar_dois_dias_separa_novo_resolvido_sem_registro_e_continua_na_ordem_do_corpo()
    {
        var antes = new DiaDoCorpo(Guid.NewGuid(), Em(11, 3), new DateOnly(2026, 11, 3), false,
        [
            Achado("carotidas", EstadoDaRegiao.Acompanhar, Em(11, 3), LadoDoCorpo.Esquerdo), Achado("figado", EstadoDaRegiao.Alterado, Em(11, 3)),
            Achado("estomago", EstadoDaRegiao.Acompanhar, Em(11, 3)), Achado("cerebro", EstadoDaRegiao.SemAlteracao, Em(11, 3)),
        ]);
        var depois = new DiaDoCorpo(Guid.NewGuid(), Em(11, 12), new DateOnly(2026, 11, 12), true,
        [
            Achado("carotidas", EstadoDaRegiao.SemAlteracao, Em(11, 12), LadoDoCorpo.Esquerdo), Achado("pulmoes", EstadoDaRegiao.Alterado, Em(11, 12), LadoDoCorpo.Direito),
            Achado("estomago", EstadoDaRegiao.Alterado, Em(11, 12)), Achado("cerebro", EstadoDaRegiao.SemAlteracao, Em(11, 12)),
        ]);

        // A ordem de quem chama não importa: o mais antigo é sempre o antes.
        foreach (var c in new[] { CorpoNoTempo.Comparar(antes, depois), CorpoNoTempo.Comparar(depois, antes) })
        {
            (c.Antes, c.Depois).Should().Be((antes, depois));
            c.Regioes.Select(r => (r.Regiao, r.Mudanca, r.AvaliadaDepois)).Should().Equal(
                ("carotidas", MudancaNoCorpo.Sumiu, true), ("pulmoes", MudancaNoCorpo.Apareceu, true), ("figado", MudancaNoCorpo.Sumiu, false), ("estomago", MudancaNoCorpo.Continua, true));
            c.Regioes.Select(r => CorpoNoTempo.Frase(r, c)).Should().Equal(
                "Resolvido: Carótidas (esquerdo)", "Novo desde 03/11: Pulmões (direito)", "Sem registro em 12/11: Fígado", "Continua: Estômago");
            c.Regioes.Select(CorpoNoTempo.Rotulo).Should().Equal("Resolvido", "Novo", "Sem registro", "Continua");
            (c.Quantas(MudancaNoCorpo.Apareceu), c.Quantas(MudancaNoCorpo.Sumiu), c.Quantas(MudancaNoCorpo.Continua)).Should().Be((1, 2, 1));
            (c.Resolvidas, c.SemRegistro).Should().Be((1, 1), "sem registro não é resolvido: conta à parte");
            c.Regioes.Single(r => r.Regiao == "estomago").Should().Match<RegiaoComparada>(r => r.Antes == EstadoDaRegiao.Acompanhar && r.Depois == EstadoDaRegiao.Alterado);
        }
    }

    [Theory]
    [InlineData(2026, "03/11")]
    [InlineData(2025, "03/11/2025")]
    public void A_data_curta_leva_o_ano_so_quando_as_datas_sao_de_anos_diferentes(int ano, string esperado) =>
        CorpoNoTempo.DataCurta(new DateOnly(ano, 11, 3), new DateOnly(2026, 11, 12)).Should().Be(esperado);

    private static AnexoNaTela Anexo(string descricao, string tipo, DateOnly? data, DateTimeOffset enviadoEm) =>
        new(Guid.NewGuid(), TipoDeAnexo.Imagem, descricao, data, descricao + ".arq", tipo, 10, "Dra. Ana Exemplo", enviadoEm, null);

    [Fact]
    public void Antes_e_depois_so_fotos_da_mais_nova_para_a_mais_antiga_e_a_mais_antiga_e_o_antes()
    {
        var pdf = Anexo("Hemograma", "application/pdf", null, Em(11, 10));
        var nova = Anexo("Lesão em novembro", "image/jpeg", null, Em(11, 12));
        var velha = Anexo("Lesão em agosto", "IMAGE/PNG", new DateOnly(2026, 8, 20), Em(11, 12, 11));
        // Enviada às 23h30 de Brasília do dia 5 (já dia 6 em UTC): vale o dia da clínica.
        var noite = Anexo("Lesão em outubro", "image/png", null, new DateTimeOffset(2026, 10, 6, 2, 30, 0, TimeSpan.Zero));

        var fotos = AntesEDepois.Fotos([pdf, velha, nova, noite]);
        fotos.Select(f => (f.Anexo.Descricao, f.Data)).Should().Equal(
            ("Lesão em novembro", new DateOnly(2026, 11, 12)), ("Lesão em outubro", new DateOnly(2026, 10, 5)), ("Lesão em agosto", new DateOnly(2026, 8, 20)));

        var (antes, depois) = AntesEDepois.EmOrdem(fotos[0], fotos[2]);
        (antes.Anexo.Descricao, depois.Anexo.Descricao).Should().Be(("Lesão em agosto", "Lesão em novembro"), "a data do documento vale mais que a do envio");
        AntesEDepois.EmOrdem(fotos[2], fotos[0]).Should().Be((antes, depois));
    }

    [Fact]
    public void O_ultimo_de_cada_regiao_e_o_adendo_mais_novo_na_ordem_do_corpo()
    {
        var ultimos = CorpoNoTempo.UltimoDeCadaRegiao(
        [
            Achado("estomago", EstadoDaRegiao.SemAlteracao, Em(11, 3, 10)), Achado("carotidas", EstadoDaRegiao.Acompanhar, Em(11, 3, 10)),
            Achado("estomago", EstadoDaRegiao.Alterado, Em(11, 3, 16), adendo: true),
        ]);
        ultimos.Select(a => (a.Regiao, a.Estado, a.Adendo)).Should().Equal(("carotidas", EstadoDaRegiao.Acompanhar, false), ("estomago", EstadoDaRegiao.Alterado, true));
    }

    [Theory]
    [InlineData(6, 6, true)]
    [InlineData(10, 2, true)]
    [InlineData(10, 3, false)]
    public void Antes_e_depois_o_par_tem_teto_de_12_MB(int megasDeUma, int megasDaOutra, bool cabe)
    {
        AnexoNaTela Foto(int megas) => Anexo("Foto", "image/png", null, Em(11, 12)) with { Tamanho = megas * 1024L * 1024L };
        AntesEDepois.CabeNoPar(Foto(megasDeUma), Foto(megasDaOutra)).Should().Be(cabe);
    }

    [Fact]
    public void Antes_e_depois_no_mesmo_dia_a_hora_do_envio_desempata()
    {
        var manha = new FotoParaComparar(Anexo("Manhã", "image/png", null, Em(11, 12, 9)), new DateOnly(2026, 11, 12));
        var tarde = new FotoParaComparar(Anexo("Tarde", "image/png", null, Em(11, 12, 15)), new DateOnly(2026, 11, 12));
        AntesEDepois.EmOrdem(tarde, manha).Should().Be((manha, tarde));
    }
}
