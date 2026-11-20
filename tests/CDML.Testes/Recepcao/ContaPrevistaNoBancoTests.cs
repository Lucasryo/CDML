using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A conta a receber prevista desde a marcação (dono, 20/11/2026), sobre um PostgreSQL de verdade e dados fictícios. Hoje é
/// quinta, 12/11/2026. Um título só por atendimento (ChaveDoAtendimento): o mesmo que o balcão recebe; cancelar ou faltar cancela
/// a conta com o motivo; remarcar muda o vencimento; pacote que cobre não gera conta.
/// </summary>
public class ContaPrevistaNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Prevista", "CRM", "654399", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Prevista", null, new DateOnly(1981, 4, 2),
            RecepcaoNoBancoTests.Cpf("518237461"), SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente);
    }

    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora)
    {
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<List<Titulo>> TitulosAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        return a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem != null && t.ChaveDeOrigem.StartsWith(chave)).ToListAsync();
    }

    [FatoComBanco]
    public async Task Marcar_sem_pagar_lanca_a_conta_prevista_e_o_balcao_recebe_a_mesma_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = Hoje.AddDays(6);
        var id = await MarcarAsync(c, dia, 9);

        var prevista = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        (prevista.Origem, prevista.ContraparteId, prevista.Cancelado, prevista.Competencia.Month).Should().Be((OrigemDoTitulo.Atendimento, c.Paciente, false, dia.Month));
        prevista.Parcelas.Single().Should().Match<Parcela>(p => p.Valor == 280m && p.Saldo == 280m && p.Vencimento == dia);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "titulo.lancado" && x.EntidadeId == prevista.Id)).Should().Be(1);

        // O selo da agenda e da fila: "A receber R$ 280,00" antes de chegar; "Cobrar R$ 280,00" depois de chegar sem pagar.
        a.Relogio.Hoje = dia;
        string Selo() => CDML.Web.Telas.Recepcao.RotulosDaRecepcao.Pagamento(
            a.Servico<IConsultasDaRecepcao>().FilaAsync(dia).GetAwaiter().GetResult().Itens.Single(x => x.AgendamentoId == id))!.Value.Texto;
        Selo().Should().Be($"A receber {CDML.Web.Design.Formato.Dinheiro(280m)}");
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Selo().Should().Be($"Cobrar {CDML.Web.Design.Formato.Dinheiro(280m)}", "chegou sem pagar: o alerta de cobrar do dia (o médico atende do mesmo jeito)");

        // O balcão recebe a MESMA conta: nada de segunda conta.
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        (await balcao.CobrancaAsync(id))!.ValorSugerido.Should().Be(280m);
        var r = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 280m)], false, Guid.NewGuid()));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        (depois.Id, depois.Parcelas.Single().Saldo).Should().Be((prevista.Id, 0m));
        Selo().Should().Be("Pago · Dinheiro");
    }

    [FatoComBanco]
    public async Task Pago_ao_marcar_a_conta_nasce_e_ja_fica_quitada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var id = await MarcarAsync(c, Hoje.AddDays(4), 10); // segunda, 16/11
        (await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 280m)], false, Guid.NewGuid()))).Sucesso.Should().BeTrue();
        (await TitulosAsync(a, id)).Should().ContainSingle().Which.Parcelas.Single().Saldo.Should().Be(0m);
    }

    [FatoComBanco]
    public async Task Cancelar_ou_faltar_cancela_a_conta_com_o_motivo_e_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var cancelado = await MarcarAsync(c, Hoje.AddDays(6), 9); // quarta, 18/11
        a.Relogio.Hoje = Hoje.AddDays(-1); // marcado na véspera para hoje às 8h; o relógio do teste marca 10h
        var faltou = await MarcarAsync(c, Hoje, 8);
        a.Relogio.Hoje = Hoje;

        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente viajou")).Sucesso.Should().BeTrue();
        var t1 = (await TitulosAsync(a, cancelado)).Should().ContainSingle().Subject;
        (t1.Cancelado, t1.MotivoDoCancelamento, t1.CanceladoPorNome).Should().Be((true, "Consulta cancelada: Paciente viajou", "Joana Recepção"));

        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        var t2 = (await TitulosAsync(a, faltou)).Should().ContainSingle().Subject;
        (t2.Cancelado, t2.MotivoDoCancelamento).Should().Be((true, ContaDoAgendamento.MotivoDaFalta));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "titulo.cancelado" && (x.EntidadeId == t1.Id || x.EntidadeId == t2.Id))).Should().Be(2);

        // Nada some: o título cancelado continua no banco, com quem, quando e por quê.
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(cancelado))!.Impedimento.Should().NotBeNull("horário cancelado não se cobra");
    }

    [FatoComBanco]
    public async Task Remarcar_muda_o_vencimento_da_mesma_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, Hoje.AddDays(1), 9);
        var novoDia = Hoje.AddDays(5);
        var r = await a.Servico<IServicoDaAgenda>().RemarcarAsync(id, novoDia, new TimeOnly(14, 0), false);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var t = (await TitulosAsync(a, id)).Should().ContainSingle().Subject;
        t.Parcelas.Single().Vencimento.Should().Be(novoDia);
        t.Descricao.Should().Contain(novoDia.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
    }

    [FatoComBanco]
    public async Task Pacote_que_cobre_nao_gera_conta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

        var id = await MarcarAsync(c, Hoje.AddDays(6), 11);
        (await TitulosAsync(a, id)).Should().BeEmpty("a sessão sai do pacote; nada a receber do atendimento");
    }
}
