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
/// v113.3 (defeito da produção, 05/12/2026): em "Corrigir atendimento › Trocar convênio ou particular", passar de particular para um
/// convênio SEM registro ANS (cartão ou assistência) era recusado com "De uma tabela do particular para outra, use Ajustar valor".
/// v113.3: a troca de tabela funciona nos três sentidos (particular → sem ANS, sem ANS → particular, sem ANS → sem ANS), também com
/// o atendimento iniciado ou atendido e já pago: a conta única vai ao preço da tabela nova pela regra da troca de atendimento (v100). Sobre um PostgreSQL de verdade e dados fictícios. A consulta custa R$ 280 no
/// particular e na "assistência igual", R$ 173 no cartão e R$ 320 na assistência; o "cartão sem tabela" não tem preço. O dia do atendimento é quarta, 18/11/2026.
/// Prova negativa: com a recusa antiga de volta (a main 8c6af85a), todos os testes de troca de tabela daqui caem.
/// </summary>
public class TrocaSemAnsNaCorrecaoNoBancoTests
{
    internal static readonly DateOnly Marcacao = new(2026, 11, 12);
    internal static readonly DateOnly Dia = new(2026, 11, 18);
    private const string Motivo = "Marcado na forma errada no balcão";
    private const string Acao = "recepcao.convenio-trocado-pelo-gerente";

