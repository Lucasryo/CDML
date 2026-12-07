using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v104 (dono, 02/12/2026: "hoje 11 particulares e só 8 contas vencendo"), sobre um PostgreSQL de verdade e dados fictícios. Hoje é
/// quinta, 12/11/2026. O particular marcado antes de o preço existir, ou sem tipo, ganha a conta prevista quando o preço passa a
/// existir: na confirmação, na Recepção do dia, ao abrir o Receber, na troca de tipo e na passada diária. Uma conta só (a chave do
/// balcão); a cancelada à mão não volta; passado, cancelado e falta ficam como estão.
/// </summary>
public class ContaQueFaltouNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Consulta, Guid Retorno);

    /// <summary>Dois tipos de atendimento, a categoria do balcão e NENHUM preço: tudo o que se marca nasce sem conta.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dra. Exemplo Faltou", "CRM", "654377", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar, .. DaRecepcao]);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var consulta = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta fictícia", TipoDeAgendamento.Consulta, 30, null, null, null));
        var retorno = await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Retorno fictício", TipoDeAgendamento.Consulta, 30, null, null, null));
        consulta.Sucesso.Should().BeTrue(consulta.Mensagem);
        retorno.Sucesso.Should().BeTrue(retorno.Mensagem);
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Faltou", null, new DateOnly(1982, 5, 3),
            RecepcaoNoBancoTests.Cpf("518237481"), SexoDoPaciente.Feminino, "(11) 90000-0081", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        return new Cenario(a, prof, paciente, consulta.Valor, retorno.Valor);
    }

    /// <summary>Marca na véspera (o relógio do teste não tem hora do dia); <paramref name="tipo"/> nulo é o importado sem tipo.</summary>
    private static async Task<Guid> MarcarAsync(Cenario c, DateOnly dia, int hora, Guid? tipo)
    {
        c.A.Relogio.Hoje = Hoje.AddDays(-1);
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0),
            TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: tipo));
        c.A.Relogio.Hoje = Hoje;
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    /// <summary>O preço do tipo passa a existir (a gestora cadastra depois da marcação).</summary>
    private static async Task PrecoAsync(Cenario c, Guid tipo, decimal valor)
    {
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var r = await c.A.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(
            new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta fictícia", valor, new DateOnly(2026, 1, 1), TipoDeAtendimentoId: tipo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        c.A.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
    }

    private static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid agendamento)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamento);
        return a.Banco().Set<Titulo>().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave).ToListAsync();
    }

    private static Task<int> TrilhasDepoisAsync(AmbienteComBanco a, Guid titulo) =>
        a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "titulo.lancado" && r.EntidadeId == titulo && r.Motivo == ContaDoAgendamento.MotivoDaContaDepois);

    [FatoComBanco]
    public async Task Marcado_antes_do_preco_a_confirmacao_lanca_a_conta_uma_vez_com_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, Hoje.AddDays(4), 9, c.Consulta);
        (await ContasAsync(a, ag)).Should().BeEmpty("marcado sem preço: não nasce conta");

        // Prova negativa: confirmar SEM preço não inventa conta.
        var agenda = a.Servico<IServicoDaAgenda>();
        var outro = await MarcarAsync(c, Hoje.AddDays(4), 10, c.Retorno);
        (await agenda.ConfirmarAsync(outro)).Sucesso.Should().BeTrue();
        (await ContasAsync(a, outro)).Should().BeEmpty("o retorno continua sem preço");

        await PrecoAsync(c, c.Consulta, 230m);
        (await agenda.ConfirmarAsync(ag)).Sucesso.Should().BeTrue();
        var conta = (await ContasAsync(a, ag)).Should().ContainSingle().Subject;
        conta.Parcelas.Single().Valor.Should().Be(230m);
        conta.Parcelas.Single().Vencimento.Should().Be(Hoje.AddDays(4), "vence no dia do atendimento");
        (await TrilhasDepoisAsync(a, conta.Id)).Should().Be(1, "a trilha diz: lançada depois, o preço não existia na marcação");

        // Remarcar e abrir o Receber depois: a mesma conta, nunca uma segunda.
        (await agenda.RemarcarAsync(ag, Hoje.AddDays(5), new TimeOnly(9, 0), false)).Sucesso.Should().BeTrue();
        await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag);
        (await ContasAsync(a, ag)).Should().ContainSingle().Which.Parcelas.Single().Vencimento.Should().Be(Hoje.AddDays(5));
    }

    [FatoComBanco]
    public async Task Recepcao_do_dia_lanca_so_o_de_hoje_ativo_e_nao_repete()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var deHoje = await MarcarAsync(c, Hoje, 9, c.Consulta);
        var cancelado = await MarcarAsync(c, Hoje, 10, c.Consulta);
        var deAmanha = await MarcarAsync(c, Hoje.AddDays(1), 9, c.Consulta);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente desmarcou")).Sucesso.Should().BeTrue();
        var consultas = a.Servico<IConsultasDaRecepcao>();
        (await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == deHoje).SemValor.Should().BeTrue("sem preço ainda: a linha é 'sem valor'");

        await PrecoAsync(c, c.Consulta, 200m);
        // Prova negativa: quem só vê a recepção lê a fila de hoje e nenhuma conta nasce (lançar é de quem recebe no balcão).
        a.Usuario.Entrar("Pessoa que só vê", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == deHoje).SemConta.Should().BeTrue();
        (await ContasAsync(a, deHoje)).Should().BeEmpty("só Ver não lança título nem assina trilha");
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var fila = await consultas.FilaAsync(Hoje);
        fila.Itens.Single(x => x.AgendamentoId == deHoje).Should().Match<AgendamentoNaTela>(x => x.ValorAReceber == 200m && !x.SemValor && !x.SemConta);
        (await ContasAsync(a, deHoje)).Should().ContainSingle();
        (await ContasAsync(a, cancelado)).Should().BeEmpty("cancelado não ganha conta");
        (await ContasAsync(a, deAmanha)).Should().BeEmpty("a Recepção do dia só lança o dia de hoje (o futuro é da passada)");

        (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje.AddDays(1))).Itens.Should().ContainSingle();
        (await ContasAsync(a, deAmanha)).Should().BeEmpty("abrir outro dia não lança nada");
        await consultas.FilaAsync(Hoje);
        (await a.Banco().Set<Titulo>().CountAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(deHoje))).Should().Be(1, "reler não duplica");
    }

    [FatoComBanco]
    public async Task Pago_pelo_financeiro_a_linha_do_dia_diz_pago_e_nao_oferece_receber()
    {
        // Q6 (Qualidade, v116): o particular quitado no financeiro (baixa da conta, sem recebimento do balcão) seguia "A receber".
        var c = await CenarioAsync();
        await using var a = c.A;
        await PrecoAsync(c, c.Consulta, 250m);
        var ag = await MarcarAsync(c, Hoje, 11, c.Consulta);
        var consultas = a.Servico<IConsultasDaRecepcao>();
        (await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == ag).Should().Match<AgendamentoNaTela>(x => !x.Pago && x.ValorAReceber == 250m);

        var parcela = (await ContasAsync(a, ag)).Should().ContainSingle().Subject.Parcelas.Single();
        var conta = await a.Banco().Set<ContaFinanceira>().Where(x => x.Nome == "Banco · conta movimento").Select(x => x.Id).SingleAsync();
        a.Usuario.Entrar("Camila Financeiro Fictícia", UsuarioFalso.TodasAsPermissoes);
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela.Id, conta, Hoje, 250m))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

        var linha = (await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == ag);
        (linha.Pago, linha.ValorAReceber, linha.RecebimentoId).Should().Be((true, (decimal?)null, (Guid?)null), "quitada no financeiro: Pago, sem Receber nem Desfazer do balcão");
        RotulosDaRecepcao.Pagamento(linha)!.Value.Texto.Should().Be("Pago");
        RotulosDaRecepcao.ACobrar(linha).Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Cancelar_o_horario_ja_pago_deixa_todo_o_recebido_para_devolver_e_o_estorno_baixa()
    {
        // Q5 (Qualidade, v116): o horário pago cancelado ficava "— Cancelado", sem nada a devolver, e o recebido seguia como entrada.
        var c = await CenarioAsync();
        await using var a = c.A;
        await PrecoAsync(c, c.Consulta, 120m);
        var pago = await MarcarAsync(c, Hoje, 9, c.Consulta);
        var outro = await MarcarAsync(c, Hoje, 10, c.Consulta);
        var balcao = a.Servico<IServicoDoBalcao>();
        var recebido = await balcao.ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 120m)], false, Guid.NewGuid()));
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        var consultas = a.Servico<IConsultasDaRecepcao>();
        var antes = (await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == pago);
        antes.ValorRecebido.Should().Be(120m);
        RotulosDaRecepcao.AvisoDoCancelarPago(antes, podeEstornar: false).Should().StartWith("Já recebido R$").And.Contain("120,00 (dinheiro): devolva ao paciente (ou peça a devolução).");
        RotulosDaRecepcao.AvisoDoCancelarPago((await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == outro), false).Should().BeNull("nada recebido, nada a avisar");

        (await a.Servico<IServicoDaAgenda>().CancelarAsync(pago, "Paciente desmarcou")).Sucesso.Should().BeTrue();
        var conta = (await ContasAsync(a, pago)).Should().ContainSingle().Subject;
        (conta.CanceladoEm, conta.ADevolver).Should().Be(((DateTimeOffset?)null, (decimal?)120m), "a conta paga fica, com todo o recebido a devolver");
        var linha = (await consultas.FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == pago);
        linha.ADevolver.Should().Be(120m);
        RotulosDaRecepcao.Pagamento(linha)!.Value.Texto.Should().StartWith("Devolver R$").And.EndWith("120,00");
        (await a.Servico<IDevolucoesPendentes>().ListarAsync()).Should().ContainSingle(d => d.TituloId == conta.Id && d.Valor == 120m, "Entradas e saídas avisa");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "titulo.a-devolver" && r.EntidadeId == conta.Id)).Should().Be(1);

        // O financeiro devolve pelo recibo: a pendência baixa (nada fica em dobro).
        a.Usuario.Entrar("Camila Financeiro Fictícia", UsuarioFalso.TodasAsPermissoes);
        var estorno = await balcao.EstornarAsync(recebido.Valor!.RecebimentoId, "Horário cancelado: devolvido em dinheiro");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        (await a.Servico<IDevolucoesPendentes>().ListarAsync()).Should().NotContain(d => d.TituloId == conta.Id, "devolvido pelo recibo");
    }

    /// <summary>v117 (Qualidade, revisão de fa2be387): desfeito o cancelamento do horário pago, o paciente vai ser atendido: nada a devolver.</summary>
    [FatoComBanco]
    public async Task Desfazer_o_cancelamento_do_horario_pago_tira_a_pendencia_de_devolver()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await PrecoAsync(c, c.Consulta, 120m);
        var pago = await MarcarAsync(c, Hoje.AddDays(1), 9, c.Consulta);   // amanhã: o desfazer exige horário que ainda não passou
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(pago, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 120m)], false, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(pago, "Paciente desmarcou")).Sucesso.Should().BeTrue();
        (await ContasAsync(a, pago)).Single().ADevolver.Should().Be(120m);

        a.Usuario.Entrar("Gerente Exemplo", [.. UsuarioFalso.TodasAsPermissoes, .. CorrecoesDoGerenteNaLinha.Permissoes], Guid.NewGuid());
        var r = await a.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerCancelamento, pago, "Cancelado por engano (fictício)"));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var conta = (await ContasAsync(a, pago)).Single();
        (conta.ADevolver ?? 0m).Should().Be(0m);
        (await a.Servico<IDevolucoesPendentes>().ListarAsync()).Should().NotContain(d => d.TituloId == conta.Id, "o paciente volta a ter horário: nada a devolver");
    }

    [FatoComBanco]
    public async Task Passada_diaria_lanca_hoje_e_futuros_nunca_o_passado_nem_a_conta_cancelada_a_mao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var deHoje = await MarcarAsync(c, Hoje, 9, c.Consulta);
        var futuro = await MarcarAsync(c, Hoje.AddDays(20), 9, c.Consulta);
        var faltou = await MarcarAsync(c, Hoje.AddDays(1), 9, c.Consulta);
        var cancelada = await MarcarAsync(c, Hoje.AddDays(5), 9, c.Consulta);
        // O passado: um agendamento de ontem, ainda "Agendado" (ninguém deu baixa), entra direto no banco.
        var ontem = Agendamento.Marcar(c.Paciente, c.Profissional, Hoje.AddDays(-1), new TimeOnly(9, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null,
            new Autor(null, "Importação fictícia"), DateTimeOffset.UnixEpoch, c.Consulta);
        var banco = a.Banco();
        banco.Add(ontem);
        await banco.SaveChangesAsync();
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(faltou)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = Hoje;

        // A conta cancelada à mão (a gestora decidiu não cobrar) guarda a chave: a passada não a refaz.
        await PrecoAsync(c, c.Consulta, 210m);
        (await a.Servico<IServicoDaAgenda>().ConfirmarAsync(cancelada)).Sucesso.Should().BeTrue();
        var aCancelar = (await ContasAsync(a, cancelada)).Single();
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(aCancelar.Id, "Cortesia combinada com a direção")).Sucesso.Should().BeTrue();

        var passada = a.Servico<IContaQueFaltou>();
        a.Usuario.Entrar("Pessoa sem o balcão", [PermissoesDaRecepcao.Ver]);
        (await passada.LancarDeHojeEmDianteAsync()).Sucesso.Should().BeFalse("sem receber no balcão, a passada não lança (a tarefa roda com essa permissão)");
        (await ContasAsync(a, deHoje)).Should().BeEmpty();
        a.Usuario.Entrar("Sistema (contas que faltavam)", [PermissoesDaRecepcao.ReceberNoBalcao]);
        var r = await passada.LancarDeHojeEmDianteAsync();
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Be(2, "hoje e o futuro");
        (await ContasAsync(a, deHoje)).Should().ContainSingle().Which.Parcelas.Single().Valor.Should().Be(210m);
        (await ContasAsync(a, futuro)).Should().ContainSingle();
        (await ContasAsync(a, ontem.Id)).Should().BeEmpty("o passado não se toca");
        (await ContasAsync(a, faltou)).Should().BeEmpty("falta não ganha conta");
        (await ContasAsync(a, cancelada)).Should().ContainSingle().Which.CanceladoEm.Should().NotBeNull("a cancelada à mão fica cancelada, sem outra");

        (await passada.LancarDeHojeEmDianteAsync()).Valor.Should().Be(0, "rodar de novo não lança nada");
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        var remarcada = await a.Servico<IServicoDaAgenda>().RemarcarAsync(cancelada, Hoje.AddDays(6), new TimeOnly(9, 0), false);
        remarcada.Sucesso.Should().BeTrue("remarcar com a conta cancelada à mão não esbarra na chave: " + remarcada.Mensagem);
        (await ContasAsync(a, cancelada)).Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task Sem_tipo_a_linha_pede_o_tipo_e_ao_escolher_a_conta_nasce_com_o_preco()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await PrecoAsync(c, c.Consulta, 190m);
        var importado = await MarcarAsync(c, Hoje, 11, null);
        var linha = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == importado);
        linha.Should().Match<AgendamentoNaTela>(x => x.SemTipo && x.SemValor && x.ValorAReceber == null, "sem tipo e sem preço geral: nada de onde tirar o valor");
        (await ContasAsync(a, importado)).Should().BeEmpty();

        var troca = await a.Servico<IServicoDaTrocaDeAtendimento>().TrocarAsync(importado, c.Consulta);
        troca.Sucesso.Should().BeTrue(troca.Mensagem);
        (await ContasAsync(a, importado)).Should().ContainSingle().Which.Parcelas.Single().Valor.Should().Be(190m, "escolhido o tipo, a conta nasce com o preço dele");
        (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == importado)
            .Should().Match<AgendamentoNaTela>(x => !x.SemTipo && !x.SemValor && x.ValorAReceber == 190m);
    }

    [FatoComBanco]
    public async Task Chegada_e_Receber_lancam_o_que_faltou_mas_pago_no_balcao_nao_ganha_outra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var naChegada = await MarcarAsync(c, Hoje, 9, c.Consulta);
        var noReceber = await MarcarAsync(c, Hoje, 10, c.Consulta);
        await PrecoAsync(c, c.Consulta, 175m);

        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(naChegada, new ConferenciaDaChegada("(11) 90000-0081", null, null)))
            .Sucesso.Should().BeTrue();
        var daChegada = (await ContasAsync(a, naChegada)).Should().ContainSingle().Subject;
        (await TrilhasDepoisAsync(a, daChegada.Id)).Should().Be(1);

        var cobranca = await a.Servico<IServicoDoBalcao>().CobrancaAsync(noReceber);
        cobranca!.EmAberto.Should().Be(175m, "abrir o Receber já lançou a conta e cobra por ela");
        (await ContasAsync(a, noReceber)).Should().ContainSingle();
    }
}
