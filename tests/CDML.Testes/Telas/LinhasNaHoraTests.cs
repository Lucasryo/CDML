using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v98-2, item 3 (dono, 30/11/2026): Chegou, Receber e Faltou aparecem na linha na hora do clique e voltam, com aviso, se a gravação
/// falhar. Sem banco e sem tela: o previsto, a recusa, a falta de resposta e a releitura. Dados fictícios.
/// </summary>
public class LinhasNaHoraTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 30, 9, 12, 0, TimeSpan.FromHours(-3));

    private static AgendamentoNaTela Linha() => new(Guid.NewGuid(), Guid.NewGuid(), "Paciente Exemplo Linha", null, Guid.NewGuid(), "Dra. Exemplo",
        new DateOnly(2026, 11, 30), new TimeOnly(9, 0), new TimeOnly(9, 30), TipoDeAgendamento.Consulta, null, null, false, SituacaoDoAgendamento.Agendado,
        null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0);

    private static ResultadoDaAcao Ok() => new(true, "Chegada registrada", new Dictionary<string, string>());

    private static ResultadoDaAcao Recusa(string motivo) => new(false, motivo, new Dictionary<string, string>());

    [Fact]
    public async Task A_linha_mostra_o_previsto_enquanto_grava_e_fica_ate_a_releitura()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        var redesenhos = 0;
        AgendamentoNaTela? vistaDuranteAGravacao = null;
        var r = await linhas.GravarAsync(LinhasNaHora.Chegou(a, Agora), "A chegada", () =>
        {
            vistaDuranteAGravacao = linhas.Na(a);
            linhas.Assentou();   // uma releitura no meio (outro evento) não apaga o que ainda está gravando
            return Task.FromResult(Ok());
        }, () => redesenhos++, _ => throw new InvalidOperationException("aceita não avisa"), _ => null);

        r!.Ok.Should().BeTrue();
        redesenhos.Should().Be(1, "o previsto aparece antes de a gravação começar");
        vistaDuranteAGravacao!.Situacao.Should().Be(SituacaoDoAgendamento.Chegou);
        vistaDuranteAGravacao.ChegouEm.Should().Be(Agora);
        linhas.Aplicar([a]).Single().Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "aceita, fica até a releitura trazer o dado do banco");
        linhas.Assentou();
        linhas.Na(a).Should().BeSameAs(a, "relida a fila, vale o banco");
    }

    [Fact]
    public async Task Recusada_a_linha_volta_e_o_aviso_diz_o_motivo()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        string? aviso = null;
        var r = await linhas.GravarAsync(LinhasNaHora.Faltou(a), "A falta", () => Task.FromResult(Recusa("Ainda não passou do horário.")), () => { },
            t => aviso = t, x => x.Mensagem);

        r!.Ok.Should().BeFalse();
        linhas.Na(a).Should().BeSameAs(a, "a linha volta como estava");
        aviso.Should().Be("A falta de Paciente Exemplo Linha não foi registrada: Ainda não passou do horário. A linha voltou como estava.");
    }

    [Fact]
    public async Task Sem_resposta_a_linha_volta_o_aviso_pede_para_conferir_e_o_erro_fica_no_registro()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        string? aviso = null;
        Exception? registrado = null;
        var r = await linhas.GravarAsync(LinhasNaHora.Chegou(a, Agora), "A chegada", () => Task.FromException<ResultadoDaAcao>(new TimeoutException("banco")),
            () => { }, t => aviso = t, _ => null, ex => registrado = ex);

        r.Should().BeNull();
        linhas.TemPrevista(a.AgendamentoId).Should().BeFalse();
        aviso.Should().Contain("ficou sem resposta do sistema").And.Contain("A linha voltou como estava");
        registrado.Should().BeOfType<TimeoutException>();
    }

    [Fact]
    public void O_recebido_aparece_pago_ate_a_releitura()
    {
        var linhas = new LinhasNaHora();
        var a = Linha();
        linhas.Lembrar(a).Should().BeSameAs(a);
        linhas.Ultima.Should().BeSameAs(a, "o pop-out do balcão fecha antes de avisar que recebeu");
        linhas.Mostrar(LinhasNaHora.Pago(a));
        linhas.Na(a).Pago.Should().BeTrue();
        linhas.Assentou();
        linhas.Na(a).Pago.Should().BeFalse("a releitura traz o que o banco diz");
    }
}
