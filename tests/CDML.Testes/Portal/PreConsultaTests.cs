using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using FluentAssertions;

namespace CDML.Testes.Portal;

/// <summary>
/// A pré-consulta (v111), as regras sem banco: as perguntas num lugar só, a janela (de 3 dias antes até a hora marcada), os limites
/// dos textos, o parágrafo que vai para a evolução e a alergia que o médico confirma. Dados fictícios.
/// </summary>
public class PreConsultaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly IReadOnlyList<PerguntaDaPreConsulta> Perguntas = PerguntasDaPreConsulta.Para(TipoDeAgendamento.Consulta);

    private static PerguntaDaPreConsulta P(string chave) => PerguntasDaPreConsulta.Achar(Perguntas, chave)!;

    private static PreConsulta Nova() => PreConsulta.Iniciar(Guid.NewGuid(), Guid.NewGuid(), Agora);

    [Fact]
    public void As_perguntas_sao_as_seis_do_pedido_na_ordem_com_chaves_unicas()
    {
        Perguntas.Select(p => p.Texto).Should().Equal(
            "O que traz você à consulta?", "Desde quando?", "Está usando algum remédio?", "Tem alergia a algum remédio?", "Vai trazer exames?",
            "Quer contar mais alguma coisa ao médico?");
        Perguntas.Select(p => p.Chave).Should().OnlyHaveUniqueItems().And.OnlyContain(c => CatalogoDeRecursos.ChaveValida(c), "a chave vai para o banco: minúsculas e hífen");
        P(PerguntasDaPreConsulta.DesdeQuando).Opcoes.Should().Equal("Hoje", "Alguns dias", "Semanas", "Meses", "Mais de um ano");
        Perguntas.Where(p => p.Opcional).Select(p => p.Chave).Should().Equal(PerguntasDaPreConsulta.Remedios, PerguntasDaPreConsulta.Mais);
        Perguntas.Where(p => p.Tipo == TipoDePergunta.Texto).Should().OnlyContain(p => p.Maximo > 0 && p.Maximo <= 1000, "todo texto livre tem limite");
        // Todo tipo de atendimento recebe hoje o mesmo conjunto (o lugar único já aceita variar depois).
        Enum.GetValues<TipoDeAgendamento>().Should().OnlyContain(t => ReferenceEquals(PerguntasDaPreConsulta.Para(t), PerguntasDaPreConsulta.Gerais));
    }

    [Fact]
    public void Nenhuma_pergunta_classifica_urgencia_nem_sugere_nada_nao_e_triagem()
    {
        string[] proibidas = ["urgên", "urgent", "grave", "gravidade", "risco", "emergên", "nota de 0", "escala", "intensidade", "recomend", "sugest"];
        var textos = Perguntas.SelectMany(p => new[] { p.Texto, p.NoResumo, p.Exemplo ?? string.Empty, p.RotuloDoQual ?? string.Empty }.Concat(p.Opcoes));
        textos.Should().OnlyContain(t => !proibidas.Any(x => t.Contains(x, StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData("2026-11-08T23:59", JanelaDaPreConsulta.Cedo)]      // 4 dias antes
    [InlineData("2026-11-09T00:00", JanelaDaPreConsulta.Aberta)]    // 3 dias antes
    [InlineData("2026-11-12T08:59", JanelaDaPreConsulta.Aberta)]    // um minuto antes da hora
    [InlineData("2026-11-12T09:00", JanelaDaPreConsulta.Encerrada)] // a hora da consulta
    [InlineData("2026-11-13T10:00", JanelaDaPreConsulta.Encerrada)]
    public void A_janela_abre_tres_dias_antes_e_fecha_na_hora_da_consulta(string agora, JanelaDaPreConsulta esperada) =>
        PreConsulta.Janela(new DateOnly(2026, 11, 12), new TimeOnly(9, 0), DateTime.Parse(agora, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(esperada);

    [Fact]
    public void Responder_guarda_troca_e_apaga_e_recusa_texto_longo_e_opcao_de_fora()
    {
        var pre = Nova();
        pre.Responder(P(PerguntasDaPreConsulta.Motivo), "  Dor   nas costas ", null, Agora);
        pre.De(PerguntasDaPreConsulta.Motivo)!.Valor.Should().Be("Dor nas costas");
        pre.Responder(P(PerguntasDaPreConsulta.Motivo), "Dor no joelho", null, Agora.AddMinutes(5));
        pre.Lidas().Should().ContainSingle().Which.Valor.Should().Be("Dor no joelho");
        pre.AtualizadaEm.Should().Be(Agora.AddMinutes(5));

        var longo = new string('a', P(PerguntasDaPreConsulta.Motivo).Maximo + 1);
        FluentActions.Invoking(() => pre.Responder(P(PerguntasDaPreConsulta.Motivo), longo, null, Agora)).Should().Throw<RegraVioladaException>()
            .Which.Campo.Should().Be(PerguntasDaPreConsulta.Motivo);
        pre.De(PerguntasDaPreConsulta.Motivo)!.Valor.Should().Be("Dor no joelho", "a recusa não apaga o que estava");
        FluentActions.Invoking(() => pre.Responder(P(PerguntasDaPreConsulta.DesdeQuando), "Ontem à noite", null, Agora)).Should().Throw<RegraVioladaException>();
        FluentActions.Invoking(() => pre.Responder(P(PerguntasDaPreConsulta.Alergia), PerguntasDaPreConsulta.Sim, new string('b', 201), Agora)).Should().Throw<RegraVioladaException>();

        pre.Responder(P(PerguntasDaPreConsulta.DesdeQuando), "semanas", null, Agora);
        pre.De(PerguntasDaPreConsulta.DesdeQuando)!.Valor.Should().Be("Semanas", "vale a opção da pergunta, como ela é escrita");
        pre.Responder(P(PerguntasDaPreConsulta.Motivo), "   ", null, Agora);
        pre.De(PerguntasDaPreConsulta.Motivo).Should().BeNull("em branco é pergunta pulada");
        pre.Respostas.Length.Should().BeLessThanOrEqualTo(PreConsulta.RespostasMaximo);
    }

    [Fact]
    public void O_maior_texto_de_todas_as_perguntas_cabe_na_coluna()
    {
        var pre = Nova();
        foreach (var p in Perguntas)
        {
            if (p.Tipo == TipoDePergunta.Texto) pre.Responder(p, new string('ç', p.Maximo), null, Agora);
            else pre.Responder(p, p.Opcoes[^1], p.Tipo == TipoDePergunta.SimComQual ? new string('é', p.Maximo) : null, Agora);
        }

        pre.Lidas().Should().HaveCount(Perguntas.Count);
        pre.Respostas.Length.Should().BeLessThanOrEqualTo(PreConsulta.RespostasMaximo);
    }

    [Fact]
    public void Enviar_pede_ao_menos_uma_resposta_e_nao_muda_a_data_da_primeira_vez()
    {
        var pre = Nova();
        FluentActions.Invoking(() => pre.Enviar(Agora)).Should().Throw<RegraVioladaException>().WithMessage("Responda pelo menos uma pergunta*");
        pre.Enviada.Should().BeFalse();
        pre.Responder(P(PerguntasDaPreConsulta.Exames), PerguntasDaPreConsulta.Nao, null, Agora);
        pre.Enviar(Agora.AddMinutes(1));
        pre.Enviar(Agora.AddMinutes(9));
        (pre.RespondidaEm, pre.AtualizadaEm).Should().Be((Agora.AddMinutes(1), Agora.AddMinutes(9)));
    }

    [Fact]
    public void O_paragrafo_da_evolucao_comeca_pela_abertura_e_so_traz_o_que_foi_respondido()
    {
        var pre = Nova();
        pre.ParagrafoParaAEvolucao(Perguntas).Should().Be("Paciente refere, em pré-consulta pelo portal:");
        pre.Responder(P(PerguntasDaPreConsulta.Mais), "Tenho medo de agulha.", null, Agora);
        pre.Responder(P(PerguntasDaPreConsulta.Alergia), PerguntasDaPreConsulta.Sim, "Dipirona", Agora);
        pre.Responder(P(PerguntasDaPreConsulta.Motivo), "Dor nas costas que piora ao sentar.", null, Agora);
        pre.Responder(P(PerguntasDaPreConsulta.DesdeQuando), "Semanas", null, Agora);
        pre.Responder(P(PerguntasDaPreConsulta.Exames), PerguntasDaPreConsulta.Nao, null, Agora);

        pre.ParagrafoParaAEvolucao(Perguntas).Should().Be(
            "Paciente refere, em pré-consulta pelo portal: motivo da consulta: Dor nas costas que piora ao sentar; desde quando: semanas; "
            + "alergia a remédio: sim (Dipirona); vai trazer exames: não; também contou: Tenho medo de agulha.");
    }

    [Fact]
    public void A_alergia_informada_e_so_o_sim_com_o_nome_do_remedio()
    {
        var pre = Nova();
        pre.AlergiaInformada().Should().BeNull();
        pre.Responder(P(PerguntasDaPreConsulta.Alergia), PerguntasDaPreConsulta.Nao, "Dipirona", Agora);
        (pre.AlergiaInformada(), pre.De(PerguntasDaPreConsulta.Alergia)!.Complemento).Should().Be((null, null), "o 'qual' só fica com o sim");
        pre.Responder(P(PerguntasDaPreConsulta.Alergia), PerguntasDaPreConsulta.Sim, null, Agora);
        pre.AlergiaInformada().Should().BeNull("sem dizer qual, não há o que registrar");
        pre.Responder(P(PerguntasDaPreConsulta.Alergia), PerguntasDaPreConsulta.Sim, "Dipirona", Agora);
        pre.AlergiaInformada().Should().Be("Dipirona");
    }

    [Fact]
    public void O_recurso_da_pre_consulta_esta_no_catalogo_ligado_na_area_do_portal()
    {
        var d = CatalogoDeRecursos.Achar(RecursosDaPreConsulta.PreConsulta);
        d.Should().NotBeNull();
        (d!.Area, d.LigadoPorPadrao, d.NovoDesde, d.DependeDe).Should().Be(("Portal", true, "v111", CatalogoDeRecursos.PortalDoPaciente));
        CatalogoDeRecursos.ChaveValida(d.Chave).Should().BeTrue();
    }
}
