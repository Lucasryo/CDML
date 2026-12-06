using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Teleconsulta;

/// <summary>
/// v115, a teleconsulta no domínio: a janela de entrada do paciente (X minutos antes até 60 depois do fim), o link de outra
/// ferramenta (só https), o aceite (uma vez, com a versão do texto), a sala (a mesma até encerrar) e o recurso desligado por padrão.
/// Dados fictícios.
/// </summary>
public class RegrasDaTeleconsultaTests
{
    private static readonly DateOnly Dia = new(2026, 11, 12);
    private static readonly TimeOnly Inicio = new(14, 0), Fim = new(14, 30);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static JanelaDaTeleconsulta Em(int hora, int minuto, int minutosAntes = 10) =>
        RegrasDaTeleconsulta.Janela(Dia, Inicio, Fim, Dia.ToDateTime(new TimeOnly(hora, minuto)), minutosAntes);

    [Fact]
    public void A_entrada_libera_X_minutos_antes_e_fecha_uma_hora_depois_do_fim()
    {
        Em(13, 49).Should().Be(JanelaDaTeleconsulta.Cedo);
        Em(13, 50).Should().Be(JanelaDaTeleconsulta.Aberta, "10 minutos antes (o padrão)");
        Em(14, 0).Should().Be(JanelaDaTeleconsulta.Aberta);
        Em(15, 30).Should().Be(JanelaDaTeleconsulta.Aberta, "o médico atrasou ou a ligação caiu: ainda entra até 60 minutos depois do fim");
        Em(15, 31).Should().Be(JanelaDaTeleconsulta.Encerrada);
        Em(13, 30, minutosAntes: 30).Should().Be(JanelaDaTeleconsulta.Aberta, "a antecedência é configurável");
        Em(13, 59, minutosAntes: 0).Should().Be(JanelaDaTeleconsulta.Cedo);
        RegrasDaTeleconsulta.Janela(Dia.AddDays(-1), Inicio, Fim, Dia.ToDateTime(new TimeOnly(13, 55)), 10).Should().Be(JanelaDaTeleconsulta.Encerrada, "ontem já passou");
        RegrasDaTeleconsulta.Janela(Dia.AddDays(1), Inicio, Fim, Dia.ToDateTime(new TimeOnly(13, 55)), 10).Should().Be(JanelaDaTeleconsulta.Cedo, "amanhã ainda não abre");
    }

    [Fact]
    public void A_antecedencia_fica_entre_0_e_60_minutos_e_vazia_vale_10()
    {
        RegrasDaTeleconsulta.MinutosAntes(null).Should().Be(10);
        RegrasDaTeleconsulta.MinutosAntes(-5).Should().Be(0);
        RegrasDaTeleconsulta.MinutosAntes(15).Should().Be(15);
        RegrasDaTeleconsulta.MinutosAntes(600).Should().Be(60, "mais que uma hora deixaria a sala aberta à toa");
        RegrasDaTeleconsulta.AbreAs(Dia, Inicio, 15).Should().Be(Dia.ToDateTime(new TimeOnly(13, 45)));
    }

