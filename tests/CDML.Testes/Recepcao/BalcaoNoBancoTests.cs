using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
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
/// O pagamento no balcão sobre o motor e um PostgreSQL de verdade (dados fictícios). Hoje é quinta, 12/11/2026, 10h. A
/// recepcionista entra só com as permissões de partida da recepção (agora com receber e abrir/fechar o próprio caixa); o
/// desconto e o valor fora da tabela são do gerente; a conferência e o estorno, do financeiro.
/// </summary>
public class BalcaoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    internal static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    private static readonly Guid JoanaId = Guid.NewGuid();
    private static readonly Guid MariaId = Guid.NewGuid();

    internal sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Gaveta, Guid Banco, Guid Agendamento);

    private static void Joana(AmbienteComBanco a, params string[] mais) => a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, .. mais], JoanaId);

    internal static async Task<Guid> AtendimentoAsync(AmbienteComBanco a, Guid profissional, Guid paciente, int hora, Guid? convenio = null, TipoDeAgendamento tipo = TipoDeAgendamento.Consulta)
    {
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, Hoje, new TimeOnly(hora, 0), tipo, convenio));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0001", null, null))).Sucesso.Should().BeTrue();
        return marcado.Valor.AgendamentoId;
    }

    /// <param name="comGaveta">Sem ela, o primeiro Abrir o caixa cria a "Caixa da recepção".</param>
    /// <param name="primeiroUso">Nada além do profissional, do preço e do paciente: sem plano de contas, sem conta e sem a configuração do balcão.</param>
    internal static async Task<Cenario> CenarioAsync(bool comGaveta = true, bool primeiroUso = false)
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        if (!primeiroUso) await a.PlanoInicialAsync();
        var gaveta = comGaveta && !primeiroUso ? await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m) : Guid.Empty;
        var banco = primeiroUso ? Guid.Empty : await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Balcão", "CRM", "654322", "SP", "225125", "Clínica geral"))).Valor;

        // O financeiro (gestor) cadastra a tabela do particular e as contas do balcão.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, prof, "Consulta em consultório", 350m, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        if (!primeiroUso) (await tabela.DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();

        Joana(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Balcão", null, new DateOnly(1980, 3, 14),
            RecepcaoNoBancoTests.Cpf("518237460"), SexoDoPaciente.Feminino, "(11) 90000-0001", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var agendamento = await AtendimentoAsync(a, prof, paciente, 11);
        return new Cenario(a, prof, paciente, gaveta, banco, agendamento);
    }

    internal static PagamentoNoBalcao Pagamento(Guid agendamento, params ParteInformada[] formas) =>
        new(agendamento, null, 0m, null, formas, PixConferido: true, Guid.NewGuid());

    /// <summary>
    /// Caixa simples (dono, 26/11/2026): sem caixa para abrir, o "Pago agora" nunca mais cai no caixa de outro dia nem é impedido. A
    /// sessão interna de ontem que ficou aberta fecha sozinha (sem contagem, com trilha), e rodar de novo não fecha nada a mais.
    /// </summary>
    [FatoComBanco]
    public async Task Sem_caixa_para_abrir_a_cobranca_nao_impede_e_o_dia_anterior_fecha_sozinho_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var ontem = await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(null, 0m);
        ontem.Sucesso.Should().BeTrue("compatibilidade: devolve a sessão interna do dia, criada sozinha");
        a.Relogio.Hoje = Hoje;

        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(marcado.Valor!.AgendamentoId))!;
        (cobranca.Impedimento, cobranca.CaixaDeOutroDia).Should().Be((null, (DateOnly?)null));

        (await a.Servico<IFechamentoAutomatico>().FecharDiasAnterioresAsync()).Should().Be(1);
        (await a.Servico<IFechamentoAutomatico>().FecharDiasAnterioresAsync()).Should().Be(0, "idempotente");
        var banco = a.Banco();
        var sessao = await banco.Set<SessaoDeCaixa>().SingleAsync();
        (sessao.Aberta, sessao.DoDia, sessao.ContadoNoFechamento, sessao.SaldoEsperadoNoFechamento, sessao.JustificativaNoFechamento)
            .Should().Be((false, true, 100m, 100m, SessaoDeCaixa.JustificativaDoFechamentoAutomatico), "o saldo da gaveta; sem contagem, sem diferença");
        sessao.Id.Should().Be(ontem.Valor);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == CaixaDoDia.AcaoDoFechamentoAutomatico)).Should().Be(1);
        (await banco.Set<Movimento>().AnyAsync(m => m.Tipo == TipoDeMovimento.DiferencaDeCaixa)).Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Recebe_dividido_com_a_tabela_preenchida_num_salvamento_so_e_o_duplo_clique_nao_lanca_duas_vezes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();

        // Caixa simples (26/11/2026): nada de abrir caixa antes de receber.
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!;
        (cobranca.Impedimento, cobranca.ValorSugerido, cobranca.PodeDarDesconto, cobranca.PodeCobrarForaDaTabela).Should().Be((null, 350m, false, false),
            "o preço da profissional vence o geral; a recepção não dá desconto nem cobra fora da tabela");
        cobranca.Formas.Should().OnlyContain(f => f.Disponivel);

        (await balcao.ReceberAsync(new PagamentoNoBalcao(c.Agendamento, null, 35m, "Retorno", [new ParteInformada(FormaNoBalcao.Dinheiro, 315m)], false, Guid.NewGuid())))
            .Motivo.Should().Be(MotivoDaFalha.SemPermissao, "sem a permissão, desconto é recusado no serviço (a tela nem mostra o campo)");
        (await balcao.ReceberAsync(new PagamentoNoBalcao(c.Agendamento, 300m, 0m, "Combinado", [new ParteInformada(FormaNoBalcao.Dinheiro, 300m)], false, Guid.NewGuid())))
            .Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var pixSemConferir = await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)) with { PixConferido = false });
        (pixSemConferir.Sucesso, pixSemConferir.Campo).Should().Be((false, "pixConferido"));

        var pedido = Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 150m), new ParteInformada(FormaNoBalcao.Dinheiro, 200m, Entregue: 250m));
        var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(pedido);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var comprovante = r.Valor!;
        (comprovante.Total, comprovante.NumeroFormatado, comprovante.CpfMascarado, comprovante.RecebidoPor).Should().Be((350m, "2026-000001", "***.237.460-**", "Joana Recepção"));
        comprovante.Formas.Single(f => f.Forma == FormaNoBalcao.Dinheiro).Troco.Should().Be(50m);
        comprovante.TotalPorExtenso.Should().Be("trezentos e cinquenta reais");

        // Duplo clique: a mesma chave devolve o mesmo comprovante; nada se lança duas vezes.
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(pedido)).Valor!.RecebimentoId.Should().Be(comprovante.RecebimentoId);
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(pedido with { ChaveDeIdempotencia = Guid.NewGuid() })).Mensagem.Should().StartWith("Já recebido por Joana Recepção às ", "LQ5: a segunda sessão ouve quem recebeu e quando");

        var banco = a.Banco();
        (await banco.Set<RecebimentoNoBalcao>().CountAsync()).Should().Be(1);
        var titulo = await banco.Set<Titulo>().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(c.Agendamento));
        (titulo.Origem, titulo.ContraparteId, titulo.Parcelas.Single().Saldo).Should().Be((OrigemDoTitulo.Atendimento, c.Paciente, 0m));
        var movimentos = await banco.Set<Movimento>().Where(m => m.TituloId == titulo.Id).ToListAsync();
        movimentos.Should().HaveCount(2);
        movimentos.Single(m => m.ContaFinanceiraId == c.Gaveta).Should().Match<Movimento>(m => m.Valor == 200m && m.SessaoDeCaixaId != null, "o dinheiro entra na sessão interna do dia");
        movimentos.Single(m => m.ContaFinanceiraId == c.Banco).Valor.Should().Be(150m, "o PIX entra na conta que o financeiro definiu");
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "balcao.recebido").Select(x => x.UsuarioNome).SingleAsync()).Should().Be("Joana Recepção");

        // A recepção vê só os recebimentos dela de hoje; a outra recepcionista não vê nem abre o comprovante.
        (await a.Servico<IServicoDoBalcao>().TurnoAsync()).Recebimentos.Should().ContainSingle().Which.Formas.Should().Be("PIX + Dinheiro");
        a.Usuario.Entrar("Maria Recepção", DaRecepcao, MariaId);
        (await a.Servico<IServicoDoBalcao>().TurnoAsync()).Recebimentos.Should().BeEmpty();
        (await a.Servico<IServicoDoBalcao>().ComprovanteAsync(comprovante.RecebimentoId)).Should().BeNull("nunca o recebimento de outra pessoa");
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDoBalcao>().ComprovanteAsync(comprovante.RecebimentoId))!.Total.Should().Be(350m, "o financeiro abre qualquer comprovante");
    }

    /// <summary>
    /// Caixa simples (dono, 26/11/2026): "Lançar saída" (valor, forma, motivo e categoria) e o dia das entradas e saídas, com quem
    /// lançou. Os totais batem com os movimentos; o duplo clique não lança duas vezes; a virada do dia fecha sozinha.
    /// </summary>
    [FatoComBanco]
    public async Task Lancar_saida_e_o_dia_das_entradas_e_saidas_com_quem_lancou_e_os_totais_por_forma()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var pedido = Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 150m), new ParteInformada(FormaNoBalcao.Dinheiro, 200m));
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(pedido)).Sucesso.Should().BeTrue();

        var es = a.Servico<IServicoDasEntradasESaidas>();
        var categorias = await es.CategoriasDeSaidaAsync();
        categorias[0].Nome.Should().Be("Outras despesas", "a padrão vem primeiro");
        var outras = categorias[0].Id;
        (await es.LancarSaidaAsync(new SaidaInformada(0m, FormaNoBalcao.Dinheiro, "Troco", outras))).Campo.Should().Be("valor");
        (await es.LancarSaidaAsync(new SaidaInformada(10m, FormaNoBalcao.Dinheiro, " ", outras))).Campo.Should().Be("motivo");
        (await es.LancarSaidaAsync(new SaidaInformada(10m, FormaNoBalcao.Dinheiro, "Troco", (await a.Banco().Set<Categoria>().SingleAsync(x => x.Codigo == "1.01")).Id))).Campo.Should().Be("categoria", "receita não é saída");
        (await es.LancarSaidaAsync(new SaidaInformada(10m, (FormaNoBalcao)99, "Troco", outras))).Campo.Should().Be("forma");

        var chave = Guid.NewGuid();
        var saida = await es.LancarSaidaAsync(new SaidaInformada(30m, FormaNoBalcao.Dinheiro, "Compra de material de limpeza", outras, chave));
        saida.Sucesso.Should().BeTrue(saida.Mensagem);
        (await es.LancarSaidaAsync(new SaidaInformada(30m, FormaNoBalcao.Dinheiro, "Compra de material de limpeza", outras, chave))).Valor.Should().Be(saida.Valor, "duplo clique");
        a.Usuario.Entrar("Maria Recepção", DaRecepcao, MariaId);
        (await es.LancarSaidaAsync(new SaidaInformada(20m, FormaNoBalcao.Pix, "Devolução ao paciente", outras))).Sucesso.Should().BeTrue();

        var dia = await es.DiaAsync(new FiltroDoDia(Hoje));
        (dia.Entrou, dia.Saiu, dia.Saldo, dia.Fechado).Should().Be((350m, 50m, 300m, false));
        dia.PorForma.Should().HaveCount(4);
        dia.PorForma.Single(f => f.Forma == FormaNoBalcao.Dinheiro).Should().Be(new TotalPorForma(FormaNoBalcao.Dinheiro, 200m, 30m));
        dia.PorForma.Single(f => f.Forma == FormaNoBalcao.Pix).Should().Be(new TotalPorForma(FormaNoBalcao.Pix, 150m, 20m));
        dia.Lancamentos.Should().HaveCount(4);
        dia.Lancamentos.Single(l => l.LancadoPor == "Maria Recepção").Should().Match<LancamentoDoDia>(l => l.Tipo == TipoDoLancamentoDoDia.Saida && l.Valor == 20m && l.Categoria == "8.99 Outras despesas");
        dia.Lancamentos.Where(l => l.Tipo == TipoDoLancamentoDoDia.Entrada).Should().OnlyContain(l => l.Paciente == "Paciente Exemplo Balcão" && l.NumeroDoComprovante == "2026-000001");
        dia.QuemLancou.Should().Equal("Joana Recepção", "Maria Recepção");
        (await es.DiaAsync(new FiltroDoDia(Hoje, "Joana Recepção", FormaNoBalcao.Dinheiro))).Lancamentos.Select(l => (l.Tipo, l.Valor))
            .Should().BeEquivalentTo([(TipoDoLancamentoDoDia.Saida, 30m), (TipoDoLancamentoDoDia.Entrada, 200m)]);

        var banco = a.Banco();
        var mov = await banco.Set<Movimento>().SingleAsync(m => m.Id == saida.Valor);
        var sessao = await banco.Set<SessaoDeCaixa>().SingleAsync();
        (mov.Tipo, mov.Valor, mov.ContaFinanceiraId, mov.SessaoDeCaixaId, mov.RegistradoPorNome, mov.TituloId).Should()
            .Be((TipoDeMovimento.SaidaDoBalcao, -30m, c.Gaveta, (Guid?)sessao.Id, "Joana Recepção", (Guid?)null));
        (await banco.Set<Movimento>().CountAsync(m => m.Tipo == TipoDeMovimento.SaidaDoBalcao)).Should().Be(2);
        (await banco.Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "balcao.saida")).Should().Be(2);

        // A virada do dia: fecha sozinha, e o dia de ontem diz que fechou.
        a.Relogio.Hoje = Hoje.AddDays(1);
        (await a.Servico<IFechamentoAutomatico>().FecharDiasAnterioresAsync()).Should().Be(1);
        var ontem = await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(Hoje));
        (ontem.Fechado, ontem.FechadoEm is not null, ontem.Saldo).Should().Be((true, true, 300m));
        (await banco.Set<SessaoDeCaixa>().AsNoTracking().SingleAsync()).SaldoEsperadoNoFechamento.Should().Be(270m, "100 de saldo + 200 − 30");
    }

    [FatoComBanco]
    public async Task Particular_paga_ao_marcar_ou_na_chegada_nunca_em_dia_passado_e_a_fila_diz_se_pagou()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();

        // Marcado para hoje e ainda sem chegar: paga na chegada (dono, 19/11/2026, rodada v13).
        var antes = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await balcao.CobrancaAsync(antes))!.Should().Match<CobrancaNoBalcao>(x => x.Impedimento == null && x.Momento == MomentoDoPagamento.NaChegada);
        (await balcao.ReceberAsync(Pagamento(antes, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)))).Sucesso.Should().BeTrue();

        var fila = await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje);
        fila.Itens.Single(x => x.AgendamentoId == antes).Should().Match<AgendamentoNaTela>(x => x.Pago && !x.AReceber);
        fila.Itens.Single(x => x.AgendamentoId == c.Agendamento).Should().Match<AgendamentoNaTela>(x => !x.Pago && x.AReceber, "chegou e não pagou");
        // O momento na linha da recepção (v13): quem chegou paga na chegada; quem pagou não tem momento; ninguém pendente na saída.
        fila.Itens.Single(x => x.AgendamentoId == c.Agendamento).Momento(Hoje).Should().Be(MomentoDoPagamento.NaChegada);
        fila.Itens.Single(x => x.AgendamentoId == antes).Momento(Hoje).Should().BeNull();
        fila.Itens.Should().OnlyContain(x => !x.PendenteNaSaida);

        // Marcado para amanhã (sexta): paga ao marcar, no balcão de hoje.
        var futuro = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await balcao.CobrancaAsync(futuro))!.Should().Match<CobrancaNoBalcao>(x => x.Impedimento == null && x.Momento == MomentoDoPagamento.AoMarcar);
        (await balcao.ReceberAsync(Pagamento(futuro, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)))).Sucesso.Should().BeTrue("paga ao marcar");
        (await balcao.CobrancaAsync(futuro))!.Impedimento.Should().StartWith("Já recebido por ");

        // Cancelado não se recebe.
        var cancelado = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(16, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente desmarcou")).Sucesso.Should().BeTrue();
        (await balcao.CobrancaAsync(cancelado))!.Impedimento.Should().Contain("cancelado");
    }

    [FatoComBanco]
    public async Task O_estorno_e_pedido_pela_recepcao_e_feito_pelo_financeiro_e_o_dia_fecha_sozinho_sem_contagem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var recebido = (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m, Entregue: 400m)))).Valor!;

        // A recepção pede o estorno; ela não estorna.
        (await a.Servico<IServicoDoBalcao>().PedirEstornoAsync(recebido.RecebimentoId, " ")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDoBalcao>().PedirEstornoAsync(recebido.RecebimentoId, "Paciente pagou duas vezes")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().EstornarAsync(recebido.RecebimentoId, "x")).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Servico<IServicoDoBalcao>().TurnoAsync()).Recebimentos.Single().Situacao.Should().Be(SituacaoDoRecebimento.EstornoPedido);

        // O financeiro vê o pedido e estorna: o dinheiro sai da gaveta do turno (ainda aberta) e a conta volta a ficar em aberto.
        a.Usuario.EntrarComoGestor();
        var conferencia = await a.Servico<IServicoDoBalcao>().ConferenciaAsync();
        conferencia.Pedidos.Should().ContainSingle().Which.Should().Match<PedidoDeEstornoNoBalcao>(p => p.Motivo == "Paciente pagou duas vezes" && p.TemDinheiro);
        var estorno = await a.Servico<IServicoDoBalcao>().EstornarAsync(recebido.RecebimentoId, "Pagou duas vezes: devolvido em dinheiro");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        (await a.Servico<IServicoDoBalcao>().ConferenciaAsync()).Pedidos.Should().BeEmpty();

        // Recebe de novo (a conta está em aberto). Caixa simples (26/11/2026): não há fechamento cego; o dia fecha sozinho na virada.
        Joana(a);
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!;
        (cobranca.Impedimento, cobranca.EmAberto).Should().Be((null, 350m), "o estorno devolveu o saldo à conta do atendimento");
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 250m), new ParteInformada(FormaNoBalcao.CartaoDeCredito, 100m, Parcelas: 2, Autorizacao: "AB1234"))))
            .Sucesso.Should().BeTrue();

        a.Relogio.Hoje = Hoje.AddDays(1);
        (await a.Servico<IFechamentoAutomatico>().FecharDiasAnterioresAsync()).Should().Be(1);
        var banco = a.Banco();
        var sessao = await banco.Set<SessaoDeCaixa>().SingleAsync();
        (sessao.Aberta, sessao.SaldoEsperadoNoFechamento, sessao.ContadoNoFechamento).Should().Be((false, 350m, 350m),
            "na gaveta: 100 de saldo + 350 − 350 estornado + 250; sem contagem");
        (await banco.Set<Movimento>().AnyAsync(m => m.Tipo == TipoDeMovimento.DiferencaDeCaixa)).Should().BeFalse("sem contagem não há diferença");
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDoBalcao>().ConferenciaAsync()).Fechamentos.Should().BeEmpty("o fechamento automático não pede conferência");
    }

    [FatoComBanco]
    public async Task Gerente_da_desconto_e_cobra_fora_da_tabela_com_motivo_e_sem_preco_a_recepcao_nao_cobra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var exame = await AtendimentoAsync(a, c.Profissional, c.Paciente, 14, tipo: TipoDeAgendamento.Exame);
        (await a.Servico<IServicoDoBalcao>().AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();

        var semPreco = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(exame))!;
        (semPreco.ValorSugerido, semPreco.PodeCobrarForaDaTabela).Should().Be((null, false));
        semPreco.SemPreco.Should().Contain("Peça ao financeiro para cadastrar o preço");
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(Pagamento(exame, new ParteInformada(FormaNoBalcao.Dinheiro, 90m)))).Campo.Should().Be("valor");

        Joana(a, PermissoesDaRecepcao.DarDesconto, PermissoesDaRecepcao.CobrarForaDaTabela);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(exame))!.SemPreco.Should().EndWith("Informe o valor e o motivo.");
        var semMotivo = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(exame, 90m, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 90m)], false, Guid.NewGuid()));
        semMotivo.Campo.Should().Be("motivo");
        var fora = await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(exame, 90m, 10m, "Exame simples, combinado com a direção", [new ParteInformada(FormaNoBalcao.Dinheiro, 80m)], false, Guid.NewGuid()));
        fora.Sucesso.Should().BeTrue(fora.Mensagem);
        (fora.Valor!.Total, fora.Valor.Desconto, fora.Valor.MotivoDoDesconto).Should().Be((80m, 10m, "Exame simples, combinado com a direção"));
        var banco = a.Banco();
        var mov = await banco.Set<Movimento>().SingleAsync(m => m.ContaFinanceiraId == c.Gaveta && m.Tipo == TipoDeMovimento.Recebimento);
        (mov.Valor, mov.ValorPrincipal, mov.Desconto).Should().Be((80m, 90m, 10m), "o desconto fica no movimento: o resultado vê o desconto concedido");
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "balcao.recebido").Select(x => x.Resumo).SingleAsync()).Should().Contain("sem preço na tabela");

        // Convênio não se cobra no balcão.
        a.Usuario.EntrarComoGestor();
        var contraparte = await a.ContraparteAsync("Convênio Beta Balcão", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "123457", await a.CategoriaAsync("1.03")))).Valor;
        Joana(a);
        var deConvenio = await AtendimentoAsync(a, c.Profissional, c.Paciente, 15, convenio);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(deConvenio))!.Impedimento.Should().StartWith("Atendimento de convênio");
    }

    [FatoComBanco]
    public async Task Tabela_do_particular_e_so_de_quem_tem_a_permissao_financeira_e_preco_novo_fecha_o_anterior()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Joana(a);
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Retorno, null, null, "Retorno", 1m, Hoje)))
            .Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var ler = () => a.Servico<IServicoDaTabelaDoParticular>().LerAsync();
        await ler.Should().ThrowAsync<UnauthorizedAccessException>();

        a.Usuario.Entrar("Camila Financeiro", [.. PermissoesDoFinanceiro.SugestaoPorPerfil["Financeiro"], PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 300m, Hoje))).Sucesso.Should().BeTrue();
        (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 310m, new DateOnly(2025, 1, 1))))
            .Campo.Should().Be("vigenteDe", "não começa antes do vigente");
        var lida = await tabela.LerAsync();
        lida.Precos.Where(p => p.Tipo == TipoDeAgendamento.Consulta && p.ProfissionalId is null).Select(p => (p.Valor, p.VigenteAte))
            .Should().BeEquivalentTo([(300m, (DateOnly?)null), (280m, (DateOnly?)Hoje.AddDays(-1))]);
        (lida.Contas.ContaDoPixId, lida.Contas.Gavetas.Single().Rotulo).Should().Be((c.Banco, "Gaveta da recepção"));
        (await tabela.DefinirContasAsync(c.Gaveta, null, null)).Campo.Should().Be("contaDoPix", "o PIX entra numa conta de banco, não na gaveta");
    }

    /// <summary>Marca um procedimento do médico no atendimento (como o consultório faz) e deixa o atendimento como atendido.</summary>
    private static async Task ExtraDoMedicoAsync(AmbienteComBanco a, Guid agendamentoId, string descricao, decimal valor)
    {
        var autor = new Autor(null, "Dra. Exemplo Balcão");
        var agora = new DateTimeOffset(Hoje.ToDateTime(new TimeOnly(11, 40)), TimeSpan.FromHours(-3));
        var banco = a.Banco();
        var ag = await banco.Set<Agendamento>().SingleAsync(x => x.Id == agendamentoId);
        var atendimento = Dominio.Consultorio.AtendimentoClinico.Abrir(ag, Hoje, autor, agora);
        var preco = PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, "30101310", null, descricao, valor, new DateOnly(2026, 1, 1), autor, agora);
        banco.Add(atendimento);
        banco.Add(preco);
        banco.Add(Dominio.Consultorio.ProcedimentoNoAtendimento.Marcar(atendimento, preco, 1, autor, agora));
        ag.MarcarAtendido(autor, agora);
        await banco.SaveChangesAsync();
    }

    [FatoComBanco]
    public async Task Extra_do_medico_depois_da_consulta_paga_vira_conta_do_extra_e_se_recebe_na_saida()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();

        // Pagou a consulta na chegada.
        (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)))).Sucesso.Should().BeTrue();

        // O médico acrescenta um curativo e finaliza: a porta lança a conta do extra no mesmo salvamento de quem finaliza.
        await ExtraDoMedicoAsync(a, c.Agendamento, "Curativo simples", 60m);
        var escopo = a.Servico<IServiceProvider>();
        var porta = (IContaDoAtendimento)escopo.GetService(typeof(IContaDoAtendimento))!;
        (await porta.LancarNaFinalizacaoSemSalvarAsync(c.Agendamento)).Should().Be(60m);
        await ((CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro)escopo.GetService(typeof(CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro))!).SalvarAsync();
        (await a.Servico<IContaDoAtendimento>().LancarNaFinalizacaoSemSalvarAsync(c.Agendamento)).Should().BeNull("o extra é lançado uma vez só");

        var extra = await a.Banco().Set<Titulo>().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoExtra(c.Agendamento));
        (extra.Natureza, extra.Origem, extra.ValorTotal, extra.Descricao).Should().Be((NaturezaDoTitulo.Receber, OrigemDoTitulo.Atendimento, 60m, "Extra do atendimento de 12/11/2026: Curativo simples"));

        // Na saída: o balcão cobra só o extra, item a item.
        var saida = (await balcao.CobrancaAsync(c.Agendamento))!;
        (saida.Impedimento, saida.EmAberto, saida.Momento).Should().Be((null, 60m, MomentoDoPagamento.PendenteNaSaida));
        saida.Itens.Should().Equal(new ItemDaCobranca("Curativo simples", 60m));
        (await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 60m)))).Sucesso.Should().BeTrue();
        (await balcao.CobrancaAsync(c.Agendamento))!.Impedimento.Should().StartWith("Já recebido por ");
    }

    [FatoComBanco]
    public async Task Atendimento_finalizado_sem_pagar_vira_conta_a_receber_com_o_todo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ExtraDoMedicoAsync(a, c.Agendamento, "Curativo simples", 60m);
        var escopo = a.Servico<IServiceProvider>();
        var porta = (IContaDoAtendimento)escopo.GetService(typeof(IContaDoAtendimento))!;
        // Rodada v79: a conta prevista da marcação (350) recebe o curativo (60), uma conta só; o que fica a receber na saída (a frase do
        // médico) é o saldo inteiro dela, 410, e não só o acréscimo (nada foi pago antes).
        (await porta.LancarNaFinalizacaoSemSalvarAsync(c.Agendamento)).Should().Be(410m, "uma conta só: a consulta (350) mais o curativo (60), nada pago antes");
        await ((CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro)escopo.GetService(typeof(CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro))!).SalvarAsync();

        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!;
        (cobranca.EmAberto, cobranca.Momento).Should().Be((410m, MomentoDoPagamento.PendenteNaSaida));
        cobranca.Itens.Select(i => i.Descricao).Should().Equal("Consulta em consultório", "Curativo simples");
    }
    [FatoComBanco]
    public async Task Primeiro_uso_sem_nada_cadastrado_a_recepcao_abre_o_caixa_e_recebe_e_os_padroes_nascem_com_a_trilha()
    {
        // Dono, 26/11/2026: "esses impedimentos não podem travar a recepção". Banco novo: sem plano de contas, sem conta, sem gaveta e
        // sem a configuração do balcão. A recepção abre o caixa e recebe; o que tem padrão seguro nasce sozinho, com a trilha.
        var c = await CenarioAsync(primeiroUso: true);
        await using var a = c.A;
        var balcao = a.Servico<IServicoDoBalcao>();
        Joana(a);

        var cobranca = (await balcao.CobrancaAsync(c.Agendamento))!;
        cobranca.Formas.Should().OnlyContain(f => f.Disponivel, "nenhuma forma fica fora por falta de cadastro");

        // Conferência do primeiro uso (26/11/2026): marcado antes de existir a configuração, a conta prevista não nasceu na marcação;
        // na chegada (o cenário já registrou), nasce pelo preço vigente da tabela (R$ 350 da Dra.), com a trilha.
        var chave = ServicoDoBalcao.ChaveDoAtendimento(c.Agendamento);
        var prevista = await a.Banco().Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null);
        prevista.Parcelas.Sum(p => p.Valor).Should().Be(350m);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "titulo.lancado" && r.EntidadeId == prevista.Id && r.Resumo.Contains("na chegada"))).Should().Be(1);
        cobranca.EmAberto.Should().Be(350m, "o Cobrar tem valor");

        var abrir = await balcao.AbrirCaixaAsync(null, 0m);
        abrir.Sucesso.Should().BeTrue(abrir.Mensagem);
        var receber = await balcao.ReceberAsync(Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Pix, 350m)));
        receber.Sucesso.Should().BeTrue(receber.Mensagem);

        var banco = a.Banco();
        var gaveta = await banco.Set<ContaFinanceira>().SingleAsync(x => x.Tipo == TipoDeContaFinanceira.CaixaFisico);
        (gaveta.Nome, gaveta.SaldoInicial, gaveta.Ativa).Should().Be((CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.NomeDaGaveta, 0m, true));
        var contaDoBanco = await banco.Set<ContaFinanceira>().SingleAsync(x => x.Tipo == TipoDeContaFinanceira.Banco);
        contaDoBanco.Nome.Should().Be(CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.NomeDaContaDeRecebimentos);
        var config = await banco.Set<ConfiguracaoDoBalcao>().SingleAsync();
        (config.ContaDoPixId, config.ContaDosCartoesId, config.AlteradaPorNome).Should().Be((contaDoBanco.Id, contaDoBanco.Id, CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.NomeDoAutorDoPadrao));
        (await banco.Set<Categoria>().SingleAsync(x => x.Id == config.CategoriaDaReceitaId)).Codigo.Should().Be("1.01");
        (await banco.Set<Categoria>().CountAsync(x => x.Papel == PapelDaCategoria.DiferencaDeCaixa)).Should().Be(1);
        (await banco.Set<FormaDePagamento>().CountAsync()).Should().Be(PlanoDeContasInicial.FormasDePagamento.Count, "as formas do plano inicial");
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.AcaoCriadoSozinho).Select(r => r.Resumo).ToListAsync())
            .Should().Contain(x => x.Contains("Caixa da recepção", StringComparison.Ordinal)).And.Contain(x => x.Contains("Plano de contas inicial", StringComparison.Ordinal));
        (await banco.Set<Movimento>().SumAsync(m => m.Valor)).Should().Be(350m, "o PIX entrou na conta de recebimentos");

        // Fica para a decisão humana só a conta de verdade do PIX e dos cartões (a Primeira configuração pede para conferir).
        var roteiro = CDML.Aplicacao.Implantacao.RoteiroDaPrimeiraConfiguracao.Avaliar(new CDML.Aplicacao.Implantacao.FatosDaClinica([], 1, 0, 1, 0, 1, true, [], 1, true, false, true, true,
            ContaDoBalcaoPorPadrao: contaDoBanco.Nome));
        var pagamento = roteiro.Passos.Single(p => p.Id == CDML.Aplicacao.Implantacao.RoteiroDaPrimeiraConfiguracao.Pagamento);
        (pagamento.Situacao, pagamento.Frase).Should().Be((CDML.Aplicacao.Implantacao.SituacaoDoPasso.Falta,
            "Confira: o PIX e os cartões caem em \"Recebimentos no banco\", escolhida sozinha no primeiro uso. Troque pela conta de verdade, se for outra."));
    }

    [FatoComBanco]
    public async Task Venda_de_pacote_no_primeiro_uso_nao_trava_pela_categoria_da_receita()
    {
        // A segunda trava que o dono viu na produção: "O financeiro ainda não definiu a categoria da receita do particular".
        var c = await CenarioAsync(primeiroUso: true);
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var pacotes = a.Servico<CDML.Aplicacao.Financeiro.Particular.IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new CDML.Aplicacao.Financeiro.Particular.NovoPacoteDoCatalogo("Consultas · 2", TipoDeAgendamento.Consulta, null, 2, 500m, 60))).Valor;
        Joana(a);
        var venda = await pacotes.VenderAsync(new CDML.Aplicacao.Financeiro.Particular.VendaDePacote(c.Paciente, catalogo,
            Recebimento: new CDML.Aplicacao.Financeiro.Particular.RecebimentoNaVenda(FormaNoBalcao.Pix, PixConferido: true)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        var config = await a.Banco().Set<ConfiguracaoDoBalcao>().SingleAsync();
        (await a.Banco().Set<Categoria>().SingleAsync(x => x.Id == config.CategoriaDaReceitaId)).Codigo.Should().Be("1.01");
    }
}
