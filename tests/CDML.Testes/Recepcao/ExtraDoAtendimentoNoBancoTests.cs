using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.BalcaoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v105 (defeito na produção, 02/12/2026), num PostgreSQL de verdade com dados fictícios: a finalização lançava "extra" pela
/// diferença entre a tabela e a conta. Conta ajustada pela gerência (retorno), paga, finalizada sem procedimento: nascia um extra
/// sem item. Agora o extra é só a soma dos procedimentos ativos ainda não cobrados; o valor combinado da conta manda; sem item,
/// nada nasce. E a limpeza única cancela o extra sem procedimento e sem pagamento. Cenário de <see cref="BalcaoNoBancoTests"/>:
/// consulta da profissional R$ 350, relógio parado que avança à mão.
/// </summary>
public class ExtraDoAtendimentoNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    /// <summary>A gerência baixa o valor da conta (a "consulta de retorno" fictícia) e a recepção volta ao balcão.</summary>
    private static async Task AjustarAsync(AmbienteComBanco a, Guid ag, decimal valor)
    {
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.AjustarValorDoAtendimento], Guid.NewGuid());
        var r = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(ag, valor, MotivoDoAjusteDeValor.Outro, "Consulta de retorno (fictícia)");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        Recepcao(a);
    }

    private static async Task PagarAsync(AmbienteComBanco a, Guid ag, decimal valor)
    {
        var balcao = a.Servico<IServicoDoBalcao>();
        (await balcao.AbrirCaixaAsync(null, 100m)).Sucesso.Should().BeTrue();
        var r = await balcao.ReceberAsync(Pagamento(ag, new ParteInformada(FormaNoBalcao.Dinheiro, valor)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    /// <summary>O médico marca um procedimento agora (no relógio do teste), como o consultório faz.</summary>
    private static async Task<Guid> ProcedimentoAsync(AmbienteComBanco a, Guid ag, string descricao, decimal valor)
    {
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(20);
        var autor = new Autor(null, "Dra. Exemplo Balcão");
        var banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().SingleAsync(x => x.Id == ag);
        var atendimento = await banco.Set<AtendimentoClinico>().SingleOrDefaultAsync(x => x.AgendamentoId == ag);
        if (atendimento is null)
        {
            atendimento = AtendimentoClinico.Abrir(agendamento, Hoje, autor, a.Relogio.Agora);
            banco.Add(atendimento);
        }

        var preco = PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, "30101310", null, descricao, valor, new DateOnly(2026, 1, 1), autor, a.Relogio.Agora);
        var procedimento = ProcedimentoNoAtendimento.Marcar(atendimento, preco, 1, autor, a.Relogio.Agora);
        banco.Add(preco);
        banco.Add(procedimento);
        await banco.SaveChangesAsync();
        return procedimento.Id;
    }

    /// <summary>A porta da finalização, no salvamento de quem finaliza (como o consultório chama).</summary>
    internal static async Task<decimal?> FinalizarAsync(AmbienteComBanco a, Guid ag)
    {
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(10);
        var escopo = a.Servico<IServiceProvider>();
        var lancado = await ((IContaDoAtendimento)escopo.GetService(typeof(IContaDoAtendimento))!).LancarNaFinalizacaoSemSalvarAsync(ag);
        await ((IDadosDoFinanceiro)escopo.GetService(typeof(IDadosDoFinanceiro))!).SalvarAsync();
        return lancado;
    }

    private static Task<List<Titulo>> ExtrasAsync(AmbienteComBanco a, Guid ag) =>
        a.Banco().Set<Titulo>().Where(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoExtra(ag) && t.CanceladoEm == null).ToListAsync();

    private static async Task<decimal> PrincipalAsync(AmbienteComBanco a, Guid ag) =>
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(ag) && t.CanceladoEm == null)).ValorTotal;

    [FatoComBanco]
    public async Task O_caso_da_producao_conta_ajustada_e_paga_finalizada_sem_procedimento_nao_lanca_extra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AjustarAsync(a, c.Agendamento, 250m);
        await PagarAsync(a, c.Agendamento, 250m);

        // Prova negativa do defeito: a tabela diz 350 e a conta paga 250; antes, nascia um extra de R$ 100 sem item.
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("sem procedimento, nada a cobrar a mais: o valor combinado manda");
        (await ExtrasAsync(a, c.Agendamento)).Should().BeEmpty();
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!.Impedimento.Should().Be("Este atendimento já foi recebido.", "não há \"Receber extra\"");
    }

    [FatoComBanco]
    public async Task Paga_com_procedimento_o_extra_e_so_o_procedimento_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AjustarAsync(a, c.Agendamento, 250m);
        await PagarAsync(a, c.Agendamento, 250m);
        await ProcedimentoAsync(a, c.Agendamento, "Curativo simples", 60m);

        (await FinalizarAsync(a, c.Agendamento)).Should().Be(60m, "o extra é o curativo, não o curativo mais a diferença de tabela");
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("finalizar de novo não cobra outra vez");
        var extra = (await ExtrasAsync(a, c.Agendamento)).Should().ContainSingle().Subject;
        (extra.ValorTotal, extra.Descricao).Should().Be((60m, "Extra do atendimento de 12/11/2026: Curativo simples"));
        (await a.Banco().Set<ProcedimentoNoAtendimento>().AsNoTracking().SingleAsync(x => x.AgendamentoId == c.Agendamento)).NoExtra.Should().BeTrue("v114: o vínculo fica no item");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!.EmAberto.Should().Be(60m);
    }

    [FatoComBanco]
    public async Task Sem_pagamento_a_conta_ajustada_cresce_so_com_o_procedimento_e_o_balcao_nao_soma_de_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await AjustarAsync(a, c.Agendamento, 250m);

        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("sem procedimento, a conta fica no valor combinado");
        (await PrincipalAsync(a, c.Agendamento)).Should().Be(250m, "a tabela (350) não desfaz o ajuste");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!.EmAberto.Should().Be(250m);

        await ProcedimentoAsync(a, c.Agendamento, "Curativo simples", 60m);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!.EmAberto.Should().Be(310m, "o balcão mostra o procedimento ainda não cobrado");
        (await FinalizarAsync(a, c.Agendamento)).Should().Be(310m, "uma conta só: 250 combinados mais o curativo");
        (await a.Banco().Set<ProcedimentoNoAtendimento>().AsNoTracking().SingleAsync(x => x.AgendamentoId == c.Agendamento)).NoExtra.Should().BeFalse("v114: foi para a conta da consulta");
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull();
        (await PrincipalAsync(a, c.Agendamento)).Should().Be(310m);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(c.Agendamento))!.EmAberto.Should().Be(310m, "o curativo já cobrado não soma de novo no balcão");
        (await ExtrasAsync(a, c.Agendamento)).Should().BeEmpty();

        // Um segundo procedimento marcado depois: só ele soma, no Receber do balcão.
        await ProcedimentoAsync(a, c.Agendamento, "Retirada de pontos", 40m);
        await PagarAsync(a, c.Agendamento, 350m);
        (await PrincipalAsync(a, c.Agendamento)).Should().Be(350m);
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("tudo já cobrado e pago");
        (await ExtrasAsync(a, c.Agendamento)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Ajuste_da_conta_depois_do_extra_nao_esconde_o_procedimento_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await PagarAsync(a, c.Agendamento, 350m);
        await ProcedimentoAsync(a, c.Agendamento, "Curativo simples", 60m);
        (await FinalizarAsync(a, c.Agendamento)).Should().Be(60m);

        // A gerência acerta a conta da consulta DEPOIS de o extra nascer; um procedimento novo, marcado depois, cobra inteiro.
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(5);
        await AjustarAsync(a, c.Agendamento, 380m);
        await ProcedimentoAsync(a, c.Agendamento, "Retirada de pontos", 40m);
        (await FinalizarAsync(a, c.Agendamento)).Should().Be(100m, "o extra ainda sem pagamento cresce com os 40 (o curativo de antes não abate)");
        (await ExtrasAsync(a, c.Agendamento)).Should().ContainSingle().Which.ValorTotal.Should().Be(100m);
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("e não cobra de novo");
    }

    [FatoComBanco]
    public async Task Procedimento_marcado_antes_do_valor_combinado_ja_esta_nele()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ProcedimentoAsync(a, c.Agendamento, "Curativo simples", 60m);
        a.Relogio.Hora = a.Relogio.Hora.AddMinutes(5);
        await AjustarAsync(a, c.Agendamento, 300m); // a gerência combina 300 pelo todo, já com o curativo

        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull("o curativo está no valor combinado");
        (await PrincipalAsync(a, c.Agendamento)).Should().Be(300m);
        await PagarAsync(a, c.Agendamento, 300m);
        (await FinalizarAsync(a, c.Agendamento)).Should().BeNull();
        (await ExtrasAsync(a, c.Agendamento)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Limpeza_cancela_so_o_extra_sem_procedimento_e_sem_pagamento_uma_vez()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes);
        var categoria = await a.CategoriaAsync("1.01");
        Recepcao(a);
        var autor = new Autor(null, "Gestora Exemplo");
        Titulo Extra(Guid ag, decimal valor) => Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Extra do atendimento de 12/11/2026: ", null, categoria, Hoje,
            [new ParcelaPlanejada(valor, Hoje, Hoje)], null, null, OrigemDoTitulo.Atendimento, autor, a.Relogio.Agora, ServicoDoBalcao.ChaveDoExtra(ag));

        // O extra com procedimento, pago, cujo procedimento a médica depois tirou: tem pagamento, fica.
        await PagarAsync(a, c.Agendamento, 350m);
        var curativo = await ProcedimentoAsync(a, c.Agendamento, "Curativo simples", 60m);
        (await FinalizarAsync(a, c.Agendamento)).Should().Be(60m);
        await PagarAsync(a, c.Agendamento, 60m);
        var banco = a.Banco();
        var atendimento = await banco.Set<AtendimentoClinico>().SingleAsync(x => x.AgendamentoId == c.Agendamento);
        (await banco.Set<ProcedimentoNoAtendimento>().SingleAsync(p => p.Id == curativo)).Remover(atendimento, autor, a.Relogio.Agora);
        await banco.SaveChangesAsync();
        var pago = (await ExtrasAsync(a, c.Agendamento)).Single().Id;

        // O fantasma (sem procedimento, nada pago), um com procedimento e um que o dono já cancelou à mão.
        var fantasma = Extra(Guid.NewGuid(), 100m);
        var outro = await AtendimentoComProcedimentoAsync(a, c);
        var comProcedimento = Extra(outro, 40m);
        var aMao = Extra(Guid.NewGuid(), 100m);
        aMao.Cancelar("Cancelado à mão pelo dono (fictício)", autor, a.Relogio.Agora);
        // Um extra sem procedimento de outubro, mês já fechado: mês fechado não muda.
        var deMesFechado = Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Extra do atendimento de 15/10/2026: ", null, categoria, new DateOnly(2026, 10, 15),
            [new ParcelaPlanejada(100m, new DateOnly(2026, 10, 15), new DateOnly(2026, 10, 15))], null, null, OrigemDoTitulo.Atendimento, autor, a.Relogio.Agora,
            ServicoDoBalcao.ChaveDoExtra(Guid.NewGuid()));
        banco.AddRange(fantasma, comProcedimento, aMao, deMesFechado);
        banco.Add(FechamentoDeMes.Fechar(2026, 10, Hoje, autor, a.Relogio.Agora));
        await banco.SaveChangesAsync();

        // Prova negativa: sem a permissão de receber no balcão, a limpeza é recusada e nada muda.
        a.Usuario.Entrar("Pessoa que só vê", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        (await a.Servico<IContaQueFaltou>().CancelarExtrasSemProcedimentoAsync()).Sucesso.Should().BeFalse();
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.Id == fantasma.Id)).CanceladoEm.Should().BeNull();

        a.Usuario.Entrar("Sistema (extras sem procedimento)", [PermissoesDaRecepcao.ReceberNoBalcao]);
        var r = await a.Servico<IContaQueFaltou>().CancelarExtrasSemProcedimentoAsync();
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Be(1, "só o fantasma");
        var lidos = await a.Banco().Set<Titulo>().Where(t => new[] { fantasma.Id, comProcedimento.Id, aMao.Id, pago, deMesFechado.Id }.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        lidos[deMesFechado.Id].CanceladoEm.Should().BeNull("mês fechado não muda: fica para o financeiro");
        lidos[fantasma.Id].CanceladoEm.Should().NotBeNull();
        lidos[comProcedimento.Id].CanceladoEm.Should().BeNull("tem procedimento ativo");
        lidos[pago].CanceladoEm.Should().BeNull("tem pagamento");
        lidos[aMao.Id].MotivoDoCancelamento.Should().Be("Cancelado à mão pelo dono (fictício)", "o cancelado à mão fica como o dono deixou");
        lidos[fantasma.Id].MotivoDoCancelamento.Should().Be(ProcedimentosACobrar.MotivoDoExtraSemProcedimento);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.EntidadeId == fantasma.Id && x.Acao == "titulo.cancelado"
            && x.Motivo == ProcedimentosACobrar.MotivoDoExtraSemProcedimento)).Should().Be(1, "com a trilha");

        (await a.Servico<IContaQueFaltou>().CancelarExtrasSemProcedimentoAsync()).Valor.Should().Be(0, "idempotente");
    }

    /// <summary>Um segundo atendimento de hoje com um procedimento marcado (para o extra "com procedimento").</summary>
    private static async Task<Guid> AtendimentoComProcedimentoAsync(AmbienteComBanco a, Cenario c)
    {
        Recepcao(a);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0001", null, null))).Sucesso.Should().BeTrue();
        await ProcedimentoAsync(a, marcado.Valor!.AgendamentoId, "Retirada de pontos", 40m);
        return marcado.Valor.AgendamentoId;
    }
}
