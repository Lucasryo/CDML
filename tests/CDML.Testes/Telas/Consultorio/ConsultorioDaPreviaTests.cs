using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// O consultório da prévia (dados fictícios) não mente para quem demonstra o sistema:
/// B21: o paciente cadastrado na demonstração começa com o prontuário vazio (sem alergia, remédio nem consulta inventados);
/// B26: o "atendido" do consultório chega à recepção, e o finalizar não inventa um valor a receber.
/// </summary>
public class ConsultorioDaPreviaTests : ContextoDasTelas
{
    /// <summary>Quem atende na prévia é a médica fictícia ("ver como" Profissional); o Master só vê (D042).</summary>
    public ConsultorioDaPreviaTests() => VerComoProfissional();

    private IConsultorioNaTela Consultorio => Services.GetRequiredService<IConsultorioNaTela>();

    [Fact]
    public async Task B21_paciente_cadastrado_na_demonstracao_comeca_sem_historico_inventado()
    {
        VerComoMaster(); // cadastrar paciente é da recepção; o Master lê o histórico
        var salvo = await Services.GetRequiredService<IPacientesNaTela>().SalvarAsync(null, new DadosDoPaciente("Paciente Novo da Demonstração", null,
            new DateOnly(1985, 5, 10), null, SexoDoPaciente.NaoInformado, "(21) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null));
        salvo.Ok.Should().BeTrue(salvo.Mensagem);
        var novo = salvo.Id!.Value;

        (await Services.GetRequiredService<IClinicoNaTela>().ProblemasAsync(novo)).Should().BeEmpty("ninguém registrou alergia nem problema para quem acabou de chegar");
        var historico = await Consultorio.HistoricoAsync(novo);
        historico.Should().NotBeNull();
        historico!.Itens.Should().BeEmpty("nenhuma consulta antiga é inventada para o paciente novo");
        historico.Resumo!.Alergias.Should().BeNull();
        historico.Resumo.MedicamentosEmUso.Should().BeNull();
    }

    [Fact]
    public async Task B21_os_pacientes_da_semente_continuam_com_o_historico_de_demonstracao()
    {
        var fila = await Consultorio.FilaAsync();
        var semente = fila.Linhas[0].PacienteId;
        (await Services.GetRequiredService<IClinicoNaTela>().ProblemasAsync(semente)).Should().NotBeEmpty();
    }

    [Fact]
    public async Task O_risco_do_meu_dia_e_o_que_a_enfermagem_gravou_na_triagem()
    {
        var triagem = Services.GetRequiredService<ITriagemNaTela>();
        var fila = await Consultorio.FilaAsync();
        foreach (var l in fila.Linhas)
        {
            var gravada = await triagem.TriagemAsync(l.AgendamentoId);
            l.Classificacao.Should().Be(gravada?.Classificacao, "sem triagem não há selo de risco; com triagem, o risco é o que a enfermagem assinou");
        }
    }

    [Fact]
    public async Task B26_finalizar_no_consultorio_marca_atendido_na_recepcao_sem_valor_inventado()
    {
        var fila = await Consultorio.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando && l.Particular);
        var iniciado = await Consultorio.IniciarAsync(linha.AgendamentoId);
        iniciado.Ok.Should().BeTrue(iniciado.Mensagem);

        var fim = await Consultorio.FinalizarAsync(iniciado.Id!.Value, new EvolucaoInformada(null, null, null, "Evolução fictícia do teste.", null));
        fim.Resultado.Ok.Should().BeTrue(fim.Resultado.Mensagem);
        fim.Resultado.Mensagem.Should().NotContain("180", "a prévia não inventa um valor a receber");

        var agenda = await Services.GetRequiredService<IAgendaNaTela>().MinhaAgendaAsync(fila.Hoje);
        agenda.Dias.SelectMany(d => d.Agendamentos).Single(a => a.AgendamentoId == linha.AgendamentoId)
            .Situacao.Should().Be(SituacaoDoAgendamento.Atendido, "o que o consultório faz chega à Recepção do dia e ao Início");
    }
}
