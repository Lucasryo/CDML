using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recursos;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v117 (TOP5 do financeiro, item 3; L4/L8 do teste de leigo): os alertas do dinheiro em "Precisa de você": atendidos sem conta, devolver
/// a pacientes e contas a pagar que vencem em até 3 dias. Cada linha só escreve o que a tela de origem já lê. Dados fictícios.
/// </summary>
public class AlertasDoDinheiroTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [Fact]
    public void Atendidos_sem_conta_viram_uma_linha_com_o_total_e_o_mais_antigo()
    {
        var p = RegrasDosAlertasDoDinheiro.DeAtendidosSemConta(
        [
            new AtendidoSemConta(Guid.NewGuid(), new DateOnly(2026, 11, 3), new TimeOnly(9, 0), "Paciente Exemplo Um", "Dra. Exemplo", "Consulta", 150m),
            new AtendidoSemConta(Guid.NewGuid(), new DateOnly(2026, 11, 10), new TimeOnly(10, 0), "Paciente Exemplo Dois", "Dra. Exemplo", "Consulta", null),
        ])!;
        (p.Tipo, p.Quantidade, p.Valor, p.Data, p.Acao, p.Frase).Should()
            .Be((TiposDePendencia.AtendidosSemConta, 2, (decimal?)150m, (DateOnly?)new DateOnly(2026, 11, 3), "Lançar", "2 atendidos sem conta a receber."));
        p.Apoio.Should().Be("O mais antigo é de 03/11; 1 sem preço na tabela");
        RegrasDosAlertasDoDinheiro.DeAtendidosSemConta([]).Should().BeNull("nada pendente, nada pede ação");
    }

    [Fact]
    public void Devolucoes_somam_o_valor_e_contam_os_pacientes()
    {
        var p = RegrasDosAlertasDoDinheiro.DeDevolucoes(2, 170m)!;
        (p.Tipo, p.Quantidade, p.Valor, p.Acao).Should().Be((TiposDePendencia.DevolverAPacientes, 2, (decimal?)170m, "Devolver"));
        p.Frase.Should().Be("Devolver R$ 170,00 a 2 pacientes.");
        RegrasDosAlertasDoDinheiro.DeDevolucoes(0, 0m).Should().BeNull();
    }

    [Fact]
    public void Contas_a_pagar_dos_proximos_3_dias_viram_uma_linha()
    {
        var p = RegrasDosAlertasDoDinheiro.DePagarVencendo(new TotalDaAba(AbaDasContas.AVencer, 3, 900m), Hoje)!;
        (p.Tipo, p.Quantidade, p.Valor, p.Data, p.Acao, p.Frase, p.Apoio).Should()
            .Be((TiposDePendencia.PagarVencendo, 3, (decimal?)900m, (DateOnly?)Hoje.AddDays(3), "Pagar", "3 contas a pagar vencem em até 3 dias.", "até 15/11"));
        RegrasDosAlertasDoDinheiro.DePagarVencendo(new TotalDaAba(AbaDasContas.AVencer, 0, 0m), Hoje).Should().BeNull();
    }

    [Fact]
    public void Os_tres_tipos_novos_sao_conhecidos_levam_a_tela_que_resolve_e_o_recurso_nasce_ligado()
    {
        TiposDePendencia.Todos.Should().Contain([TiposDePendencia.AtendidosSemConta, TiposDePendencia.DevolverAPacientes, TiposDePendencia.PagarVencendo]);
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino(TiposDePendencia.AtendidosSemConta).Endereco.Should().Be("receber");
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino(TiposDePendencia.DevolverAPacientes).Endereco.Should().Be("receber");
        CDML.Web.Ligacoes.PainelSobreOMotor.Destino(TiposDePendencia.PagarVencendo).Endereco.Should().Be("pagar");
        CatalogoDeRecursos.Todos.Should().ContainSingle(r => r.Chave == RecursosDaClinicaV117.AlertasDoDinheiro).Which.LigadoPorPadrao.Should().BeTrue();
    }
}
