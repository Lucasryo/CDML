using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// v111, "O mês que vem aí" no banco de verdade (hoje fictício: quinta, 12/11/2026; consulta da profissional a R$ 350). Os
/// horários e o preço são os da Receita prevista; as contas são as da Previsão de caixa; a conta do atendimento marcado não
/// entra duas vezes; o horário de hoje e o de depois dos 30 dias ficam de fora.
/// </summary>
public class MesQueVemAiNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid profissional, string nome, string cpf, DateOnly dia)
    {
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1985, 5, 20), RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino,
            "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, new TimeOnly(13, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Conta_so_os_horarios_dos_proximos_30_dias_e_nao_soma_duas_vezes_a_conta_do_atendimento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pago = await MarcarAsync(a, c.Profissional, "Ana Pagou Exemplo", "111444777", Hoje.AddDays(7));
        await MarcarAsync(a, c.Profissional, "Bia Deve Exemplo", "222555888", Hoje.AddDays(14));
        await MarcarAsync(a, c.Profissional, "Caio Longe Exemplo", "333666999", Hoje.AddDays(35));   // fora dos 30 dias
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(pago, new ParteInformada(FormaNoBalcao.Pix, 350m)));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);

        a.Usuario.EntrarComoGestor();
        var m = await a.Servico<IMesQueVemAi>().DosProximosDiasAsync();

        (m.De, m.Ate).Should().Be((Hoje.AddDays(1), Hoje.AddDays(30)));
        m.Fatos.Horarios.Should().Be(2, "o horário de hoje (do cenário) e o de daqui a 35 dias não entram");
        m.Fatos.ReceitaMarcada.Should().Be(700m);
        m.Fatos.AReceberDoParticular.Should().Be(350m, "a Ana já pagou ao marcar");
        m.Comparecimento.Should().BeNull("o banco novo não tem histórico de faltas");
        m.Receita.Should().Be(new FaixaProvavel(700m, 700m, 700m));

        // Os números batem entre telas: as contas e o saldo são os da Previsão de caixa.
        var caixa = await a.Servico<IRelatoriosDoFinanceiro>().PrevisaoDeCaixaAsync(30);
        m.Fatos.SaldoHoje.Should().Be(caixa.SaldoHoje);
        m.Saidas.Should().Be(caixa.Dias.Sum(p => p.Saidas));

        // A conta da Bia (a receber) já entrou pelos horários: não aparece de novo em contas a receber (seriam R$ 700). Os R$ 350
        // que ficam são a conta do horário de HOJE do cenário, ainda não recebida: vence hoje e é conta a receber de verdade.
        caixa.Dias.Where(p => p.Dia <= m.Ate).Sum(p => p.Entradas).Should().Be(700m, "a Previsão de caixa vê as duas contas em aberto");
        m.Fatos.ContasAReceber.Should().Be(350m);
        m.Entradas.Provavel.Should().Be(700m);
        m.SaldoNoFim.Provavel.Should().Be(caixa.SaldoHoje + 700m - m.Saidas);
    }

    [FatoComBanco]
    public async Task Quem_nao_ve_o_financeiro_nao_le_a_previsao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var ler = () => a.Servico<IMesQueVemAi>().DosProximosDiasAsync();
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
