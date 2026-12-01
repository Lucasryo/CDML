using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2, item 3 (dono, 30/11/2026): Chegou, Receber e Faltou aparecem na linha na hora do clique e voltam, com aviso, se a gravação
/// falhar. Revisão da Qualidade do bc72a752: cada ação guarda só a SUA mudança, aplicada sobre a linha lida; a falha tira só a dela;
/// a trava é por linha. Sem banco e sem tela. Dados fictícios.
/// </summary>
public class LinhasNaHoraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 30, 9, 12, 0, TimeSpan.FromHours(-3));

    private static AgendamentoNaTela Linha(string nome = "Paciente Exemplo Linha") => new(Guid.NewGuid(), Guid.NewGuid(), nome, null, Guid.NewGuid(), "Dra. Exemplo",
        new DateOnly(2026, 11, 30), new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null, null, false, SituacaoDoAgendamento.Agendado,
        null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);

    private static ResultadoDaAcao Ok() => new(true, "Registrado", new Dictionary<string, string>());

    private static ResultadoDaAcao Recusa(string motivo) => new(false, motivo, new Dictionary<string, string>());

    private static void Nada(string _) { }

    [Fact]
    public async Task A_linha_mostra_a_mudanca_enquanto_grava_e_fica_ate_a_releitura()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        var redesenhos = 0;
        AgendamentoNaTela? vistaDuranteAGravacao = null;
        var r = await linhas.GravarAsync(a, LinhasNaHora.Chegou(Agora), "A chegada", () =>
        {
            vistaDuranteAGravacao = linhas.Na(a);
            linhas.Grava(a.AgendamentoId).Should().BeTrue("a linha está gravando");
            linhas.Assentou();   // uma releitura no meio (outro evento) não apaga o que ainda está gravando
            return Task.FromResult(Ok());
        }, () => redesenhos++, _ => throw new InvalidOperationException("aceita não avisa"), _ => null);

        r!.Ok.Should().BeTrue();
        redesenhos.Should().Be(1, "a mudança aparece antes de a gravação começar");
        vistaDuranteAGravacao!.Situacao.Should().Be(SituacaoDoAgendamento.Chegou);
        vistaDuranteAGravacao.ChegouEm.Should().Be(Agora);
        linhas.Grava(a.AgendamentoId).Should().BeFalse();
        linhas.Aplicar([a]).Single().Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "aceita, fica até a releitura trazer o dado do banco");
        linhas.Assentou();
        linhas.Na(a).Should().BeSameAs(a, "relida a fila, vale o banco");
    }

    [Fact]
    public async Task Recusada_sai_a_mudanca_e_o_aviso_diz_o_motivo()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        string? aviso = null;
        var r = await linhas.GravarAsync(a, LinhasNaHora.Faltou(), "A falta", () => Task.FromResult(Recusa("Ainda não passou do horário.")), () => { },
            t => aviso = t, x => x.Mensagem);

        r!.Ok.Should().BeFalse();
        linhas.Na(a).Should().BeSameAs(a, "a linha volta como estava");
        aviso.Should().Be("A falta de Paciente Exemplo Linha não foi registrada: Ainda não passou do horário. A linha voltou como estava.");
    }

    [Fact]
    public async Task Sem_resposta_sai_a_mudanca_o_aviso_pede_para_conferir_e_o_erro_fica_no_registro()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        string? aviso = null;
        Exception? registrado = null;
        var r = await linhas.GravarAsync(a, LinhasNaHora.Chegou(Agora), "A chegada", () => Task.FromException<ResultadoDaAcao>(new TimeoutException("banco")),
            () => { }, t => aviso = t, _ => null, ex => registrado = ex);

        r.Should().BeNull();
        linhas.TemPrevista(a.AgendamentoId).Should().BeFalse();
        aviso.Should().Contain("ficou sem resposta do sistema").And.Contain("A linha voltou como estava");
        registrado.Should().BeOfType<TimeoutException>();
    }

    /// <summary>Qualidade, caso 1: o "Pago" depois do pop-out vale sobre a linha LIDA, não sobre a foto do começo da ação.</summary>
    [Fact]
    public void O_pago_vale_sobre_a_linha_lida_e_nao_sobre_a_foto_velha()
    {
        var linhas = new LinhasNaHora();
        var antes = Linha();
        linhas.Lembrar(antes).Should().BeSameAs(antes);
        linhas.Ultima.Should().BeSameAs(antes, "o pop-out do balcão fecha antes de avisar que recebeu");
        linhas.Mostrar(antes.AgendamentoId, LinhasNaHora.Pago());

        // Enquanto o pop-out estava aberto, o médico chamou e atendeu: a linha lida de agora já é outra.
        var lida = antes with { Situacao = SituacaoDoAgendamento.EmAtendimento, ChegouEm = Agora };
        var vista = linhas.Na(lida);
        vista.Pago.Should().BeTrue();
        vista.Situacao.Should().Be(SituacaoDoAgendamento.EmAtendimento, "só o pago é previsto; o resto vem da linha lida");
        vista.ChegouEm.Should().Be(Agora);
        linhas.Assentou();
        linhas.Na(lida).Pago.Should().BeFalse("a releitura traz o que o banco diz");
    }

    /// <summary>Qualidade, caso 2: a falha de uma ação tira só a mudança dela; a de outra ação, já gravada, fica.</summary>
    [Fact]
    public async Task A_falha_tira_so_a_mudanca_daquela_acao()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        linhas.Mostrar(a.AgendamentoId, LinhasNaHora.Pago());   // recebeu no balcão (já gravado)
        await linhas.GravarAsync(a, LinhasNaHora.Faltou(), "A falta", () => Task.FromResult(Recusa("Ainda não passou do horário.")), () => { }, Nada, _ => null);

        var vista = linhas.Na(a);
        vista.Pago.Should().BeTrue("o recebimento gravado continua na linha");
        vista.Situacao.Should().Be(SituacaoDoAgendamento.Agendado, "a falta recusada saiu");
    }

    /// <summary>Qualidade, caso 3: a trava é por linha. Duas linhas seguidas, as duas gravam.</summary>
    [Fact]
    public async Task Duas_linhas_seguidas_as_duas_gravam()
    {
        var linhas = new LinhasNaHora();
        var a = Linha("Paciente Exemplo A");
        var b = Linha("Paciente Exemplo B");
        var soltarA = new TaskCompletionSource<ResultadoDaAcao>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gravandoA = linhas.GravarAsync(a, LinhasNaHora.Faltou(), "A falta", () => soltarA.Task, () => { }, Nada, _ => null);

        linhas.Grava(a.AgendamentoId).Should().BeTrue();
        linhas.Grava(b.AgendamentoId).Should().BeFalse("a outra linha não espera a primeira");
        var rb = await linhas.GravarAsync(b, LinhasNaHora.Chegou(Agora), "A chegada", () => Task.FromResult(Ok()), () => { }, Nada, _ => null);
        soltarA.SetResult(Ok());
        var ra = await gravandoA;

        (ra!.Ok, rb!.Ok).Should().Be((true, true));
        linhas.Na(a).Situacao.Should().Be(SituacaoDoAgendamento.Faltou);
        linhas.Na(b).Situacao.Should().Be(SituacaoDoAgendamento.Chegou);
    }
}
