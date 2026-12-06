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
}
