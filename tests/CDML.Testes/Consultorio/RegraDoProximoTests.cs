using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>O "Chamar próximo" do médico (dono, 26/11/2026): quem é a vez, numa regra só para o motor e a prévia.</summary>
public class RegraDoProximoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    private static AgendamentoNaTela Marcado(string nome, int hora, SituacaoDoAgendamento situacao = SituacaoDoAgendamento.Agendado, bool semHorario = false) =>
        new(Guid.NewGuid(), Guid.NewGuid(), nome, null, Guid.NewGuid(), "Dra. Exemplo", Hoje, new TimeOnly(hora, 0), new TimeOnly(hora, 30), TipoDeAgendamento.Consulta,
            null, null, false, situacao, null, null, null, null, GuiaDoAtendimento.NaoSeAplica, null, null, null, null, null, 0, semHorario);

    private static LinhaDaFilaDoConsultorio NaFila(AgendamentoNaTela a, SituacaoDoAtendimentoClinico situacao, bool doUsuario = true) =>
        new(a.AgendamentoId, null, a.PacienteId, a.Paciente, 40, a.Inicio, false, "Consulta", true, null, situacao, Agora.AddMinutes(-10), null, 0, null, 10, 0, [],
            DoUsuario: doUsuario);

    private static FilaDoConsultorio Fila(params LinhaDaFilaDoConsultorio[] linhas) => new(true, Guid.NewGuid(), "Dra. Exemplo", Hoje, linhas);

    [Fact]
    public void Quem_chegou_e_aguarda_vem_antes_de_quem_esta_marcado_na_ordem_da_fila()
    {
        var cedo = Marcado("Ana Fictícia", 8);
        var chegouDepois = Marcado("Bruno Fictício", 11, SituacaoDoAgendamento.Chegou);
        var chegouAntes = Marcado("Carla Fictícia", 12, SituacaoDoAgendamento.Chegou);
        var fila = Fila(NaFila(chegouAntes, SituacaoDoAtendimentoClinico.Aguardando), NaFila(chegouDepois, SituacaoDoAtendimentoClinico.Aguardando));
        RegraDoProximo.AChamar(fila, [cedo, chegouDepois, chegouAntes]).Should().Be(chegouAntes.AgendamentoId, "a ordem é a da fila (prioridade e chegada)");
    }

    [Fact]
    public void Sem_ninguem_aguardando_chama_o_primeiro_marcado_que_nao_chegou_pelo_horario()
    {
        var naSala = Marcado("Ana Fictícia", 8, SituacaoDoAgendamento.EmAtendimento);
        var atendido = Marcado("Bruno Fictício", 9, SituacaoDoAgendamento.Atendido);
        var faltou = Marcado("Davi Fictício", 9, SituacaoDoAgendamento.Faltou);
        var atrasada = Marcado("Carla Fictícia", 9, SituacaoDoAgendamento.Confirmado);
        var depois = Marcado("Elisa Fictícia", 11);
        var semHorario = Marcado("Fábio Fictício", 7, semHorario: true);
        var fila = Fila(NaFila(naSala, SituacaoDoAtendimentoClinico.EmAtendimento));
        RegraDoProximo.AChamar(fila, [depois, semHorario, faltou, naSala, atrasada, atendido]).Should().Be(atrasada.AgendamentoId);
    }

    [Fact]
    public void O_paciente_de_outro_profissional_e_quem_ja_foi_chamado_nao_entram()
    {
        var deOutro = Marcado("Ana Fictícia", 8, SituacaoDoAgendamento.Chegou);
        var chamado = Marcado("Bruno Fictício", 9, SituacaoDoAgendamento.Chegou);
        var fila = Fila(NaFila(deOutro, SituacaoDoAtendimentoClinico.Aguardando, doUsuario: false), NaFila(chamado, SituacaoDoAtendimentoClinico.Chamado));
        RegraDoProximo.AChamar(fila, [deOutro, chamado]).Should().BeNull("ninguém do usuário aguarda e todos os marcados já estão na fila");
    }
}
