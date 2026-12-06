using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// O dia do particular e os indicadores, sobre o balcão, a agenda e um PostgreSQL de verdade (dados fictícios). Hoje é
/// quinta, 12/11/2026, 10h: um atendimento pago no balcão (PIX + dinheiro), um que chegou e ainda não pagou, uma falta, um
/// a vir à tarde, um de convênio (não entra) e uma parcela vencida de um paciente.
/// </summary>
public class ParticularNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid prof, Guid paciente, int hora, int minuto = 0, DateOnly? dia = null)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, dia ?? Hoje, new TimeOnly(hora, minuto), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<Resultado> ChegarAsync(AmbienteComBanco a, Guid agendamento) =>
        a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0001", null, null));

    [FatoComBanco]
    public async Task Dia_do_particular_soma_o_balcao_por_forma_conta_atendimentos_caixas_e_a_receber_e_os_indicadores_batem()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Particular", "CRM", "654399", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Particular", null, new DateOnly(1980, 3, 14),
            RecepcaoNoBancoTests.Cpf("518237461"), SexoDoPaciente.Feminino, "(11) 90000-0001", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        // Marca com o relógio dois dias antes (ninguém marca no passado); a falta é de ontem, registrada hoje.
        a.Relogio.Hoje = Hoje.AddDays(-2);
        var pago = await MarcarAsync(a, prof, paciente, 11);
        var falta = await MarcarAsync(a, prof, paciente, 11, 30, Hoje.AddDays(-1));
        var semPagar = await MarcarAsync(a, prof, paciente, 12);
        await MarcarAsync(a, prof, paciente, 15);
        a.Relogio.Hoje = Hoje;
        (await ChegarAsync(a, pago)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(pago)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        (await ChegarAsync(a, semPagar)).Sucesso.Should().BeTrue();

        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null,
            [new ParteInformada(FormaNoBalcao.Pix, 150m), new ParteInformada(FormaNoBalcao.Dinheiro, 200m)], true, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);

        // Uma parcela vencida de pacote do paciente.
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Pacote de fisioterapia", null, await a.CategoriaAsync("1.04"), new DateOnly(2026, 10, 1),
            [new ParcelaInformada(120m, new DateOnly(2026, 11, 5)), new ParcelaInformada(120m, new DateOnly(2026, 11, 16))]));

        var dia = await a.Servico<ILeiturasDoParticular>().DiaAsync();

        dia.Dia.Should().Be(Hoje);
        dia.Recebido.Should().Be(new RecebidoNoDia(350m, 200m, 150m, 0m, 0m, 0m, 1));
        dia.Caixas.AlgumAberto.Should().BeTrue();
        dia.Caixas.Gavetas.Should().ContainSingle().Which.Should().Match<CaixaNoDia>(g => g.Gaveta == "Gaveta da recepção" && g.Aberto && g.Operador == CaixaDoDia.NomeDaSessaoDoDia);
        dia.Atendimentos.Should().Be(new AtendimentosDoDia(Total: 3, Atendidos: 1, Pagos: 1, EmAberto: 1, Faltas: 0, APorVir: 1, ValorEmAberto: 350m, Aguardando: 1, EmAtendimento: 0),
            "o que chegou e não pagou já tem a conta prevista desde a marcação (dono, 20/11/2026)");
        // O pacote (2 × 120) e as contas previstas de hoje: quem chegou sem pagar e o das 15h (350 cada). A da falta foi cancelada.
        dia.AReceber.EmAberto.Should().Be(new TotalComQuantidade(940m, 4, new DateOnly(2026, 11, 5)));
        dia.AReceber.Vencido.Valor.Should().Be(0m, "v115: o paciente paga no ato; não existe conta de paciente vencida");
        dia.AReceber.VenceEm7Dias.Valor.Should().Be(820m);
        dia.AReceber.Pacientes.Should().Be(1);
        dia.AReceber.VenceHoje!.Quantidade.Should().Be(2);
        dia.AReceberDeConvenios.Quantidade.Should().Be(0);

        var ind = await a.Servico<ILeiturasDoParticular>().IndicadoresAsync(Hoje.AddDays(-1), Hoje);
        (ind.Recebido, ind.Recebimentos, ind.TicketMedio, ind.Atendimentos, ind.Faltas, ind.TaxaDeFaltas).Should().Be((350m, 1, 350m, 1, 1, 50.0m));
        ind.PorProfissional.Should().ContainSingle().Which.Should().Be(new ProfissionalNoPeriodo(prof, "Dra. Exemplo Particular", 1, 1, 350m));
        ind.PorDia.Should().Equal(new DiaNoPeriodo(Hoje.AddDays(-1), 0, 1, 0m), new DiaNoPeriodo(Hoje, 1, 0, 350m));
        (await a.Servico<ILeiturasDoParticular>().IndicadoresAsync(Hoje.AddDays(-6), Hoje)).PorDia.Should().HaveCount(7);

        // Estornado no balcão não conta.
        (await a.Servico<IServicoDoBalcao>().EstornarAsync(recebido.Valor!.RecebimentoId, "Teste de estorno")).Sucesso.Should().BeTrue();
        var depois = await a.Servico<ILeiturasDoParticular>().DiaAsync();
        depois.Recebido.Total.Should().Be(0m);
        depois.Atendimentos.Pagos.Should().Be(0);
        depois.Atendimentos.EmAberto.Should().Be(2);
        depois.Atendimentos.ValorEmAberto.Should().Be(700m, "a conta do atendimento estornado voltou a ficar em aberto, somada à prevista de quem chegou sem pagar");

        a.Usuario.Entrar("Sem Acesso", []);
        var semPermissao = () => a.Servico<ILeiturasDoParticular>().DiaAsync();
        await semPermissao.Should().ThrowAsync<UnauthorizedAccessException>();
    }
}
