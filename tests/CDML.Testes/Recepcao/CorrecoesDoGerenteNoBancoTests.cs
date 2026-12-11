using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"): as correções do gerente, num PostgreSQL de verdade, com dados fictícios.
/// Hoje é quinta, 12/11/2026, 10h. A consulta com preventivo custa R$ 250 no particular. A recepção não corrige; o gerente
/// corrige com motivo, e tudo fica na trilha.
/// </summary>
public class CorrecoesDoGerenteNoBancoTests
{
    private const string Motivo = "Registrado por engano no balcão";

    private static void Gerente(T.Cenario c) =>
        c.A.Usuario.Entrar("Gerente Exemplo", [.. T.DaRecepcao, .. CorrecoesDoGerenteNaLinha.Permissoes], Guid.NewGuid());

    internal static void Recepcao(T.Cenario c) => c.A.Usuario.Entrar("Joana Recepção", T.DaRecepcao, Guid.NewGuid());

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    private static Task<List<Titulo>> ContasVivasAsync(AmbienteComBanco a, Guid ag)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        return a.Banco().Set<Titulo>().AsNoTracking().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static async Task ChegarAsync(T.Cenario c, Guid ag) =>
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();

    internal static async Task<Guid> ConvenioAsync(T.Cenario c)
    {
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoFaturamento.Configurar, .. T.DaRecepcao]);
        var contraparte = await c.A.ContraparteAsync("Convênio Ômega Exemplo", TipoDeContraparte.Convenio);
        var criado = await c.A.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765499", await c.A.CategoriaAsync("1.03")));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        Recepcao(c);
        return criado.Valor;
    }

    [FatoComBanco]
    public async Task A_chegada_fora_do_prazo_so_o_gerente_desfaz_e_com_motivo()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        await ChegarAsync(c, ag);
        a.Relogio.Hoje = T.Hoje.AddDays(1); // M2 (v118): a recepção desfaz no mesmo dia da chegada; no outro, só o gerente
        var servico = a.Servico<IServicoDoAtendimento>();

        (await servico.DesfazerChegadaAsync(ag)).Campo.Should().Be("prazo", "a recepção só desfaz no dia da chegada");
        var semPermissao = await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerChegada, ag, Motivo));
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao), "a recepção não tem Recepcao.CorrigirSituacao");

        Gerente(c);
        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerChegada, ag, "  "))).Campo.Should().Be("motivo");
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Chegou, "sem motivo nada muda");

        var r = await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerChegada, ag, Motivo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var lido = await LerAsync(a, ag);
        (lido.Situacao, lido.ChegouEm).Should().Be((SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null));
        (await T.TrilhaAsync(a, "recepcao.chegada-desfeita-pelo-gerente")).Should().ContainSingle().Which.Motivo.Should().Be(Motivo);
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta prevista do particular continua, uma só");
    }

    [FatoComBanco]
    public async Task A_falta_de_ontem_so_o_gerente_desfaz()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await T.MarcarAsync(c, T.Hoje, 9, 0, c.Com);
        var servico = a.Servico<IServicoDoAtendimento>();
        (await servico.RegistrarFaltaAsync(ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = T.Hoje.AddDays(1);

        (await servico.DesfazerFaltaAsync(ag)).Sucesso.Should().BeFalse("a recepção só desfaz a falta de hoje");
        Gerente(c);
        var r = await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerFalta, ag, Motivo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta que a falta cancelou volta, uma só").Which.ValorTotal.Should().Be(250m);
        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.DesfazerFalta, ag, Motivo))).Sucesso.Should().BeFalse("já não é falta");
    }

    [FatoComBanco]
    public async Task O_dia_feito_fora_do_sistema_fica_atendido_um_por_um_com_trilha_e_o_dia_futuro_e_recusado()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var primeiro = await T.MarcarAsync(c, T.Hoje, 9, 0, c.Com);
        var segundo = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Sem, c.Outro);
        var cancelado = await T.MarcarAsync(c, T.Hoje, 14, 0, c.Sem, c.Outro);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(cancelado, "Paciente desistiu")).Sucesso.Should().BeTrue();
        var amanha = await T.MarcarAsync(c, T.Hoje.AddDays(1), 9, 0, c.Com);
        await ChegarAsync(c, primeiro);
        var servico = a.Servico<IServicoDoAtendimento>();

        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, Motivo)).Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        Gerente(c);
        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, null)).Campo.Should().Be("motivo");
        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje.AddDays(1), Motivo)).Campo.Should().Be("dia");
        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, amanha, Motivo))).Sucesso.Should().BeFalse("o que ainda não aconteceu não se marca atendido");

        var dia = await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, Motivo);
        dia.Sucesso.Should().BeTrue(dia.Mensagem);
        dia.Valor!.Marcados.Should().Be(2, string.Join(" | ", dia.Valor.Recusas));
        dia.Valor.Recusas.Should().BeEmpty();
        foreach (var id in new[] { primeiro, segundo })
        {
            var lido = await LerAsync(a, id);
            (lido.Situacao, lido.AtendidoForaDoSistema).Should().Be((SituacaoDoAgendamento.Atendido, true));
            (await ContasVivasAsync(a, id)).Should().ContainSingle("a conta do particular continua para o balcão receber");
        }

        (await LerAsync(a, cancelado)).Situacao.Should().Be(SituacaoDoAgendamento.Cancelado, "o cancelado não muda");
        (await LerAsync(a, amanha)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado);
        (await T.TrilhaAsync(a, "recepcao.atendido-fora-do-sistema")).Should().HaveCount(2).And.OnlyContain(x => x.Motivo == Motivo);
        (await servico.CorrigirDiaAsync(c.Profissional, T.Hoje, Motivo)).Campo.Should().Be("profissional", "não sobrou ninguém para marcar");
    }

    [FatoComBanco]
    public async Task Depois_da_chegada_o_particular_vira_convenio_sem_conta_e_volta_a_particular_com_uma_conta_so()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await ConvenioAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        await ChegarAsync(c, ag);
        var servico = a.Servico<IServicoDoAtendimento>();
        Gerente(c);

        (await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, Motivo, null))).Campo.Should().Be("convenio", "já é particular");
        var ida = await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, Motivo, convenio));
        ida.Sucesso.Should().BeTrue(ida.Mensagem);
        (await LerAsync(a, ag)).ConvenioId.Should().Be(convenio);
        (await ContasVivasAsync(a, ag)).Should().BeEmpty("no convênio não há conta do particular");

        var volta = await servico.CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, "O plano não cobre", null));
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await LerAsync(a, ag)).ConvenioId.Should().BeNull();
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("uma conta só, pelo preço da tabela").Which.ValorTotal.Should().Be(250m);
        (await T.TrilhaAsync(a, "recepcao.convenio-trocado-pelo-gerente")).Should().HaveCount(2);
    }

    [FatoComBanco]
    public async Task Com_recebimento_o_particular_vira_convenio_o_recibo_fica_e_a_tela_diz_quanto_devolver()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await ConvenioAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        await T.ChegarEPagarAsync(c, ag, 250m);
        Gerente(c);

        var r = await a.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, Motivo, convenio));
        // v114 (ordem do dono, 05/12/2026): o recebimento não trava mais a troca. A conta fica no que foi recebido, o recibo fica e
        // nada se devolve sozinho: a frase diz quanto devolver no caixa.
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor.Should().Contain("devolver").And.Contain("250,00").And.Contain("Nada foi devolvido sozinho");
        (await LerAsync(a, ag)).ConvenioId.Should().Be(convenio);
        var conta = (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta já recebida continua, no valor recebido").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((250m, 250m));
        (await T.TrilhaAsync(a, "recepcao.convenio-trocado-pelo-gerente")).Should().ContainSingle();
    }

    internal static void Gestora(T.Cenario c) => c.A.Usuario.Entrar("Renata Gestora",
        [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar, PermissoesDoFaturamento.Configurar, .. T.DaRecepcao]);

    [FatoComBanco]
    public async Task Fora_do_sistema_o_particular_marcado_antes_do_preco_ganha_a_conta_que_a_chegada_daria()
    {
        // Revisão da Qualidade: "fora do sistema" pula a chegada, que é onde a conta que faltou nasce. Sem isto, ficava atendido sem conta.
        var c = await T.CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var semPreco = (await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Avaliação sem preço", TipoDeAgendamento.Consulta, 30, null, null, null))).Valor;
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, semPreco);
        (await ContasVivasAsync(a, ag)).Should().BeEmpty("marcado antes de existir o preço");
        var preco = await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(
            new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, null, "Avaliação sem preço", 90m, new DateOnly(2026, 1, 1), TipoDeAtendimentoId: semPreco));
        preco.Sucesso.Should().BeTrue(preco.Mensagem);
        Gerente(c);

        var r = await a.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, ag, Motivo));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, ag)).Situacao.Should().Be(SituacaoDoAgendamento.Atendido);
        (await ContasVivasAsync(a, ag)).Should().ContainSingle("a conta nasce pelo preço vigente, uma só").Which.ValorTotal.Should().Be(90m);
    }

    [FatoComBanco]
    public async Task Atendimento_coberto_por_pacote_passa_para_convenio_e_o_pacote_nao_gasta_sessao()
    {
        // v114 (Chefe, 05/12/2026): o pacote deixou de travar a troca de forma. Convênio não gasta pacote: a sessão já baixada volta
        // (ServicoDoAtendimento.MotivoDaSessaoNaTroca) e, depois da troca, nenhuma sessão sai no atendido.
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await ConvenioAsync(c);
        Gestora(c);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo))).Sucesso.Should().BeTrue();
        Recepcao(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        await ChegarAsync(c, ag);
        Gerente(c);

        var r = await a.Servico<IServicoDoAtendimento>().CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.TrocarConvenio, ag, Motivo, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, ag)).ConvenioId.Should().Be(convenio);
        (await ContasVivasAsync(a, ag)).Should().BeEmpty("convênio não tem conta no balcão");
        (await T.TrilhaAsync(a, "recepcao.convenio-trocado-pelo-gerente")).Should().ContainSingle();
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ConsumoDePacote>().AsNoTracking().CountAsync(x => x.AgendamentoId == ag && x.DevolvidoEm == null)).Should().Be(0, "convênio não gasta sessão do pacote");
    }
}
