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
/// A conferência antes de fechar (issue #10) num PostgreSQL de verdade, dados fictícios: uma regra de valor fixo maior do que a
/// consulta paga (R$ 150,00 sobre R$ 100,00) é bloqueio. A tela não deixa fechar e o servidor recusa com a mesma frase,
/// também no lote. Com a regra certa, a conferência sai limpa e o fechamento passa.
/// </summary>
public class ConferenciaDoRepasseNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Repasse_maior_que_o_que_entrou_bloqueia_na_conferencia_no_fechamento_e_no_lote()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var gaveta = await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Conferência", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Conferência", "CRM", "654399", "SP", "225125", "Clínica geral", quemRecebe))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta", 100m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Conferência", null, new DateOnly(1982, 4, 9),
            RecepcaoNoBancoTests.Cpf("518237471"), SexoDoPaciente.Masculino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

        var repasses = a.Servico<IServicoDeRepasses>();
        var errada = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, null, TipoDeRepasse.ValorFixo, 150m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        errada.Sucesso.Should().BeTrue(errada.Mensagem);

        a.Relogio.Hoje = Hoje.AddDays(-1);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var agendamento = marcado.Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje;
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(agendamento, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(agendamento)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(gaveta, 100m)).Sucesso.Should().BeTrue();
        var recebido = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(agendamento, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 100m)], false, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);

        // O mês não terminou: a conferência já diz, como bloqueio, a frase do motor.
        var cedo = (await repasses.ConferirFechamentoAsync(prof, 2026, 11))!;
        cedo.PodeFechar.Should().BeFalse();
        cedo.Bloqueios.Should().Contain(i => i.Assunto == AssuntoDaConferencia.Periodo);

        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var conferencia = (await repasses.ConferirFechamentoAsync(prof, 2026, 11))!;
        conferencia.PodeFechar.Should().BeFalse();
        conferencia.Titulo.Should().Be("Não dá para fechar ainda");
        conferencia.Total.Should().Be(150m);
        conferencia.Base.Should().Be(100m);
        conferencia.Atendimentos.Should().Be(1);
        conferencia.VencimentoSugerido.Should().Be(new DateOnly(2026, 12, 10));
        var bloqueio = conferencia.Bloqueios.Should().ContainSingle().Which;
        bloqueio.Assunto.Should().Be(AssuntoDaConferencia.AcimaDaBase);

        // O servidor confere de novo: a mesma frase volta como recusa, nada gravado.
        var recusa = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, new DateOnly(2026, 12, 10)));
        recusa.Sucesso.Should().BeFalse();
        recusa.Mensagem.Should().Contain(bloqueio.Frase);
        (await repasses.CalcularPreviaAsync(prof, 2026, 11))!.Fechamento.Should().BeNull("a recusa não grava nada");

        // No lote: fica de fora, com o motivo e a frase.
        var lote = await repasses.PreverLoteAsync(2026, 11);
        lote.Prontos.Should().NotContain(p => p.ProfissionalId == prof);
        lote.DeFora.Should().ContainSingle(f => f.ProfissionalId == prof).Which.Should()
            .Match<RepasseForaDoLote>(f => f.Motivo == MotivoDeFicarForaDoLote.Conferencia && f.Frase == bloqueio.Frase);

        // Com a regra certa (40%), a conferência sai limpa e fecha.
        (await repasses.EncerrarRegraAsync(errada.Valor, new DateOnly(2026, 10, 31))).Sucesso.Should().BeTrue();
        (await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, null, TipoDeRepasse.Percentual, 40m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 11, 1), OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        var limpa = (await repasses.ConferirFechamentoAsync(prof, 2026, 11))!;
        limpa.PodeFechar.Should().BeTrue(string.Join(" | ", limpa.Itens.Select(i => i.Frase)));
        limpa.Total.Should().Be(40m);
        (await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(prof, 2026, 11, limpa.VencimentoSugerido))).Sucesso.Should().BeTrue();
        (await repasses.ConferirFechamentoAsync(prof, 2026, 11))!.PodeFechar.Should().BeFalse("o mês fechado não fecha de novo");
    }
}
