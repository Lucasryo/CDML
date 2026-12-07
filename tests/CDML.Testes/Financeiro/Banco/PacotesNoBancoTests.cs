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
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Pacotes de sessões do particular num PostgreSQL de verdade (dados fictícios). Hoje é quinta, 12/11/2026.
/// </summary>
public class PacotesNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    internal sealed record Cenario(AmbienteComBanco A, Guid Prof, Guid Paciente);

    internal static async Task<Cenario> MontarAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Pacote", "CRM", "654311", "SP", "225125", "Clínica geral"))).Valor;
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await a.Servico<IServicoDaTabelaDoParticular>().DefinirContasAsync(banco, banco, await a.CategoriaAsync("1.01"))).Sucesso.Should().BeTrue();
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", null))).Sucesso.Should().BeTrue();
        await CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.DefinirAsync(a, CDML.Testes.Recepcao.HorarioDaClinicaDeTeste.SegASex, 8, 17); // v91: o horário da clínica
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Pacote", null, new DateOnly(1985, 6, 2),
            RecepcaoNoBancoTests.Cpf("518237462"), SexoDoPaciente.Feminino, "(11) 90000-0002", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        return new Cenario(a, prof, paciente);
    }

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid prof, Guid paciente, int hora)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Venda_copia_o_catalogo_gera_as_parcelas_e_a_baixa_por_atendimento_e_idempotente_com_devolucao_por_motivo()
    {
        var (a, prof, paciente) = await MontarAsync();
        await using var _ = a;
        var pacotes = a.Servico<IServicoDePacotes>();

        var catalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 900m, 90));
        catalogo.Sucesso.Should().BeTrue(catalogo.Mensagem);
        (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Uma sessão só", TipoDeAgendamento.Consulta, null, 1, 100m, 30))).Sucesso.Should().BeFalse("pacote tem ao menos 2 sessões");

        var chave = Guid.NewGuid();
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo.Valor, Parcelas: 3, ChaveDeIdempotencia: chave));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo.Valor, Parcelas: 3, ChaveDeIdempotencia: chave))).Valor.Should().Be(venda.Valor, "o duplo clique não vende duas vezes");

        // O catálogo muda; a venda não.
        (await pacotes.EncerrarNoCatalogoAsync(catalogo.Valor)).Sucesso.Should().BeTrue();
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo.Valor))).Sucesso.Should().BeFalse("pacote fora do catálogo não se vende");

        var lido = (await pacotes.DoPacienteAsync(paciente)).Should().ContainSingle().Subject;
        (lido.Saldo, lido.Situacao, lido.Preco, lido.SaldoAPagar, lido.ValidoAte).Should().Be(("0 de 3", SituacaoDoPacote.Ativo, 900m, 900m, Hoje.AddDays(90)));
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var titulo = await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.Id == lido.TituloId));
        titulo!.Parcelas.Select(p => p.Valor).Should().Equal(300m, 300m, 300m);

        // A porta do consultório: uma sessão por atendimento, mesmo chamada duas vezes.
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var at1 = await MarcarAsync(a, prof, paciente, 9);
        var at2 = await MarcarAsync(a, prof, paciente, 10);
        a.Relogio.Hoje = Hoje;
        var consumo = a.Servico<IConsumoDePacote>();
        var s1 = await consumo.ConsumirPorAtendimentoAsync(at1);
        s1.Sucesso.Should().BeTrue(s1.Mensagem);
        s1.Valor!.Should().Match<SessaoDebitada>(s => s.Usadas == 1 && s.Total == 3 && s.Restantes == 2 && s.PacoteId == venda.Valor);
        (await consumo.ConsumirPorAtendimentoAsync(at1)).Valor!.ConsumoId.Should().Be(s1.Valor!.ConsumoId, "o mesmo atendimento não baixa duas sessões");
        // O ato único: baixa sem salvar; só grava quando quem finaliza salva.
        // O mesmo escopo, como na finalização: a baixa e o salvamento usam o mesmo contexto.
        var escopo = a.Servico<IServiceProvider>();
        var semSalvar = await ((IConsumoDePacote)escopo.GetService(typeof(IConsumoDePacote))!).BaixarSessaoSemSalvarAsync(at2);
        semSalvar!.Usadas.Should().Be(2);
        await ((CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro)escopo.GetService(typeof(CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro))!).SalvarAsync();
        (await consumo.ConsumirPorAtendimentoAsync(at2)).Valor!.ConsumoId.Should().Be(semSalvar.ConsumoId, "depois de salvo, a mesma sessão");
        (await pacotes.DoPacienteAsync(paciente))[0].Saldo.Should().Be("2 de 3");

        // O balcão não cobra de novo o que saiu do pacote.
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(at1))!.Impedimento.Should().Be("Coberto pelo pacote Consultas · 3 sessões: nada a cobrar no balcão.");

        // Devolver é só do Financeiro (decisão do dono, 19/11): quem só recebe no balcão não devolve.
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await pacotes.DevolverSessaoAsync(s1.Valor!.ConsumoId, "Atendimento lançado por engano")).Sucesso.Should().BeFalse("a recepção não devolve sessão");
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
            PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao]);

        // Devolver: com motivo; a sessão volta ao saldo e fica na trilha.
        (await pacotes.DevolverSessaoAsync(s1.Valor!.ConsumoId, "")).Sucesso.Should().BeFalse("devolver pede motivo");
        (await pacotes.DevolverSessaoAsync(s1.Valor.ConsumoId, "Atendimento lançado por engano")).Sucesso.Should().BeTrue();
        var depois = (await pacotes.DoPacienteAsync(paciente))[0];
        depois.Saldo.Should().Be("1 de 3");
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(at1))!.Impedimento.Should().NotStartWith("Coberto pelo pacote", "devolvida a sessão, o balcão volta a poder cobrar");
        depois.Historico.Should().HaveCount(2).And.ContainSingle(h => h.Devolvida && h.Motivo == "Atendimento lançado por engano");

        // Situação calculada: passou da validade, vencido (nada foi gravado).
        a.Relogio.Hoje = Hoje.AddDays(91);
        (await pacotes.DoPacienteAsync(paciente))[0].Situacao.Should().Be(SituacaoDoPacote.Vencido);
    }

    [FatoComBanco]
    public async Task Orcamento_vira_pacote_com_o_preco_combinado_e_nao_converte_duas_vezes()
    {
        var (a, _, paciente) = await MontarAsync();
        await using var __ = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 4 sessões", TipoDeAgendamento.Consulta, null, 4, 1000m, 120))).Valor;
        var orcamento = await a.Servico<IServicoDaRecepcaoV8A>().CriarOrcamentoAsync(new NovoOrcamento(paciente, null, null,
            [new ItemInformado(null, "Consulta", 4, 240m)], 60m, Hoje.AddDays(10), null));
        orcamento.Sucesso.Should().BeTrue(orcamento.Mensagem);

        var r = await pacotes.ConverterOrcamentoAsync(orcamento.Valor, catalogo, parcelas: 2);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var p = (await pacotes.DoPacienteAsync(paciente)).Should().ContainSingle().Subject;
        (p.Preco, p.Sessoes).Should().Be((900m, 4), "o preço é o total combinado no orçamento (4 × 240 − 60)");
        (await pacotes.ConverterOrcamentoAsync(orcamento.Valor, catalogo)).Sucesso.Should().BeFalse("orçamento convertido não converte de novo");
    }

    [FatoComBanco]
    public async Task Recibo_do_pacote_pago_traz_o_paciente_como_beneficiario_com_o_cpf_completo()
    {
        var (a, _, paciente) = await MontarAsync();
        await using var __ = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 2 sessões", TipoDeAgendamento.Consulta, null, 2, 500m, 60))).Valor;
        var pacote = (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Valor;
        var lido = (await pacotes.DoPacienteAsync(paciente)).Single(p => p.Id == pacote);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        var parcela = (await dados.PrimeiroAsync(dados.Ler<Titulo>().Where(t => t.Id == lido.TituloId)))!.Parcelas[0].Id;
        var banco = await a.ContaAsync("Banco · recebimentos");
        var baixa = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, Hoje, 500m));
        baixa.Sucesso.Should().BeTrue(baixa.Mensagem);

        var recibo = await a.Servico<IServicoDeRecibos>().EmitirAsync(baixa.Valor);
        recibo.Sucesso.Should().BeTrue(recibo.Mensagem);
        recibo.Valor!.Beneficiario.Should().Be("Paciente Exemplo Pacote");
        recibo.Valor.DocumentoDoBeneficiario.Should().MatchRegex(@"^\d{3}\.\d{3}\.\d{3}-\d{2}$", "CPF completo, sem máscara de esconder");
        recibo.Valor.ValorPorExtenso.Should().Be("quinhentos reais");
        recibo.Valor.Referente.Should().Contain("Pacote · Consultas · 2 sessões");
    }

    [FatoComBanco]
    public async Task Vender_e_receber_agora_grava_a_venda_a_conta_e_a_primeira_parcela_juntas_ou_nada()
    {
        var (a, _, paciente) = await MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 900m, 90))).Valor;

        // PIX sem a conferência: recusa no campo, e nada entra (nem o pacote, nem a conta).
        var semConferir = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Parcelas: 3, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Pix)));
        (semConferir.Sucesso, semConferir.Campo).Should().Be((false, "pixConferido"));
        (await pacotes.DoPacienteAsync(paciente)).Should().BeEmpty("nada pela metade");

        // Conferido: vende e recebe a primeira parcela no mesmo ato.
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Parcelas: 3, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Pix, PixConferido: true)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        var lido = (await pacotes.DoPacienteAsync(paciente)).Should().ContainSingle().Subject;
        lido.SaldoAPagar.Should().Be(600m, "a primeira parcela (300) entrou na hora; faltam duas");

        // Dinheiro sem abrir caixa (caixa simples, 26/11/2026): vende e entra na sessão interna do dia da gaveta.
        var emDinheiro = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)));
        emDinheiro.Sucesso.Should().BeTrue(emDinheiro.Mensagem);
        (await pacotes.DoPacienteAsync(paciente)).Should().HaveCount(2);
        (await a.Banco().Set<SessaoDeCaixa>().SingleAsync()).Should().Match<SessaoDeCaixa>(s => s.Aberta && s.DoDia);
        var dia = await a.Servico<IServicoDasEntradasESaidas>().DiaAsync(new FiltroDoDia(Hoje));
        (dia.Entrou, dia.Lancamentos.Count).Should().Be((1200m, 2), "as duas vendas entram na lista do dia: 300 no PIX e 900 em dinheiro");
    }

    [FatoComBanco]
    public async Task Pacote_ativo_nao_cobra_ao_marcar_nem_na_chegada_e_sem_saldo_cobra_normal()
    {
        var (a, prof, paciente) = await MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas fictícias", TipoDeAgendamento.Consulta, null, 2, 400m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m,
            new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();

        // Três horários de hoje, marcados na véspera.
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var primeiro = await MarcarAsync(a, prof, paciente, 9);
        var segundo = await MarcarAsync(a, prof, paciente, 10);
        var terceiro = await MarcarAsync(a, prof, paciente, 11);
        a.Relogio.Hoje = Hoje;

        // B55: marcado com pacote ativo, o balcão não cobra (nem a trava do Chamar/Iniciar) e a linha diz o pacote.
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(primeiro))!;
        cobranca.Pacote.Should().Be("Pacote Consultas fictícias · sessão 1 de 2 · resta 1");
        cobranca.Impedimento.Should().Contain("nada a cobrar");
        (await a.Servico<IPagamentoDoAtendimento>().FaltaReceberParaEntrarAsync(primeiro)).Should().BeNull("com pacote, o Chamar/Iniciar não trava");
        var linha = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == primeiro);
        (linha.AReceber, linha.Pacote).Should().Be((false, "Pacote Consultas fictícias · sessão 1 de 2 · resta 1"));

        // As duas sessões se usam; o terceiro horário já não tem saldo e cobra normal.
        var consumo = a.Servico<IConsumoDePacote>();
        (await consumo.ConsumirPorAtendimentoAsync(primeiro)).Sucesso.Should().BeTrue();
        (await consumo.ConsumirPorAtendimentoAsync(segundo)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(primeiro))!.Impedimento.Should().StartWith("Coberto pelo pacote", "a sessão já baixada continua cobrindo");

        var semSaldo = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(terceiro))!;
        (semSaldo.Pacote, semSaldo.ValorSugerido > 0).Should().Be((null, true), "pacote esgotado: cobra normal");
        (await a.Servico<IPagamentoDoAtendimento>().FaltaReceberParaEntrarAsync(terceiro)).Should().BeGreaterThan(0m);
    }

    [FatoComBanco]
    public async Task Marcar_as_proximas_sessoes_vai_ate_o_saldo_sem_horario_e_deixa_de_fora_o_que_passa_da_validade()
    {
        // Dono, 25/11/2026: "Marcar as próximas sessões" do pacote, com a série que já existe e a conferência de conflito.
        var (a, prof, paciente) = await MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 4 sessões", TipoDeAgendamento.Consulta, null, 4, 800m, 20))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Sucesso.Should().BeTrue();
        var hoje = await MarcarAsync(a, prof, paciente, 15);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(hoje))!.SessoesSemHorario.Should().Be(3, "4 sessões, uma já tem horário hoje");

        var marcacao = a.Servico<IServicoDaMarcacao>();
        var quinta = Hoje.AddDays(7);
        DadosDaSerie Pedido(int quantidade) => new(new DadosDoAgendamento(paciente, prof, quinta, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null),
            [DayOfWeek.Thursday], 1, quantidade, PeloPacote: true);

        var demais = await marcacao.PreverSerieAsync(Pedido(4));
        (demais.Sucesso, demais.Campo).Should().Be((false, "quantidade"));
        demais.Mensagem.Should().Be("O pacote Consultas · 4 sessões tem 3 sessões sem horário: marque até 3.");

        // A validade vai até 02/12: a terceira quinta (03/12) fica de fora, com o motivo.
        var previa = await marcacao.PreverSerieAsync(Pedido(3));
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Select(s => s.Cabe).Should().Equal(true, true, false);
        previa.Valor![2].Motivo.Should().Be("Depois da validade do pacote (02/12/2026).");

        var serie = await marcacao.MarcarSerieAsync(Pedido(3));
        serie.Sucesso.Should().BeTrue(serie.Mensagem);
        serie.Valor!.Marcadas.Should().Be(2);
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        (await PacoteQueCobre.ParaMarcarAsync(dados, paciente, TipoDeAgendamento.Consulta, null, Hoje, default))!.SemHorario.Should().Be(1);
        (await marcacao.PreverSerieAsync(Pedido(2))).Mensagem.Should().Be("O pacote Consultas · 4 sessões tem 1 sessão sem horário: marque até 1.");

        // Sem pacote que cubra (outro paciente): a série do pacote recusa; a série comum continua.
        var outro = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Sem Pacote", null, new DateOnly(1990, 1, 2),
            RecepcaoNoBancoTests.Cpf("518237463"), SexoDoPaciente.Masculino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var semPacote = await marcacao.PreverSerieAsync(Pedido(2) with { Primeira = Pedido(2).Primeira with { PacienteId = outro } });
        (semPacote.Sucesso, semPacote.Campo).Should().Be((false, "quantidade"));
        (await marcacao.PreverSerieAsync(Pedido(2) with { Primeira = Pedido(2).Primeira with { PacienteId = outro }, PeloPacote = false })).Sucesso.Should().BeTrue();
    }
    private static async Task<Guid> MarcarNoDiaAsync(AmbienteComBanco a, Guid prof, Guid paciente, DateOnly dia, int hora)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    /// <summary>Vende o pacote de 10 sessões por R$ 1.000 e gasta 4 (hoje, marcadas na véspera); marca 2 horários para as próximas semanas.</summary>
    private static async Task<(Guid Pacote, Guid[] Futuros)> VenderEUsarQuatroAsync(AmbienteComBanco a, Guid prof, Guid paciente, int parcelas)
    {
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Fisioterapia fictícia · 10 sessões", TipoDeAgendamento.Consulta, null, 10, 1000m, 90))).Valor;
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, Parcelas: parcelas, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Pix, PixConferido: true)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        a.Relogio.Hoje = Hoje.AddDays(-1);
        var hoje = new List<Guid>();
        for (var h = 9; h <= 12; h++) hoje.Add(await MarcarAsync(a, prof, paciente, h));
        var futuros = new[] { await MarcarNoDiaAsync(a, prof, paciente, Hoje.AddDays(7), 9), await MarcarNoDiaAsync(a, prof, paciente, Hoje.AddDays(14), 9) };
        a.Relogio.Hoje = Hoje;
        foreach (var at in hoje) (await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(at)).Sucesso.Should().BeTrue();
        return (venda.Valor, futuros);
    }

    [FatoComBanco]
    public async Task Cancelar_o_pacote_pago_devolve_pelo_estorno_o_nao_usado_com_multa_e_motivo_e_os_horarios_ficam_a_receber_pela_tabela()
    {
        // Dono, 25/11/2026: devolve as sessões não usadas × o preço por sessão; a pessoa pode devolver menos, com motivo (a multa).
        var (a, prof, paciente) = await MontarAsync();
        await using var _a = a;
        (await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m,
            new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        var (pacote, futuros) = await VenderEUsarQuatroAsync(a, prof, paciente, parcelas: 1);
        var chaves = futuros.Select(ServicoDoBalcao.ChaveDoAtendimento).ToList();
        (await a.Banco().Set<Titulo>().CountAsync(t => chaves.Contains(t.ChaveDeOrigem!) && t.CanceladoEm == null)).Should().Be(0, "cobertos pelo pacote, não têm conta");
        var pacotes = a.Servico<IServicoDePacotes>();

        // A recepção só pede (como no cancelamento da consulta paga); quem estorna faz.
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await pacotes.PedirCancelamentoAsync(pacote, "Paciente mudou de cidade")).Sucesso.Should().BeTrue();
        (await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "Paciente mudou de cidade"))).Sucesso.Should().BeFalse("a recepção não estorna");
        (await pacotes.DoPacienteAsync(paciente)).Single().PedidoDeCancelamento.Should().Be("Pedido por Joana Recepção: Paciente mudou de cidade");
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.Agendar]);
        (await pacotes.PedidosDeCancelamentoAsync()).Should().ContainSingle(p => p.PacoteId == pacote && p.PedidoPor == "Joana Recepção");

        var previsto = (await pacotes.PreverCancelamentoAsync(pacote)).Valor!;
        (previsto.Pago, previsto.Usado, previsto.ADevolver, previsto.AindaDevido, previsto.PorSessao, previsto.NaoUsadas).Should().Be((1000m, 400m, 600m, 0m, 100m, 6));
        previsto.FicamSemPacote.Select(x => (x.AgendamentoId, x.Preco)).Should().Equal((futuros[0], (decimal?)280m), (futuros[1], (decimal?)280m));
        previsto.Pagamentos.Should().ContainSingle().Which.Valor.Should().Be(1000m);
        previsto.MotivoDoPedido.Should().Be("Paciente mudou de cidade");

        var demais = await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "Paciente mudou de cidade", 700m));
        (demais.Sucesso, demais.Campo).Should().Be((false, "valor"));
        var semMotivo = await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "Paciente mudou de cidade", 500m));
        (semMotivo.Sucesso, semMotivo.Campo).Should().Be((false, "motivoDoAjuste"));

        var feito = await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "Paciente mudou de cidade", 500m, "Multa de 10% do contrato"));
        feito.Sucesso.Should().BeTrue(feito.Mensagem);
        (await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "De novo"))).Sucesso.Should().BeFalse("não cancela duas vezes");

        var banco = a.Banco();
        var p = await banco.Set<PacoteDoPaciente>().SingleAsync(x => x.Id == pacote);
        (p.CanceladoEm is not null, p.ValorDevolvido, p.MotivoDoAjusteDaDevolucao, p.CancelamentoPedido).Should().Be((true, 500m, "Multa de 10% do contrato", false));
        var movimentos = await banco.Set<Movimento>().Where(m => m.TituloId == p.TituloId).OrderBy(m => m.RegistradoEm).ThenBy(m => m.Valor).ToListAsync();
        movimentos.Sum(m => m.Valor).Should().Be(500m, "entrou 1.000 e voltaram 500");
        movimentos.Should().Contain(m => m.Tipo == TipoDeMovimento.Estorno && m.Valor == -1000m && m.MotivoDoEstorno == "Pacote cancelado: Paciente mudou de cidade");
        var titulo = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == p.TituloId);
        (titulo.Parcelas.Sum(x => x.Valor), titulo.Parcelas.Sum(x => x.Saldo)).Should().Be((500m, 0m), "a conta a receber fica no retido, quitada");
        (await banco.Set<AjusteDeValorDoTitulo>().Where(x => x.TituloId == titulo.Id).Select(x => x.Valor).SingleAsync()).Should().Be(-500m);
        // Decisão do dono (25/11/2026): cancelar o pacote NUNCA desmarca; os horários ficam e passam a particular a receber pela tabela.
        (await banco.Set<Agendamento>().Where(x => futuros.Contains(x.Id)).Select(x => x.Situacao).ToListAsync()).Should().OnlyContain(s => s == SituacaoDoAgendamento.Agendado);
        var previstas = await banco.Set<Titulo>().Include(t => t.Parcelas).Where(t => chaves.Contains(t.ChaveDeOrigem!) && t.CanceladoEm == null).ToListAsync();
        previstas.Select(t => (t.Parcelas.Sum(x => x.Valor), t.Parcelas.Sum(x => x.Saldo))).Should().Equal((280m, 280m), (280m, 280m));
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "agenda.sem-pacote")).Should().Be(2);
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(futuros[0]))!;
        (cobranca.Pacote, cobranca.ValorSugerido).Should().Be((null, 280m), "no dia, a recepção cobra como qualquer particular");
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "pacote.cancelado").Select(r => r.Resumo).SingleAsync())
            .Should().Be("Pacote cancelado: Fisioterapia fictícia · 10 sessões. Pago R$ 1.000,00, usado R$ 400,00 (4 de 10 sessões), devolvido R$ 500,00 pelo estorno (a conta dava R$ 600,00; ajuste: Multa de 10% do contrato); 2 horários ficam sem pacote e passam a ser cobrados à parte");

        var comprovante = (await pacotes.ComprovanteDaDevolucaoAsync(pacote))!;
        (comprovante.Pago, comprovante.Usado, comprovante.Devolvido, comprovante.Usadas, comprovante.DevolvidoPorExtenso).Should().Be((1000m, 400m, 500m, 4, "quinhentos reais"));
        comprovante.Saidas.Should().ContainSingle().Which.Valor.Should().Be(500m);
        comprovante.CpfMascarado.Should().MatchRegex(@"^\*\*\*\.\d{3}\.\d{3}-\*\*$");
    }

    [FatoComBanco]
    public async Task Cancelar_o_pacote_pago_em_parte_nao_devolve_e_o_usado_alem_do_pago_continua_devido()
    {
        var (a, prof, paciente) = await MontarAsync();
        await using var _a = a;
        var (pacote, _) = await VenderEUsarQuatroAsync(a, prof, paciente, parcelas: 4); // entrou só a 1ª parcela (250); usado 400
        var pacotes = a.Servico<IServicoDePacotes>();
        var previsto = (await pacotes.PreverCancelamentoAsync(pacote)).Valor!;
        (previsto.Pago, previsto.ADevolver, previsto.AindaDevido).Should().Be((250m, 0m, 150m));

        (await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(pacote, "Paciente desistiu do tratamento"))).Sucesso.Should().BeTrue();
        var banco = a.Banco();
        var p = await banco.Set<PacoteDoPaciente>().SingleAsync(x => x.Id == pacote);
        var titulo = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.Id == p.TituloId);
        (titulo.Parcelas.Sum(x => x.Valor), titulo.Parcelas.Sum(x => x.Saldo), titulo.Cancelado).Should().Be((400m, 150m, false), "o usado além do pago continua a receber");
        (await banco.Set<Movimento>().CountAsync(m => m.TituloId == p.TituloId && m.Tipo == TipoDeMovimento.Estorno)).Should().Be(0, "nada a devolver, nada estornado");
    }

    /// <summary>v118 (Q11): sem sessão usada, o cancelado devolve a 1ª parcela e não "falta pagar" nada.</summary>
    [FatoComBanco]
    public async Task Pacote_parcelado_cancelado_sem_uso_nao_fica_com_valor_a_pagar()
    {
        var (a, _, paciente) = await MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var incluido = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Retornos fictícios · 5 sessões", TipoDeAgendamento.Consulta, null, 5, 480m, 180));
        incluido.Sucesso.Should().BeTrue(incluido.Mensagem);
        var catalogo = incluido.Valor;
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo, 3, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        (await pacotes.DoPacienteAsync(paciente)).Single().SaldoAPagar.Should().Be(320m);

        var feito = await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(venda.Valor, "Paciente desistiu do tratamento", 160m));
        feito.Sucesso.Should().BeTrue(feito.Mensagem);
        (await pacotes.DoPacienteAsync(paciente)).Single().SaldoAPagar.Should().Be(0m);
    }

    [FatoComBanco]
    public async Task Fluxo_do_pacote_sugere_o_ritmo_de_hoje_troca_feriado_e_conflito_e_marca_as_sessoes_ate_o_saldo_numa_serie()
    {
        // Dono, 26/11/2026 (catálogo de fluxos, onda 1): "Vender pacote + marcar as sessões". Hoje é quinta, 12/11/2026.
        var (a, prof, paciente) = await MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Fisioterapia fictícia · 6 sessões", TipoDeAgendamento.Consulta, null, 6, 600m, 60))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo))).Sucesso.Should().BeTrue();
        var hoje = await MarcarAsync(a, prof, paciente, 15);
        var marcacao = a.Servico<IServicoDaMarcacao>();

        // O ritmo sugerido: o dia de hoje (quinta) e outro da grade a 2–4 dias (segunda), às 15h, com a mesma profissional.
        var ritmo = (await marcacao.RitmoSugeridoAsync(hoje)).Valor!;
        (ritmo.Dias, ritmo.Inicio, ritmo.ProfissionalId, ritmo.APartirDe).Should().BeEquivalentTo((new[] { DayOfWeek.Thursday, DayOfWeek.Monday }, new TimeOnly(15, 0), prof, Hoje.AddDays(1)));

        // Outra paciente na segunda 16/11 às 15h (conflito); sexta 20/11 é feriado (Consciência Negra).
        var outra = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Ocupa", null, new DateOnly(1990, 1, 2),
            RecepcaoNoBancoTests.Cpf("518237467"), SexoDoPaciente.Feminino, "(11) 90000-0007", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(outra, prof, new DateOnly(2026, 11, 16), new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null))).Sucesso.Should().BeTrue();

        var pedido = new PedidoDeSessoes(paciente, prof, [DayOfWeek.Monday, DayOfWeek.Friday], new TimeOnly(15, 0), 10, ritmo.APartirDe, PeloPacote: true);
        var sugestao = (await marcacao.SugerirSessoesAsync(pedido)).Valor!;
        sugestao.Select(x => (x.Data, x.Situacao)).Should().Equal(
            (new DateOnly(2026, 11, 13), SituacaoDaSessaoSugerida.NoRitmo),
            (new DateOnly(2026, 11, 17), SituacaoDaSessaoSugerida.TrocadaPorConflito),
            (new DateOnly(2026, 11, 24), SituacaoDaSessaoSugerida.TrocadaPorFeriado),
            (new DateOnly(2026, 11, 23), SituacaoDaSessaoSugerida.NoRitmo),
            (new DateOnly(2026, 11, 27), SituacaoDaSessaoSugerida.NoRitmo));
        sugestao.Should().HaveCount(5, "o saldo sem horário: 6 sessões menos a de hoje, já marcada");

        var marcadas = await marcacao.MarcarSessoesAsync(pedido);
        marcadas.Sucesso.Should().BeTrue(marcadas.Mensagem);
        marcadas.Valor!.Marcadas.Should().HaveCount(5);
        var banco = a.Banco();
        (await banco.Set<Agendamento>().CountAsync(x => x.SerieId == marcadas.Valor.SerieId)).Should().Be(5);
        (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao == "agenda.sessoes-do-pacote").Select(r => r.Resumo).SingleAsync())
            .Should().Be("5 de 5 sessões marcadas a partir de 13/11/2026 às 15:00; trocadas: 16/11→17/11, 20/11→24/11");
        var dados = a.Servico<CDML.Aplicacao.Financeiro.Dados.IDadosDoFinanceiro>();
        (await PacoteQueCobre.ParaMarcarAsync(dados, paciente, TipoDeAgendamento.Consulta, null, Hoje, default))!.SemHorario.Should().Be(0);
        (await marcacao.MarcarSessoesAsync(pedido)).Mensagem.Should().Be("Todas as sessões do pacote Fisioterapia fictícia · 6 sessões já têm horário.");

        // Um pacote novo do mesmo tipo: o saldo para marcar soma os dois (o antigo, sem sessão sem horário, e as 6 do novo).
        var outroCatalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Fisioterapia fictícia · mais 6", TipoDeAgendamento.Consulta, null, 6, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(paciente, outroCatalogo))).Sucesso.Should().BeTrue();
        (await marcacao.SugerirSessoesAsync(pedido)).Valor!.Should().HaveCount(6, "as 6 do pacote novo");

        // QA de design (26/11/2026): um encaixe fora da grade (07:00, a grade abre às 08:00) não vira palpite: o ritmo usa o horário
        // da grade mais perto no mesmo dia da semana.
        var encaixe = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, prof, Hoje.AddDays(7), new TimeOnly(7, 0), TipoDeAgendamento.Consulta, null,
            Encaixe: true))).Valor!.AgendamentoId;
        (await marcacao.RitmoSugeridoAsync(encaixe)).Valor!.Inicio.Should().Be(new TimeOnly(8, 0));
    }
}