    [Theory]
    [InlineData("https://video.ferramenta.exemplo/sala-abc", true)]
    [InlineData("  https://video.ferramenta.exemplo/sala-abc  ", true)]
    [InlineData("http://video.ferramenta.exemplo/sala-abc", false)]
    [InlineData("video.ferramenta.exemplo/sala-abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://usuario:senha@video.ferramenta.exemplo/sala", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void O_link_de_outra_ferramenta_so_vale_com_https_completo(string? link, bool vale)
    {
        (RegrasDaTeleconsulta.LinkValido(link) is not null).Should().Be(vale);
        if (vale) RegrasDaTeleconsulta.LinkValido(link).Should().Be(link!.Trim());
        RegrasDaTeleconsulta.LinkValido("https://video.ferramenta.exemplo/" + new string('a', 500)).Should().BeNull("até 500 letras");
    }

    [Fact]
    public void O_aceite_vale_uma_vez_com_a_versao_do_texto_e_o_texto_diz_que_nao_ha_gravacao()
    {
        var t = TeleconsultaDoAgendamento.Marcar(Guid.NewGuid(), Agora);
        (t.Ativa, t.Aceita, t.SalaAberta).Should().Be((true, false, false));
        t.Aceitar(Agora);
        t.Aceitar(Agora.AddHours(1));
        (t.AceiteEm, t.VersaoDoAceite).Should().Be((Agora, RegrasDaTeleconsulta.VersaoDoAceite), "aceitar de novo não muda a data");
        RegrasDaTeleconsulta.TextoDoAceite.Should().Contain(l => l.Contains("não é gravada", StringComparison.Ordinal));

        t.Desmarcar(Agora);
        FluentActions.Invoking(() => t.Aceitar(Agora)).Should().Throw<RegraVioladaException>("horário presencial não tem aceite de teleconsulta");
        t.Reativar(Agora.AddDays(1));
        (t.Ativa, t.AceiteEm).Should().Be((true, Agora), "voltar a ser teleconsulta mantém o aceite do mesmo texto");
    }

    [Fact]
    public void A_sala_e_a_mesma_ate_encerrar_e_desmarcar_encerra_a_sala()
    {
        var t = TeleconsultaDoAgendamento.Marcar(Guid.NewGuid(), Agora);
        t.AbrirSala("abcdefghijklmnopqrstuvwxyz", Agora);
        t.AbrirSala("abcdefghijklmnopqrstuvwxyz", Agora.AddMinutes(5));
        (t.Sala, t.SalaAbertaEm, t.SalaAberta).Should().Be(("abcdefghijklmnopqrstuvwxyz", Agora, true));
        t.EncerrarSala(Agora.AddMinutes(30));
        (t.SalaAberta, t.SalaEncerradaEm).Should().Be((false, Agora.AddMinutes(30)));
        t.AbrirSala("outrasalaoutrasalaoutrasal", Agora.AddMinutes(40));
        (t.Sala, t.SalaAberta, t.SalaEncerradaEm).Should().Be(("outrasalaoutrasalaoutrasal", true, null));
        t.Desmarcar(Agora.AddMinutes(50));
        (t.Ativa, t.SalaAberta).Should().Be((false, false));
        FluentActions.Invoking(() => t.AbrirSala("maisumasalamaisumasalamais", Agora)).Should().Throw<RegraVioladaException>();
        FluentActions.Invoking(() => TeleconsultaDoAgendamento.Marcar(Guid.NewGuid(), Agora).AbrirSala(" ", Agora)).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void O_recurso_nasce_desligado_e_marcado_como_novo()
    {
        var d = CatalogoDeRecursos.Achar(RecursosDaTeleconsulta.Teleconsulta);
        d.Should().NotBeNull();
        (d!.LigadoPorPadrao, d.NovoDesde).Should().Be((false, "v115"), "ligar pede a decisão da direção e o servidor configurado");
        DecisaoDoRecurso.EstaLigado(RecursosDaTeleconsulta.Teleconsulta, [], "Production", null, null).Should().BeFalse("sem regra, nada aparece");
    }

    [Fact]
    public void O_texto_de_cada_versao_do_aceite_fica_fixo_e_o_que_vale_e_o_da_versao_atual()
    {
        // v115, revisão: o texto estava solto da versão. Mudou o texto? Acrescente uma versão nova; a v1 não muda (o paciente aceitou ESTE).
        RegrasDaTeleconsulta.TextosDoAceite["v1"].Should().Equal(
            "A consulta é por vídeo, pela internet, com o profissional da clínica.",
            "A consulta não é gravada: nem a imagem, nem o som.",
            "Fique num lugar reservado, com boa conexão. Se a ligação cair, entre de novo pelo mesmo botão.",
            "O profissional pode pedir que você venha à clínica se o exame por vídeo não bastar.");
        RegrasDaTeleconsulta.TextoDoAceite.Should().BeSameAs(RegrasDaTeleconsulta.TextosDoAceite[RegrasDaTeleconsulta.VersaoDoAceite]);
    }

    [Fact]
    public void O_horario_que_passa_da_meia_noite_termina_no_dia_seguinte()
    {
        var noite = new TimeOnly(23, 30);
        var meiaNoiteEMeia = new TimeOnly(0, 30);
        RegrasDaTeleconsulta.Termino(Dia, noite, meiaNoiteEMeia).Should().Be(Dia.AddDays(1).ToDateTime(new TimeOnly(1, 30)));
        RegrasDaTeleconsulta.Janela(Dia, noite, meiaNoiteEMeia, Dia.AddDays(1).ToDateTime(new TimeOnly(0, 10)), 10).Should().Be(JanelaDaTeleconsulta.Aberta);
        RegrasDaTeleconsulta.Janela(Dia, noite, meiaNoiteEMeia, Dia.AddDays(1).ToDateTime(new TimeOnly(1, 30)), 10).Should().Be(JanelaDaTeleconsulta.Aberta);
        RegrasDaTeleconsulta.Janela(Dia, noite, meiaNoiteEMeia, Dia.AddDays(1).ToDateTime(new TimeOnly(1, 31)), 10).Should().Be(JanelaDaTeleconsulta.Encerrada);
        RegrasDaTeleconsulta.Termino(Dia, Inicio, Fim).Should().Be(Dia.ToDateTime(new TimeOnly(15, 30)), "o horário comum não muda");
    }

    [Fact]
    public void Trocar_a_sala_tira_a_sala_sem_encerrar_e_sem_sala_nao_muda_nada()
    {
        var t = TeleconsultaDoAgendamento.Marcar(Guid.NewGuid(), Agora);
        t.TrocarSala().Should().BeFalse();
        t.AbrirSala("sala-ficticia", Agora);
        t.TrocarSala().Should().BeTrue();
        (t.Sala, t.SalaAberta, t.SalaEncerradaEm).Should().Be(((string?)null, false, (DateTimeOffset?)null));
    }

    [Fact]
    public void Aceite_de_versao_antiga_nao_vale_e_aceitar_de_novo_grava_a_versao_atual()
    {
        var t = TeleconsultaDoAgendamento.Marcar(Guid.NewGuid(), Agora);
        typeof(TeleconsultaDoAgendamento).GetProperty(nameof(TeleconsultaDoAgendamento.AceiteEm))!.SetValue(t, Agora);
        typeof(TeleconsultaDoAgendamento).GetProperty(nameof(TeleconsultaDoAgendamento.VersaoDoAceite))!.SetValue(t, "v0");
        (t.Aceita, t.AceiteValendoEm).Should().Be((false, (DateTimeOffset?)null));
        t.Aceitar(Agora.AddHours(1));
        (t.Aceita, t.AceiteEm, t.VersaoDoAceite).Should().Be((true, Agora.AddHours(1), RegrasDaTeleconsulta.VersaoDoAceite));
    }

    [Fact]
    public void O_medico_abre_a_sala_de_30_minutos_antes_ate_o_fim_com_a_tolerancia()
    {
        string? Em(DateOnly dia, int hora, int minuto) => RegrasDaTeleconsulta.PorQueOMedicoNaoAbre(Dia, Inicio, Fim, dia.ToDateTime(new TimeOnly(hora, minuto)));
        Em(Dia, 13, 29).Should().Be("A sala abre às 13:30, 30 minutos antes do horário.");
        Em(Dia.AddDays(-2), 13, 40).Should().Be("A sala abre no dia da consulta (12/11), às 13:30.", "dias antes, o token valeria até o horário");
        Em(Dia, 13, 30).Should().BeNull();
        Em(Dia, 15, 30).Should().BeNull("o médico atrasou: ainda abre até 60 minutos depois do fim");
        Em(Dia, 15, 31).Should().Be("O horário desta teleconsulta já passou: a sala não abre mais.", "depois, o token nasceria vencido");
    }
}
