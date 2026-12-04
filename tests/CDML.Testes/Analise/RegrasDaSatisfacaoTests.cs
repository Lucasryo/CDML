using CDML.Dominio.Analise;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v111, as regras puras da satisfação, em tabelas de casos: a faixa de cada nota, a conta do NPS, o prazo de 7 dias e a
/// contagem de termos dos comentários (sem acento nem caixa, sem palavras vazias). Dados fictícios.
/// </summary>
public class RegrasDaSatisfacaoTests
{
    private static readonly DateOnly Dia = new(2026, 11, 12);
    private static readonly Autor Dra = new(null, "Dra. Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    [Theory]
    [InlineData(0, FaixaDoNps.Detrator)]
    [InlineData(6, FaixaDoNps.Detrator)]
    [InlineData(7, FaixaDoNps.Neutro)]
    [InlineData(8, FaixaDoNps.Neutro)]
    [InlineData(9, FaixaDoNps.Promotor)]
    [InlineData(10, FaixaDoNps.Promotor)]
    public void Cada_nota_cai_na_faixa_certa(int nota, FaixaDoNps faixa)
    {
        RegrasDaSatisfacao.Faixa(nota).Should().Be(faixa);
        RegrasDaSatisfacao.NotaBaixa(nota).Should().Be(faixa == FaixaDoNps.Detrator);
    }

    /// <summary>notas → promotores, neutros, detratores e o NPS (% de promotores menos % de detratores, arredondado).</summary>
    [Theory]
    [InlineData("10,10,9,9,9,9,8,7,6,0", 6, 2, 2, 40)]
    [InlineData("10", 1, 0, 0, 100)]
    [InlineData("0,3,6", 0, 0, 3, -100)]
    [InlineData("7,8", 0, 2, 0, 0)]
    [InlineData("9,6", 1, 0, 1, 0)]
    [InlineData("10,9,5", 2, 0, 1, 33)]      // 66,7 − 33,3 = 33,3
    [InlineData("10,9,8,7,7,2", 2, 3, 1, 17)]   // (2 − 1) / 6 = 16,7
    [InlineData("10,4,3", 1, 0, 2, -33)]
    public void A_conta_do_nps_confere(string lista, int promotores, int neutros, int detratores, int nps)
    {
        var notas = lista.Split(',').Select(n => int.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var conta = RegrasDaSatisfacao.Contar(notas);
        (conta.Promotores, conta.Neutros, conta.Detratores, conta.Respostas, conta.Nps).Should().Be((promotores, neutros, detratores, notas.Length, (int?)nps));
    }

    [Fact]
    public void Sem_resposta_nao_ha_nps_nem_zero_inventado()
    {
        var conta = RegrasDaSatisfacao.Contar([]);
        (conta.Respostas, conta.Nps, conta.Percentual(FaixaDoNps.Promotor)).Should().Be((0, (int?)null, 0));
    }

    [Theory]
    [InlineData("A ATENÇÃO da recepção", "atencao,recepcao")]
    [InlineData("atenção, atencao; Atenção!", "atencao")]
    [InlineData("para que muito com a de", "")]
    [InlineData("Espera de 2h... espera longa", "espera,longa")]
    [InlineData("ok", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("Médica ótima, bom atendimento", "atendimento,bom,medica,otima")]
    public void Os_termos_saem_sem_acento_sem_caixa_e_sem_palavras_vazias(string? comentario, string esperados)
    {
        RegrasDaSatisfacao.Termos(comentario).Order(StringComparer.Ordinal).Should().Equal(esperados.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void Os_mais_citados_contam_comentarios_e_nao_repeticoes_e_um_so_nao_entra()
    {
        string?[] comentarios =
        [
            "A espera foi longa. Espera demais!", "Esperei muito, a ESPERA cansa", "Recepção atenciosa", "A recepção foi rápida", "Gostei da recepcao",
            null, "Estacionamento difícil",
        ];

        var termos = RegrasDaSatisfacao.TermosMaisCitados(comentarios);

        termos.Should().Equal(("recepcao", 3), ("espera", 2));
        RegrasDaSatisfacao.TermosMaisCitados(comentarios, 1).Should().Equal(("recepcao", 3));
        RegrasDaSatisfacao.PalavrasVazias.Should().OnlyContain(p => p == RegrasDaSatisfacao.SemAcentoNemCaixa(p), "a lista é comparada sem acento e em minúsculas");
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void O_prazo_vai_do_dia_da_consulta_ate_sete_dias_depois(int diasDepois, bool noPrazo)
    {
        AvaliacaoDaConsulta.NoPrazo(Dia, Dia.AddDays(diasDepois)).Should().Be(noPrazo);
    }

    private static Agendamento Realizada()
    {
        var a = Marcada();
        a.RegistrarChegada(Dia, Dra, Agora);
        a.MarcarAtendido(Dra, Agora);
        return a;
    }

    private static Agendamento Marcada() =>
        Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Dia, new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);

    [Theory]
    [InlineData(-1, null, 0, "nota")]
    [InlineData(11, null, 0, "nota")]
    [InlineData(10, "longo", 0, "comentario")]
    [InlineData(10, null, 8, "prazo")]
    public void A_resposta_fora_da_regra_e_recusada_com_o_campo(int nota, string? comentario, int diasDepois, string campo)
    {
        var texto = comentario == "longo" ? new string('a', AvaliacaoDaConsulta.ComentarioMaximo + 1) : comentario;
        var ato = () => AvaliacaoDaConsulta.Responder(Realizada(), nota, texto, Dia.AddDays(diasDepois), Agora);
        ato.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be(campo);
    }

    [Fact]
    public void So_consulta_realizada_recebe_nota_o_comentario_fica_limpo_e_pular_nao_guarda_texto()
    {
        var naoRealizada = () => AvaliacaoDaConsulta.Responder(Marcada(), 10, null, Dia, Agora);
        naoRealizada.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("consulta");

        var consulta = Realizada();
        var resposta = AvaliacaoDaConsulta.Responder(consulta, 9, "  Muito   bom \n atendimento  ", Dia.AddDays(7), Agora);
        (resposta.Nota, resposta.Comentario, resposta.Pulou, resposta.AgendamentoId, resposta.PacienteId, resposta.ProfissionalId, resposta.DataDaConsulta)
            .Should().Be(((int?)9, "Muito bom atendimento", false, consulta.Id, consulta.PacienteId, consulta.ProfissionalId, Dia));
        AvaliacaoDaConsulta.Responder(consulta, 0, new string('a', AvaliacaoDaConsulta.ComentarioMaximo), Dia, Agora).Nota.Should().Be(0, "zero é nota, não é pulo");

        var pulo = AvaliacaoDaConsulta.Responder(consulta, null, "texto que não vai", Dia, Agora);
        (pulo.Nota, pulo.Comentario, pulo.Pulou).Should().Be(((int?)null, (string?)null, true));
    }
}
