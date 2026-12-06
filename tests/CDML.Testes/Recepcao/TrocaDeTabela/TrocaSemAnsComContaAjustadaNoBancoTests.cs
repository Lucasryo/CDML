using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v113.3 (revisão da Qualidade): o caso real da cliente. A conta do particular teve o valor AJUSTADO À MÃO antes da troca (R$ 350 da
/// tabela baixados para R$ 300 no "Ajustar valor") e a forma certa era a assistência sem ANS, cuja tabela diz R$ 300. Atendido, com e
/// sem recebimento: a conta continua uma só, em R$ 300, sem ajuste novo, e o recebimento e o caixa não mudam. O terceiro teste fixa o
/// que a regra da v100 faz quando o preço da tabela nova é OUTRO: a conta vai ao preço da tabela (o valor ajustado não segura).
/// O mesmo cenário do arquivo ao lado, com o particular a R$ 350 e a "assistência igual" a R$ 300.
/// </summary>
public class TrocaSemAnsComContaAjustadaNoBancoTests
{
    private static readonly DateOnly Marcacao = new(2026, 11, 12);
    private static readonly DateOnly Dia = new(2026, 11, 18);
    private const string Motivo = "Marcado na forma errada no balcão";
    private const string Acao = "recepcao.convenio-trocado-pelo-gerente";

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Cartao, Guid Assistencia, Guid SemTabela, Guid Igual);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Marcacao);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Tabela", "CRM", "654391", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDoFaturamento.Configurar]);
        var categoria = await a.CategoriaAsync("1.01");
        var convenios = a.Servico<IServicoDeConvenios>();
        async Task<Guid> SemAnsAsync(string nome)
        {
            var r = await convenios.CriarComCadastroAsync(nome, null, new DadosDoConvenioDeFaturamento(Guid.Empty, "", categoria, EhOperadoraAns: false));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var cartao = await SemAnsAsync("Cartão Fictício Mais");
        var assistencia = await SemAnsAsync("Assistência Fictícia Sul");
        var semTabela = await SemAnsAsync("Cartão Fictício Sem Tabela");
        var igual = await SemAnsAsync("Assistência Fictícia Igual");
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        var de = new DateOnly(2026, 1, 1);
        foreach (var p in new[]
                 {
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 350m, de),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (cartão)", 173m, de, null, null, cartao),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (assistência)", 320m, de, null, null, assistencia),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (assistência igual)", 300m, de, null, null, igual),
                 })
        {
            (await tabela.IncluirPrecoAsync(p)).Sucesso.Should().BeTrue();
        }

        (await tabela.DefinirContasAsync(banco, banco, categoria)).Sucesso.Should().BeTrue();
        Recepcao(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Tabela", null, new DateOnly(1981, 4, 7),
            RecepcaoNoBancoTests.Cpf("518237481"), SexoDoPaciente.Feminino, "(11) 90000-0081", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente, cartao, assistencia, semTabela, igual);
    }

    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Gerente(AmbienteComBanco a) => a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.TrocarFormaDoAtendimento], Guid.NewGuid());

    /// <summary>
    /// Marcado na quinta, 12/11, para a quarta, 18/11, e já com a chegada registrada no dia. <paramref name="pagar"/>: recebido no
    /// balcão. <paramref name="fase"/>: para na chegada, ou segue para "em atendimento" (o médico iniciou) ou "atendido".
    /// </summary>
    private static async Task<Guid> ChegouAsync(Cenario c, Guid? convenio, decimal? pagar = null, SituacaoDoAgendamento fase = SituacaoDoAgendamento.Chegou)
    {
        Recepcao(c.A);
        c.A.Relogio.Hoje = Marcacao;
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var id = r.Valor!.AgendamentoId;
        c.A.Relogio.Hoje = Dia;
        var atendimento = c.A.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0081", null, null))).Sucesso.Should().BeTrue();
        if (pagar is { } valor)
        {
            var balcao = c.A.Servico<IServicoDoBalcao>();
            (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
            var pago = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, valor)], false, Guid.NewGuid()));
            pago.Sucesso.Should().BeTrue(pago.Mensagem);
        }

        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. DaRecepcao]);
        if (fase is SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido)
        {
            var iniciado = await atendimento.IniciarAtendimentoAsync(id);
            iniciado.Sucesso.Should().BeTrue(iniciado.Mensagem);
        }

        if (fase == SituacaoDoAgendamento.Atendido)
        {
            var atendido = await atendimento.MarcarAtendidoAsync(id);
            atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        }

        (await LerAsync(c.A, id)).Situacao.Should().Be(fase);
        Gerente(c.A);
        return id;
    }

    private static Task<Resultado<string>> TrocarAsync(Cenario c, Guid id, Guid? convenio) =>
        c.A.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, id, Motivo, convenio));

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == id);

    /// <summary>As contas vivas do atendimento (a chave do balcão): tem de ser uma só, ou nenhuma.</summary>
    private static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static Task<List<RegistroDeAuditoria>> TrilhaAsync(AmbienteComBanco a) =>
        a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == Acao).ToListAsync();

    private static string Moeda(decimal v) => Dinheiro.Formatar(v);

    private static Task<int> RecebimentosAsync(AmbienteComBanco a, Guid id) =>
        a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().CountAsync(x => x.AgendamentoId == id && x.EstornadoEm == null);

    private static Task<int> MovimentosAsync(AmbienteComBanco a) => a.Banco().Set<Movimento>().AsNoTracking().CountAsync();

    /// <summary>Chegou a R$ 350, a gestão ajusta a conta para R$ 300, a recepção recebe (ou não) os R$ 300 e o médico atende.</summary>
    private static async Task<Guid> AtendidoComAContaAjustadaAsync(Cenario c, bool pago)
    {
        var id = await ChegouAsync(c, null);
        (await ContasAsync(c.A, id)).Single().ValorTotal.Should().Be(350m);
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. DaRecepcao, PermissoesDaRecepcao.AjustarValorDoAtendimento]);
        var ajuste = await c.A.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(id, 300m, MotivoDoAjusteDeValor.Desconto, "Combinado com a paciente");
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);
        (await ContasAsync(c.A, id)).Single().ValorTotal.Should().Be(300m);
        if (pago)
        {
            Recepcao(c.A);
            var balcao = c.A.Servico<IServicoDoBalcao>();
            (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
            var recebido = await balcao.ReceberAsync(new PagamentoNoBalcao(id, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 300m)], false, Guid.NewGuid()));
            recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        }

        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. DaRecepcao]);
        var atendimento = c.A.Servico<IServicoDoAtendimento>();
        var iniciado = await atendimento.IniciarAtendimentoAsync(id);
        iniciado.Sucesso.Should().BeTrue(iniciado.Mensagem);
        var atendido = await atendimento.MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        (await LerAsync(c.A, id)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        Gerente(c.A);
        return id;
    }

    [FatoComBanco]
    public async Task Conta_ajustada_para_300_e_paga_passa_para_a_assistencia_de_300_e_nada_muda_no_dinheiro()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendidoComAContaAjustadaAsync(c, pago: true);
        var (movimentos, ajustes) = (await MovimentosAsync(a), await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync());

        var r = await TrocarAsync(c, id, c.Igual);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await LerAsync(a, id);
        (depois.Situacao, depois.ConvenioId, depois.TabelaDoConvenioId, depois.Guia).Should().Be((SituacaoDoAgendamento.Atendido, (Guid?)null, (Guid?)c.Igual, GuiaDoAtendimento.NaoSeAplica));
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado), conta.Parcelas.Sum(p => p.Saldo)).Should().Be((300m, 300m, 0m));
        (await RecebimentosAsync(a, id)).Should().Be(1, "o recebimento não muda");
        (await MovimentosAsync(a)).Should().Be(movimentos, "nenhum lançamento no caixa nasce nem some");
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync()).Should().Be(ajustes, "preço igual ao valor da conta: nenhum ajuste novo");
        r.Valor.Should().Contain("Passou para a tabela de Assistência Fictícia Igual").And.Contain("nada a acertar").And.NotContain("devolver").And.NotContain("falta receber");
        (await TrilhaAsync(a)).Should().ContainSingle().Which.Motivo.Should().Be(Motivo);
    }

    [FatoComBanco]
    public async Task Conta_ajustada_para_300_e_ainda_nao_paga_passa_para_a_assistencia_de_300_e_continua_em_300()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendidoComAContaAjustadaAsync(c, pago: false);
        var (movimentos, ajustes) = (await MovimentosAsync(a), await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync());

        var r = await TrocarAsync(c, id, c.Igual);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Igual);
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado), conta.Parcelas.Sum(p => p.Saldo)).Should().Be((300m, 0m, 300m));
        (await MovimentosAsync(a)).Should().Be(movimentos);
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync()).Should().Be(ajustes);
        r.Valor.Should().Contain($"continua em {Moeda(300m)}");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(300m, "o balcão cobra os R$ 300");
    }

    /// <summary>Fixa o comportamento de hoje (regra da v100), para a v114 decidir: com outro preço, a tabela nova manda sobre o valor ajustado.</summary>
    [FatoComBanco]
    public async Task Conta_ajustada_e_paga_que_passa_para_uma_tabela_de_outro_preco_segue_a_tabela_e_diz_a_diferenca()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendidoComAContaAjustadaAsync(c, pago: true);
        var movimentos = await MovimentosAsync(a);

        var r = await TrocarAsync(c, id, c.Assistencia);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var conta = (await ContasAsync(a, id)).Should().ContainSingle().Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado), conta.Parcelas.Sum(p => p.Saldo)).Should().Be((320m, 300m, 20m));
        (await RecebimentosAsync(a, id)).Should().Be(1);
        (await MovimentosAsync(a)).Should().Be(movimentos);
        r.Valor.Should().Contain($"falta receber {Moeda(20m)}");
    }
}
