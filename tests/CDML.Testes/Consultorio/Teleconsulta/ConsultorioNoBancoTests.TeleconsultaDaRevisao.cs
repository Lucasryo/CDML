using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v115, achados da revisão do PR #24 na teleconsulta (DESLIGADA na clínica, mas sem defeito), no banco de verdade: remarcar,
/// desmarcar e falta trocam a sala; o link do paciente vale poucos minutos (o do médico, até o fim do horário); o aceite de outra
/// versão do texto não deixa entrar; o horário que termina perto da meia-noite continua no portal na tolerância. Quinta, 12/11/2026. Dados fictícios.
/// Prova negativa (feita): sem a troca da sala no remarcar, sem o prazo do paciente, sem a versão no aceite ou sem ler "desde
/// ontem", estes testes caem.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    /// <summary>Uma sala de vídeo que guarda o pedido e devolve uma sala nova a cada abertura sem sala aberta.</summary>
    private sealed class SalaQueGuarda : ISalaDeVideo
    {
        private int _numero;

        public List<PedidoDaSala> Pedidos { get; } = [];

        public string Adaptador => "teste";

        public bool Configurada => true;

        public bool PedeLinkExterno => false;

        public string? Pendencia => null;

        public Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default)
        {
            Pedidos.Add(pedido);
            var sala = pedido.SalaAberta ?? $"sala-ficticia-{++_numero}";
            return Task.FromResult(ResultadoDaSala.Pronta(new SalaDeVideo(sala, new Uri($"https://video.exemplo.invalid/{sala}?m"), new Uri($"https://video.exemplo.invalid/{sala}?p"))));
        }

        public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.Pronta);
    }

    private static async Task<(Guid Agendamento, ServicoDaTeleconsulta Tele, SalaQueGuarda Sala)> TeleconsultaComSalaAsync(Cenario c)
    {
        await LigarTeleconsultaAsync(c.A);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var sala = new SalaQueGuarda();
        var tele = Tele(c.A, sala);
        Recepcao(c);
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        c.A.Relogio.Hora = new TimeOnly(13, 52);
        Dra(c);
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeTrue();
        (await SalaAsync(c, ag)).Should().Be("sala-ficticia-1");
        return (ag, tele, sala);
    }

    private static Task<string?> SalaAsync(Cenario c, Guid ag) =>
        c.A.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().Where(t => t.AgendamentoId == ag).Select(t => t.Sala).SingleAsync();

    [FatoComBanco]
    public async Task Remarcar_e_desmarcar_a_teleconsulta_trocam_a_sala_e_o_link_antigo_nao_volta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, _, sala) = await TeleconsultaComSalaAsync(c);

        Recepcao(c);
        var remarcado = await a.Servico<IServicoDaAgenda>().RemarcarAsync(ag, Hoje, new TimeOnly(16, 0), false);
        remarcado.Sucesso.Should().BeTrue(remarcado.Mensagem);
        (await SalaAsync(c, ag)).Should().BeNull("o horário mudou: a sala antiga sai");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "teleconsulta.sala-trocada")).Should().Be(1);

        a.Relogio.Hora = new TimeOnly(15, 52);
        Dra(c);
        var nova = await Tele(a, sala).AbrirComoMedicoAsync(ag);   // outra tela (outro escopo), como no sistema
        nova.Valor!.AbsoluteUri.Should().Contain("sala-ficticia-2", "a próxima abertura cria outra sala").And.NotContain("sala-ficticia-1");

        Recepcao(c);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(ag, "Paciente pediu")).Sucesso.Should().BeTrue();
        (await SalaAsync(c, ag)).Should().BeNull("desmarcado: a sala sai");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().CountAsync(r => r.Acao == "teleconsulta.sala-trocada")).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Falta_na_teleconsulta_troca_a_sala()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, _, _) = await TeleconsultaComSalaAsync(c);

        a.Relogio.Hora = new TimeOnly(15, 0);
        Recepcao(c);
        var falta = await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(ag);
        falta.Sucesso.Should().BeTrue(falta.Mensagem);
        (await SalaAsync(c, ag)).Should().BeNull();
    }

    [FatoComBanco]
    public async Task O_link_do_paciente_vale_15_minutos_e_o_do_medico_ate_o_fim_do_horario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, tele, sala) = await TeleconsultaComSalaAsync(c);
        var fimComTolerancia = new DateTimeOffset(2026, 11, 12, 15, 30, 0, TimeSpan.FromHours(-3));   // 14:00 + 30 min + 60 de tolerância
        var doMedico = sala.Pedidos.Single();
        (doMedico.ValidaAte, doMedico.PacienteValidoAte).Should().Be((fimComTolerancia, fimComTolerancia), "o médico abre: o prazo é o do horário");

        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        var doPaciente = sala.Pedidos[^1];
        doPaciente.ValidaAte.Should().Be(fimComTolerancia);
        doPaciente.PacienteValidoAte.Should().Be(a.Relogio.Agora.AddMinutes(RegrasDaTeleconsulta.MinutosDoLinkDoPaciente), "o link encaminhado não vale o horário inteiro");

        a.Relogio.Hora = new TimeOnly(15, 25);
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        sala.Pedidos[^1].PacienteValidoAte.Should().Be(fimComTolerancia, "perto do fim, nunca passa do prazo do médico");
    }

    [FatoComBanco]
    public async Task O_aceite_de_outra_versao_do_texto_nao_deixa_entrar_e_o_paciente_aceita_o_texto_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, _, sala) = await TeleconsultaComSalaAsync(c);
        await a.Banco().Set<TeleconsultaDoAgendamento>().Where(t => t.AgendamentoId == ag).ExecuteUpdateAsync(s => s.SetProperty(t => t.VersaoDoAceite, "v0"));
        var tele = Tele(a, sala);   // outra tela (outro escopo): lê o aceite gravado

        var noPortal = (await tele.DoPacienteAsync(c.Paciente)).Single();
        (noPortal.Aceita, noPortal.PodeEntrar).Should().Be((false, false), "o texto mudou depois do aceite");
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Mensagem.Should().Be(ServicoDaTeleconsulta.FraseSemAceite);
        Dra(c);
        (await tele.DoAtendimentoAsync(ag))!.AceiteEm.Should().BeNull("o médico não vê como aceito o texto antigo");

        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync(t => t.AgendamentoId == ag)).VersaoDoAceite.Should().Be(RegrasDaTeleconsulta.VersaoDoAceite);
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task O_horario_que_termina_perto_da_meia_noite_continua_no_portal_depois_da_virada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (ag, _, sala) = await TeleconsultaComSalaAsync(c);
        // 23:00 às 23:30 (o encaixe da noite), posto direto no horário: a agenda da recepção não abre nessa hora. A tolerância de 60
        // minutos vai até 00:30 do dia seguinte.
        var banco = a.Banco();
        var h = await banco.Set<Agendamento>().SingleAsync(x => x.Id == ag);
        h.Remarcar(Hoje, new TimeOnly(23, 0), 30, true);
        await banco.SaveChangesAsync();
        var tele = Tele(a, sala);

        a.Relogio.Hoje = Hoje.AddDays(1);
        a.Relogio.Hora = new TimeOnly(0, 20);
        var depois = (await tele.DoPacienteAsync(c.Paciente)).Should().ContainSingle("00:20 está dentro da tolerância do horário que acabou 23:30").Subject;
        depois.PodeEntrar.Should().BeTrue(depois.PorQueNaoEntra);
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();

        a.Relogio.Hora = new TimeOnly(0, 31);
        (await tele.DoPacienteAsync(c.Paciente)).Should().BeEmpty("passou da tolerância");
    }

    [FatoComBanco]
    public async Task O_medico_nao_abre_a_sala_fora_da_janela_e_o_atendimento_diz_quando_abre()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var sala = new SalaQueGuarda();
        var tele = Tele(a, sala);
        Recepcao(c);
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();

        Dra(c);
        a.Relogio.Hora = new TimeOnly(10, 0);
        (await tele.DoAtendimentoAsync(ag))!.PorQueNaoAbre.Should().Be("A sala abre às 13:30, 30 minutos antes do horário.");
        var cedo = await tele.AbrirComoMedicoAsync(ag);
        (cedo.Sucesso, cedo.Mensagem).Should().Be((false, "A sala abre às 13:30, 30 minutos antes do horário."));
        sala.Pedidos.Should().BeEmpty("nenhuma sala pedida fora da janela");

        a.Relogio.Hora = new TimeOnly(13, 30);
        (await tele.DoAtendimentoAsync(ag))!.PodeAbrir.Should().BeTrue();
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeTrue();

        a.Relogio.Hora = new TimeOnly(15, 31);
        (await tele.DoAtendimentoAsync(ag))!.PorQueNaoAbre.Should().Be("O horário desta teleconsulta já passou: a sala não abre mais.");
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeFalse("o token nasceria vencido");
    }
}
