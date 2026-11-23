using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// "O que mudou desde a última consulta" e o filtro da linha do tempo (dono, 22/11/2026), sem banco: compara com o último
/// atendimento FINALIZADO (sem o de agora), só com o que o sistema já guarda; primeira consulta e nada novo não mostram cartão.
/// </summary>
public class RegrasDoQueMudouTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 22);
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private static readonly Guid Paciente = Guid.NewGuid();
    private static readonly Guid Anterior = Guid.NewGuid();
    private static readonly Guid Agora = Guid.NewGuid();

    private static DateTimeOffset Em(int diasAtras, int hora = 10) => new(Hoje.AddDays(-diasAtras).ToDateTime(new TimeOnly(hora, 0)), Brasilia);

    private static ItemDoHistorico Item(TipoNoHistorico tipo, int diasAtras, Guid? atendimento = null, string titulo = "x", string? detalhe = null,
        string autor = "Dra. Ana Exemplo", bool emAberto = false) =>
        new(tipo, Guid.NewGuid(), atendimento, Em(diasAtras), titulo, detalhe, autor, emAberto);

    private static HistoricoDoPaciente Historico(ResumoClinico? resumo, params ItemDoHistorico[] itens) =>
        new(Paciente, "Paciente Exemplo", true, resumo, itens.OrderByDescending(i => i.Em).ToList());

    private static AlergiaOuProblemaNaTela Alergia(string nome, int diasAtras) =>
        new(Guid.NewGuid(), TipoDeProblema.Alergia, nome, GravidadeDaAlergia.Grave, SituacaoDoProblema.Ativo, "Dra. Ana Exemplo", Em(diasAtras), null, null, null);

    private static RetornoNaTela Retorno(EstadoDoRetorno estado) =>
        new(Guid.NewGuid(), Paciente, "Paciente Exemplo", null, OrigemDoRetorno.PedidoDoProfissional, null, "Dra. Ana Exemplo", "Dra. Ana Exemplo",
            Hoje.AddDays(-40), Hoje.AddDays(-10), Hoje.AddDays(5), estado, null, 0, null, null, null, Hoje);

    [Fact]
    public void Primeira_consulta_nao_tem_o_que_comparar_e_o_atendimento_de_agora_nao_conta()
    {
        var h = Historico(null, Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        RegrasDoQueMudou.Montar(h, Agora, Hoje, null, [], []).Should().BeNull("sem consulta finalizada antes, não há com o que comparar");

        var soAberta = Historico(null, Item(TipoNoHistorico.Atendimento, 5, Anterior, emAberto: true), Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        RegrasDoQueMudou.Montar(soAberta, Agora, Hoje, null, [], []).Should().BeNull("atendimento em aberto não é a última consulta");
    }

    [Fact]
    public void Sem_nada_novo_o_cartao_some()
    {
        var h = Historico(null, Item(TipoNoHistorico.Atendimento, 30, Anterior), Item(TipoNoHistorico.Prescricao, 30, Anterior), Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        var m = RegrasDoQueMudou.Montar(h, Agora, Hoje, null, [Alergia("Penicilina", 60)], [Retorno(EstadoDoRetorno.Marcado)]);
        m.Should().NotBeNull();
        m!.Vazio.Should().BeTrue("o que veio antes da última consulta, o retorno já marcado e o de agora não são novidade");
        (m.DiasDesde, m.ComQuem, m.UltimaConsulta).Should().Be((30, "Dra. Ana Exemplo", Hoje.AddDays(-30)));
    }

    [Fact]
    public void Junta_o_que_aconteceu_desde_a_ultima_consulta()
    {
        var resumo = new ResumoClinico(Hoje.AddDays(-30), "Dra. Ana Exemplo", null, "Losartana 50 mg; Metformina 850 mg", Em(10), "Dr. Bruno Exemplo");
        var h = Historico(resumo,
            Item(TipoNoHistorico.Atendimento, 30, Anterior),
            Item(TipoNoHistorico.Anexo, 20, null, "Exame: Hemograma"),
            Item(TipoNoHistorico.Prescricao, 15, null, "Prescrição (2 itens)", "Amoxicilina 500 mg · Dipirona 1 g", "Dr. Bruno Exemplo"),
            Item(TipoNoHistorico.Atestado, 15, null, "Atestado de 2 dias", autor: "Dr. Bruno Exemplo"),
            Item(TipoNoHistorico.Falta, 12, null, "Faltou: Consulta com Dr. Bruno Exemplo", "10/11/2026 às 09:00"),
            Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true),
            Item(TipoNoHistorico.Prescricao, 0, Agora, "Prescrição de hoje", "Ibuprofeno 600 mg"));

        var sinais = new SinaisNoTempo(Paciente,
            [new PontoDeSinal(Em(30), 72m), new PontoDeSinal(Em(0), 74.5m)],
            [],
            [new PontoDeSinal(Em(30), 140m, 90m), new PontoDeSinal(Em(0), 128m, 82m)],
            [new PontoDeSinal(Em(5), 110m)]);

        var m = RegrasDoQueMudou.Montar(h, Agora, Hoje, sinais, [Alergia("Dipirona", 8), Alergia("Penicilina", 60)],
            [Retorno(EstadoDoRetorno.Vencendo), Retorno(EstadoDoRetorno.Marcado)])!;

        m.Vazio.Should().BeFalse();
        m.ExamesEAnexos.Select(i => i.Titulo).Should().Equal("Exame: Hemograma");
        m.Documentos.Select(i => i.Titulo).Should().Equal(["Prescrição (2 itens)", "Atestado de 2 dias"], "o documento de hoje não é novidade para quem está atendendo");
        m.Receitados.Should().Equal("Amoxicilina 500 mg", "Dipirona 1 g");
        m.RemediosEmUso.Should().Equal("Losartana 50 mg", "Metformina 850 mg");
        m.RemediosAtualizadosPor.Should().Be("Dr. Bruno Exemplo");
        m.AlergiasNovas.Should().Equal("Dipirona");
        m.Retornos.Should().ContainSingle("o retorno já marcado não aparece");
        m.Faltas.Should().ContainSingle();
        m.Medidas.Select(x => (x.Nome, x.Antes, x.Agora, x.Diferenca, x.Sentido)).Should().Equal(
            ("Peso", "72 kg", "74,5 kg", "+2,5 kg", 1),
            ("PA", "140/90", "128/82", "−12/−8 mmHg", -1));
        // A glicemia só foi medida depois: sem a de antes, não há o que comparar (e nada é inventado).
    }

    [Fact]
    public void O_que_foi_feito_na_propria_ultima_consulta_nao_e_novidade()
    {
        var h = Historico(null, Item(TipoNoHistorico.Atendimento, 30, Anterior),
            new ItemDoHistorico(TipoNoHistorico.Prescricao, Guid.NewGuid(), Anterior, Em(30).AddMinutes(20), "Prescrição (1 item)", "Dipirona 500 mg", "Dra. Ana Exemplo"),
            Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        RegrasDoQueMudou.Montar(h, Agora, Hoje, null, [], [])!.Vazio.Should().BeTrue("a receita foi da última consulta, não depois dela");
    }

    [Fact]
    public void Remedios_em_uso_so_aparecem_se_mudaram_depois_da_ultima_consulta()
    {
        var resumo = new ResumoClinico(null, null, null, "Losartana 50 mg", Em(40), "Dra. Ana Exemplo");
        var h = Historico(resumo, Item(TipoNoHistorico.Atendimento, 30, Anterior), Item(TipoNoHistorico.Atendimento, 0, Agora, emAberto: true));
        RegrasDoQueMudou.Montar(h, Agora, Hoje, null, [], [])!.RemediosEmUso.Should().BeEmpty("atualizado antes da última consulta: nada mudou");
    }

    [Fact]
    public void Sem_prontuario_nao_ha_comparacao()
    {
        var adm = new HistoricoDoPaciente(Paciente, "Paciente Exemplo", false, null, [Item(TipoNoHistorico.Atendimento, 30, Anterior)]);
        RegrasDoQueMudou.Montar(adm, Agora, Hoje, null, [], []).Should().BeNull();
    }

    [Fact]
    public void A_linha_do_tempo_filtra_por_tipo_profissional_e_periodo()
    {
        var itens = new[]
        {
            Item(TipoNoHistorico.Atendimento, 200, Anterior),
            Item(TipoNoHistorico.Evolucao, 200, Anterior),
            Item(TipoNoHistorico.Adendo, 100, Anterior, autor: "Dr. Bruno Exemplo"),
            Item(TipoNoHistorico.Prescricao, 20, null, autor: "Dr. Bruno Exemplo"),
            Item(TipoNoHistorico.ProcedimentoNaSala, 10, null, autor: "Enf. Carla Exemplo"),
            Item(TipoNoHistorico.AvaliacaoNoMapa, 10, null),
            Item(TipoNoHistorico.Falta, 5, null),
        };
        RegrasDaLinhaDoTempo.Filtrar(itens, null, null, PeriodoDaLinhaDoTempo.Tudo, Hoje).Should().HaveCount(7).And.BeInDescendingOrder(i => i.Em);
        RegrasDaLinhaDoTempo.Filtrar(itens, GrupoDaLinhaDoTempo.Evolucoes, null, PeriodoDaLinhaDoTempo.Tudo, Hoje).Select(i => i.Tipo)
            .Should().BeEquivalentTo([TipoNoHistorico.Evolucao, TipoNoHistorico.Adendo]);
        RegrasDaLinhaDoTempo.Filtrar(itens, null, "Dr. Bruno Exemplo", PeriodoDaLinhaDoTempo.Tudo, Hoje).Should().HaveCount(2);
        RegrasDaLinhaDoTempo.Filtrar(itens, null, null, PeriodoDaLinhaDoTempo.UltimosTrintaDias, Hoje).Should().HaveCount(4);
        RegrasDaLinhaDoTempo.Filtrar(itens, null, null, PeriodoDaLinhaDoTempo.UltimosSeisMeses, Hoje).Should().HaveCount(5);
        RegrasDaLinhaDoTempo.Profissionais(itens).Should().Equal("Dr. Bruno Exemplo", "Dra. Ana Exemplo", "Enf. Carla Exemplo");
        Enum.GetValues<TipoNoHistorico>().Select(RegrasDaLinhaDoTempo.Grupo).Distinct().Should().HaveCount(Enum.GetValues<GrupoDaLinhaDoTempo>().Length,
            "todo tipo do histórico cai num grupo do filtro, e todo grupo tem tipo");
    }
}