    internal static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    internal sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Paciente, Guid Cartao, Guid Assistencia, Guid SemTabela, Guid Igual);

    internal static async Task<Cenario> CenarioAsync()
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
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta em consultório", 280m, de),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (cartão)", 173m, de, null, null, cartao),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (assistência)", 320m, de, null, null, assistencia),
                     new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Consulta (assistência igual)", 280m, de, null, null, igual),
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

    internal static void Recepcao(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());

    private static void Gerente(AmbienteComBanco a) => a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.CorrigirAtendimento], Guid.NewGuid());

    /// <summary>
    /// Marcado na quinta, 12/11, para a quarta, 18/11, e já com a chegada registrada no dia. <paramref name="pagar"/>: recebido no
    /// balcão. <paramref name="fase"/>: para na chegada, ou segue para "em atendimento" (o médico iniciou) ou "atendido".
    /// </summary>
    internal static async Task<Guid> ChegouAsync(Cenario c, Guid? convenio, decimal? pagar = null, SituacaoDoAgendamento fase = SituacaoDoAgendamento.Chegou)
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

    internal static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid id) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == id);

    /// <summary>As contas vivas do atendimento (a chave do balcão): tem de ser uma só, ou nenhuma.</summary>
    internal static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        return a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static Task<List<RegistroDeAuditoria>> TrilhaAsync(AmbienteComBanco a) =>
        a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == Acao).ToListAsync();

    private static string Moeda(decimal v) => Dinheiro.Formatar(v);

    [FatoComBanco]
    public async Task Particular_sem_pagamento_passa_para_o_convenio_sem_ANS_e_a_conta_vai_ao_preco_dele()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null);
        (await ContasAsync(a, id)).Single().ValorTotal.Should().Be(280m);

        var r = await TrocarAsync(c, id, c.Cartao);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await LerAsync(a, id);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Guia).Should().Be(((Guid?)null, (Guid?)c.Cartao, GuiaDoAtendimento.NaoSeAplica), "sem ANS: particular pela tabela dele, sem guia");
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        (conta.ValorTotal, conta.Parcelas.Single().ValorBaixado).Should().Be((173m, 0m));
        (await a.Banco().Set<AjusteDeValorDoTitulo>().CountAsync(x => x.TituloId == conta.Id)).Should().Be(1, "o abatimento fica gravado com o motivo");
        r.Valor.Should().Contain("Passou para a tabela de Cartão Fictício Mais").And.Contain(Moeda(173m)).And.NotContain("guia");
        var trilha = (await TrilhaAsync(a)).Should().ContainSingle().Subject;
        trilha.Resumo.Should().Contain("passou de particular para a tabela de Cartão Fictício Mais").And.NotContain("guia");
        trilha.Motivo.Should().Be(Motivo);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(173m, "o balcão cobra o preço da tabela nova");
    }

    internal static Task<int> RecebimentosAsync(AmbienteComBanco a, Guid id) =>
        a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().CountAsync(x => x.AgendamentoId == id && x.EstornadoEm == null);

    /// <summary>O caso da cliente: o médico já iniciou (ou já atendeu), o particular já pagou os R$ 280, e a forma certa era a assistência.</summary>
    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_de_mesmo_preco_e_nao_ha_nada_a_acertar_em_atendimento() => Ja_pago_passa_para_o_sem_ANS_de_mesmo_preco_e_nao_ha_nada_a_acertarAsync(SituacaoDoAgendamento.EmAtendimento);

    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_de_mesmo_preco_e_nao_ha_nada_a_acertar_atendido() => Ja_pago_passa_para_o_sem_ANS_de_mesmo_preco_e_nao_ha_nada_a_acertarAsync(SituacaoDoAgendamento.Atendido);

    private static async Task Ja_pago_passa_para_o_sem_ANS_de_mesmo_preco_e_nao_ha_nada_a_acertarAsync(SituacaoDoAgendamento fase)
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null, pagar: 280m, fase);

        var r = await TrocarAsync(c, id, c.Igual);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await LerAsync(a, id);
        (depois.Situacao, depois.ConvenioId, depois.TabelaDoConvenioId, depois.Guia).Should().Be((fase, (Guid?)null, (Guid?)c.Igual, GuiaDoAtendimento.NaoSeAplica));
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado), conta.Parcelas.Sum(p => p.Saldo)).Should().Be((280m, 280m, 0m));
        (await RecebimentosAsync(a, id)).Should().Be(1, "o recebimento e o caixa já lançados não mudam");
        conta.Descricao.Should().StartWith("Consulta (assistência igual)", "com o preço igual, a conta passa a dizer a tabela nova");
        r.Valor.Should().Contain("Passou para a tabela de Assistência Fictícia Igual").And.Contain("nada a acertar").And.NotContain("guia");
        (await TrilhaAsync(a)).Should().ContainSingle().Which.Resumo.Should().Contain("passou de particular para a tabela de Assistência Fictícia Igual");
    }

    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_mais_caro_e_fica_a_diferenca_a_receber_em_atendimento() => Ja_pago_passa_para_o_sem_ANS_mais_caro_e_fica_a_diferenca_a_receberAsync(SituacaoDoAgendamento.EmAtendimento);

    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_mais_caro_e_fica_a_diferenca_a_receber_atendido() => Ja_pago_passa_para_o_sem_ANS_mais_caro_e_fica_a_diferenca_a_receberAsync(SituacaoDoAgendamento.Atendido);

    private static async Task Ja_pago_passa_para_o_sem_ANS_mais_caro_e_fica_a_diferenca_a_receberAsync(SituacaoDoAgendamento fase)
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null, pagar: 280m, fase);

        var r = await TrocarAsync(c, id, c.Assistencia);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Assistencia);
        var conta = (await ContasAsync(a, id)).Should().ContainSingle("a conta cresce, não nasce outra").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado), conta.Parcelas.Sum(p => p.Saldo)).Should().Be((320m, 280m, 40m));
        (await RecebimentosAsync(a, id)).Should().Be(1);
        r.Valor.Should().Contain($"falta receber {Moeda(40m)}");
        (await TrilhaAsync(a)).Single().Resumo.Should().Contain($"falta receber {Moeda(40m)}");
    }

    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_mais_barato_e_a_tela_diz_quanto_devolver_sem_devolver_sozinha_em_atendimento() => Ja_pago_passa_para_o_sem_ANS_mais_barato_e_a_tela_diz_quanto_devolver_sem_devolver_sozinhaAsync(SituacaoDoAgendamento.EmAtendimento);

    [FatoComBanco]
    public Task Ja_pago_passa_para_o_sem_ANS_mais_barato_e_a_tela_diz_quanto_devolver_sem_devolver_sozinha_atendido() => Ja_pago_passa_para_o_sem_ANS_mais_barato_e_a_tela_diz_quanto_devolver_sem_devolver_sozinhaAsync(SituacaoDoAgendamento.Atendido);

    private static async Task Ja_pago_passa_para_o_sem_ANS_mais_barato_e_a_tela_diz_quanto_devolver_sem_devolver_sozinhaAsync(SituacaoDoAgendamento fase)
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null, pagar: 280m, fase);

        var r = await TrocarAsync(c, id, c.Cartao);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Cartao);
        var conta = (await ContasAsync(a, id)).Should().ContainSingle().Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((280m, 280m), "a conta não desce abaixo do que foi pago e o dinheiro não se move sozinho");
        (await RecebimentosAsync(a, id)).Should().Be(1, "o recebimento continua: nada foi estornado nem devolvido");
        r.Valor.Should().Contain($"devolver {Moeda(107m)}").And.Contain("Nada foi devolvido sozinho");
        (await TrilhaAsync(a)).Single().Resumo.Should().Contain($"devolver {Moeda(107m)}");
    }

    [FatoComBanco]
    public async Task Ja_pago_e_sem_preco_na_tabela_nova_sem_o_valor_combinado_a_troca_nao_grava_e_nada_muda()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null, pagar: 280m, SituacaoDoAgendamento.EmAtendimento);

        var r = await TrocarAsync(c, id, c.SemTabela);

        // v114: a troca não é mais recusada pela conta; falta só o valor combinado, que a tela da troca de forma pergunta.
        (r.Sucesso, r.Campo).Should().Be((false, "valor"));
        r.Mensagem.Should().Be(ServicoDaTrocaDeAtendimento.FraseDoValorQueFalta("Cartão Fictício Sem Tabela"));
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull("recusada, nada muda");
        (await ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(280m);
        (await TrilhaAsync(a)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Do_sem_ANS_volta_a_particular_e_de_um_sem_ANS_passa_a_outro_com_uma_conta_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, c.Cartao);
        (await ContasAsync(a, id)).Single().ValorTotal.Should().Be(173m);

        var outro = await TrocarAsync(c, id, c.Assistencia);
        outro.Sucesso.Should().BeTrue(outro.Mensagem);
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Assistencia);
        (await ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(320m);

        var volta = await TrocarAsync(c, id, null);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        var depois = await LerAsync(a, id);
        (depois.ConvenioId, depois.TabelaDoConvenioId).Should().Be(((Guid?)null, (Guid?)null));
        (await ContasAsync(a, id)).Should().ContainSingle("uma conta só nas duas trocas").Which.ValorTotal.Should().Be(280m);
        volta.Valor.Should().Contain("Voltou ao particular").And.Contain(Moeda(280m));
        var trilha = await TrilhaAsync(a);
        trilha.Should().HaveCount(2);
        trilha.Select(t => t.Resumo).Should().Contain(x => x.Contains("passou de Cartão Fictício Mais para a tabela de Assistência Fictícia Sul"))
            .And.Contain(x => x.Contains("voltou ao particular (era pela tabela de Assistência Fictícia Sul)"));

        (await TrocarAsync(c, id, null)).Campo.Should().Be("convenio", "é a mesma forma de agora");
    }

    [FatoComBanco]
    public async Task Sem_preco_na_tabela_nova_a_conta_sem_pagamento_sai_e_o_balcao_cobra_pelo_valor_informado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var semPagar = await ChegouAsync(c, null);

        var r = await TrocarAsync(c, semPagar, c.SemTabela);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, semPagar)).TabelaDoConvenioId.Should().Be(c.SemTabela);
        (await ContasAsync(a, semPagar)).Should().BeEmpty("sem preço e sem pagamento, a conta sai: o balcão cobra pelo valor informado");
        r.Valor.Should().Contain("o balcão cobra pelo valor informado");
    }

    [FatoComBanco]
    public async Task O_mes_fechado_continua_travando_a_troca_de_tabela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null);
        var banco = a.Banco();
        banco.Add(FechamentoDeMes.Fechar(2026, 11, new DateOnly(2026, 12, 2), new Autor(Guid.NewGuid(), "Gestora Exemplo"), a.Relogio.Agora));
        await banco.SaveChangesAsync();

        var r = await TrocarAsync(c, id, c.Cartao);

        (r.Sucesso, r.Campo, r.Mensagem).Should().Be((false, "situacao", ServicoDaTrocaDeAtendimento.FraseDoMesFechado(Dia)));
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull();
        (await ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(280m);
    }

    [FatoComBanco]
    public async Task O_atendido_particular_sem_pagamento_tambem_passa_para_o_sem_ANS_sem_guia_pendente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await ChegouAsync(c, null, fase: SituacaoDoAgendamento.Atendido);

        var r = await TrocarAsync(c, id, c.Cartao);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await LerAsync(a, id);
        (depois.Situacao, depois.TabelaDoConvenioId, depois.Guia, depois.MotivoDaGuiaPendente).Should().Be((SituacaoDoAgendamento.Atendido, (Guid?)c.Cartao, GuiaDoAtendimento.NaoSeAplica, (string?)null));
        (await ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(173m);
        r.Valor.Should().NotContain("guia");
    }

    /// <summary>v114 ("da última vez"): a sugestão do Agendar, do encaixe e da chegada é o convênio do último atendimento a que o paciente veio.</summary>
    [FatoComBanco]
    public async Task Da_ultima_vez_devolve_a_assistencia_sem_ANS_de_quem_veio_e_nada_de_quem_so_marcou_ou_veio_particular()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Recepcao(a);
        var pacientes = a.Servico<IServicoDePacientes>();
        (await pacientes.ConvenioDaUltimaVezAsync(c.Paciente)).Should().BeNull("nunca veio");

        a.Relogio.Hoje = Marcacao;
        var soMarcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Dia.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, c.Assistencia));
        soMarcado.Sucesso.Should().BeTrue(soMarcado.Mensagem);
        Recepcao(a);
        (await pacientes.ConvenioDaUltimaVezAsync(c.Paciente)).Should().BeNull("marcado não é ter vindo");

        await ChegouAsync(c, c.Cartao);
        Recepcao(a);
        (await pacientes.ConvenioDaUltimaVezAsync(c.Paciente)).Should().Be(c.Cartao, "veio pela tabela do cartão sem ANS");
    }
}
