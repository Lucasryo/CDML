using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v100, segunda volta (revisão da Qualidade e pedido do Chefe, 02/12/2026), num PostgreSQL de verdade com dados fictícios: a
/// cortesia não se desfaz na chegada nem na remarcação; a troca não reescreve mês fechado; o repasse conta uma vez por atendimento
/// (valor fixo pelo tipo final; percentual sobre o que entrou); a prévia confere o pacote com o tipo novo. Mesmo cenário de
/// <see cref="TrocaDeAtendimentoNoBancoTests"/>: "com preventivo" R$ 250, "sem preventivo" R$ 180.
/// </summary>
public class TrocaDeAtendimentoRegrasNoBancoTests
{
    private static void Gestora(Cenario c) =>
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.AjustarValorDoAtendimento, PermissoesDoParticular.ConfigurarTabelaDoParticular,
            PermissoesDasEspecialidades.Configurar, .. DaRecepcao]);

    [FatoComBanco]
    public async Task Cortesia_nao_se_desfaz_na_chegada_nem_na_remarcacao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();
        var hoje = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        var amanha = await MarcarAsync(c, Hoje.AddDays(1), 9, 0, c.Com);
        foreach (var ag in new[] { hoje, amanha })
        {
            var r = await troca.AjustarValorAsync(ag, 0m, MotivoDoAjusteDeValor.Cortesia, "Campanha fictícia");
            r.Sucesso.Should().BeTrue(r.Mensagem);
            r.Valor!.Cobertura.Should().Be("Cortesia: nada a cobrar.");
        }

        // Na chegada, o particular "sem conta" ganharia a conta pelo preço da tabela: com a cortesia, a conta é a de zero.
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(hoje, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(hoje))!.EmAberto.Should().Be(0m, "cortesia: nada a cobrar no balcão");

        // Na remarcação, a conta segue em zero (nada a receber: o vencimento não importa).
        var remarcou = await a.Servico<IServicoDaAgenda>().RemarcarAsync(amanha, Hoje.AddDays(4), new TimeOnly(10, 0), false);
        remarcou.Sucesso.Should().BeTrue(remarcou.Mensagem);
        var remarcada = await ContaAsync(a, amanha);
        (remarcada.ValorTotal, remarcada.CanceladoEm).Should().Be((0m, (DateTimeOffset?)null));

        foreach (var ag in new[] { hoje, amanha })
        {
            var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
            (await a.Banco().Set<Titulo>().AsNoTracking().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).Select(t => t.ValorTotal).ToListAsync())
                .Should().Equal([0m], "uma conta só, a da cortesia: nenhuma renasce pelo preço da tabela");
        }

        (await TrilhaAsync(a, "titulo.valor-ajustado")).Should().HaveCount(2).And.OnlyContain(t => t.Motivo == "Cortesia: Campanha fictícia");

        // O desconto também vale no balcão: a tabela (R$ 250) não volta a somar na conta ajustada (R$ 200).
        var desconto = await MarcarAsync(c, Hoje, 10, 0, c.Com, c.Outro);
        (await troca.AjustarValorAsync(desconto, 200m, MotivoDoAjusteDeValor.Desconto, null)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(desconto, new ConferenciaDaChegada("(11) 90000-0072", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(desconto))!.EmAberto.Should().Be(200m);
    }

    [FatoComBanco]
    public async Task Desconto_em_horario_sem_conta_vale_no_balcao()
    {
        // O tipo tem preço (R$ 250), mas o horário ficou sem conta (marcado antes do preço ou do balcão configurado).
        var c = await CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        var banco = a.Banco();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        var antiga = await banco.Set<Titulo>().Include(t => t.Parcelas).SingleAsync(t => t.ChaveDeOrigem == chave);
        antiga.Cancelar("Cenário fictício: horário sem conta", new Autor(Guid.NewGuid(), "Gestora Exemplo"), a.Relogio.Agora);
        antiga.LiberarChaveDeOrigem();
        await banco.SaveChangesAsync();

        var r = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(ag, 150m, MotivoDoAjusteDeValor.Desconto, "Campanha fictícia");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await ContaAsync(a, ag)).ValorTotal.Should().Be(150m);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!.EmAberto.Should().Be(150m, "o combinado vale: a tabela (R$ 250) não soma a diferença");
    }

    [FatoComBanco]
    public async Task Troca_em_mes_fechado_e_recusada_e_volta_quando_o_mes_reabre()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var fechamento = FechamentoDeMes.Fechar(2026, 11, a.Relogio.Hoje, new Autor(Guid.NewGuid(), "Gestora Exemplo"), a.Relogio.Agora);
        var banco = a.Banco();
        banco.Add(fechamento);
        await banco.SaveChangesAsync();
        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();

        (await troca.PrepararAsync(ag))!.Bloqueio.Should().Be(ServicoDaTrocaDeAtendimento.FraseDoMesFechado(Hoje));
        var recusa = await troca.TrocarAsync(ag, c.Sem);
        (recusa.Sucesso, recusa.Campo).Should().Be((false, "situacao"));
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).TipoDeAtendimentoId.Should().Be(c.Com, "o RDO e o repasse do mês fechado não mudam");

        // Prova do outro lado: reaberto o mês, a troca volta.
        fechamento.Reabrir("Conferência fictícia", new Autor(Guid.NewGuid(), "Gestora Exemplo"), a.Relogio.Agora);
        await banco.SaveChangesAsync();
        (await troca.TrocarAsync(ag, c.Sem)).Sucesso.Should().BeTrue();
    }

    private static async Task RegraAsync(Cenario c, string nome, TipoDeRepasse tipo, decimal valor)
    {
        var repasses = c.A.Servico<IServicoDeRepasses>();
        var codigo = (await repasses.OpcoesParaRegraAsync()).Procedimentos.First(o => o.Descricao == nome).Codigo;
        var r = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, codigo, tipo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    private static async Task<decimal[]> RepasseAsync(Cenario c, Guid ag)
    {
        (await c.A.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        var previa = (await c.A.Servico<IServicoDeRepasses>().CalcularPreviaAsync(c.Profissional, 2026, 11))!;
        return [.. previa.Producao.Where(l => l.Origem == OrigemDaProducao.Particular && l.AgendamentoId == ag).Select(l => l.Valor)];
    }

    private static async Task<Cenario> ComRegrasAsync(TipoDeRepasse tipo, decimal com, decimal sem)
    {
        var c = await CenarioAsync();
        Gestora(c);
        await RegraAsync(c, "Consulta com preventivo", tipo, com);
        await RegraAsync(c, "Consulta sem preventivo", tipo, sem);
        (await c.A.Servico<IServicoDoBalcao>().AbrirCaixaAsync(c.Gaveta, 100m)).Sucesso.Should().BeTrue();
        return c;
    }

    [FatoComBanco]
    public async Task Valor_fixo_conta_uma_vez_pelo_tipo_final_com_e_sem_pagamento_e_com_a_diferenca_cobrada()
    {
        var c = await ComRegrasAsync(TipoDeRepasse.ValorFixo, 60m, 40m);
        await using var a = c.A;
        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();

        // Trocou antes de pagar: paga o valor novo, um repasse, pelo tipo final.
        var antes = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        (await troca.TrocarAsync(antes, c.Sem)).Sucesso.Should().BeTrue();
        await ChegarEPagarAsync(c, antes, 180m);
        (await RepasseAsync(c, antes)).Should().Equal([40m]);

        // Pagou, trocou para o mais caro e pagou a diferença: dois recibos, um repasse só (o fixo do tipo final no primeiro recibo).
        var depois = await MarcarAsync(c, Hoje, 10, 0, c.Sem, c.Outro);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(depois, new ConferenciaDaChegada("(11) 90000-0072", null, null))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(depois, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 180m)], false, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        (await troca.TrocarAsync(depois, c.Com)).Valor!.AReceber.Should().Be(70m);
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(depois, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 70m)], false, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        var linhas = await RepasseAsync(c, depois);
        linhas.Should().HaveCount(2, "uma linha por recibo, para a conferência");
        linhas.Sum().Should().Be(60m, "o fixo do tipo final (com preventivo) uma vez, não 60 + 60 nem 40 + 60");
    }

    [FatoComBanco]
    public async Task Percentual_e_sobre_o_valor_final_recebido()
    {
        var c = await ComRegrasAsync(TipoDeRepasse.Percentual, 30m, 30m);
        await using var a = c.A;
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Sem);
        await ChegarEPagarAsync(c, ag, 180m);
        (await a.Servico<IServicoDaTrocaDeAtendimento>().TrocarAsync(ag, c.Com)).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(new PagamentoNoBalcao(ag, null, 0m, null, [new ParteInformada(FormaNoBalcao.Dinheiro, 70m)], false, Guid.NewGuid())))
            .Sucesso.Should().BeTrue();
        (await RepasseAsync(c, ag)).Sum().Should().Be(75m, "30% de R$ 250 (180 + a diferença de 70)");
    }

    [FatoComBanco]
    public async Task A_previa_confere_o_pacote_com_o_tipo_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var tipoNovo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Sessão de fisioterapia fictícia", TipoDeAgendamento.Sessao, 30, null, null, null));
        tipoNovo.Sucesso.Should().BeTrue(tipoNovo.Mensagem);
        var fisio = tipoNovo.Valor;
        var pacotes = a.Servico<IServicoDePacotes>();
        var noCatalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Fisioterapia · 10", TipoDeAgendamento.Sessao, null, 10, 900m, 90));
        noCatalogo.Sucesso.Should().BeTrue(noCatalogo.Mensagem);
        var catalogo = noCatalogo.Valor;
        var venda = await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();

        // Marcado na sessão (coberta, sem conta) e trocado para consulta: o pacote não cobre, a prévia diz antes de confirmar.
        var sessao = await MarcarAsync(c, Hoje.AddDays(1), 9, 0, fisio);
        var naoCobre = (await troca.PreverTrocaAsync(sessao, c.Sem)).Valor!;
        (naoCobre.ValorPara, naoCobre.Cobertura).Should().Be((180m, "O pacote Fisioterapia · 10 não cobre o atendimento novo: passa a ser cobrado."));
        (await troca.TrocarAsync(sessao, c.Sem)).Sucesso.Should().BeTrue();
        (await ContaAsync(a, sessao)).ValorTotal.Should().Be(180m);

        // Marcado na consulta (com conta) e trocado para a sessão: o pacote cobre, a prévia já diz, e a conta sai.
        var consulta = await MarcarAsync(c, Hoje.AddDays(1), 11, 0, c.Com);
        var cobre = (await troca.PreverTrocaAsync(consulta, fisio)).Valor!;
        (cobre.ValorPara, cobre.Cobertura).Should().Be(((decimal?)null, "Coberto pelo pacote Fisioterapia · 10: a conta sai."));
        (await ContaAsync(a, consulta)).CanceladoEm.Should().BeNull("a prévia não grava");
        (await troca.TrocarAsync(consulta, fisio)).Sucesso.Should().BeTrue();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(consulta);
        (await a.Banco().Set<Titulo>().AsNoTracking().AnyAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null)).Should().BeFalse("coberto pelo pacote: sem conta");
    }

    /// <summary>
    /// v114 (Qualidade, B3): particular sem conta (tipo sem preço), trocado por outro tipo sem preço, com o "Valor combinado" da tela.
    /// A prévia dizia "para R$ 300,00" e o ato não lançava conta nenhuma. Agora a conta nasce pelo valor combinado, antes e depois
    /// da chegada. Perfil Recepção com as permissões da produção. Prova negativa: sem o valor, não nasce conta (o balcão combina).
    /// </summary>
    [FatoComBanco]
    public async Task Sem_conta_e_sem_preco_no_tipo_novo_a_troca_com_o_valor_combinado_lanca_a_conta_antes_e_depois_da_chegada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var marcacao = a.Servico<IServicoDaMarcacao>();
        var semPrecoA = (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Avaliação sem preço A", TipoDeAgendamento.Consulta, 30, null, null, null))).Valor;
        var semPrecoB = (await marcacao.CriarTipoAsync(new DadosDoTipoDeAtendimento("Avaliação sem preço B", TipoDeAgendamento.Consulta, 30, null, null, null))).Valor;
        CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests.ComoRecepcao(a);
        var marcado = await MarcarAsync(c, Hoje.AddDays(1), 11, 0, semPrecoA);
        var chegou = await MarcarAsync(c, Hoje, 10, 0, semPrecoA, c.Outro);
        var semValor = await MarcarAsync(c, Hoje.AddDays(1), 14, 0, semPrecoA, c.Outro);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(chegou, new ConferenciaDaChegada("(11) 90000-0072", null, null))).Sucesso.Should().BeTrue();
        Task<int> ContasAsync(Guid ag)
        {
            var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
            return a.Banco().Set<Titulo>().AsNoTracking().CountAsync(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null);
        }

        var troca = a.Servico<IServicoDaTrocaDeAtendimento>();
        foreach (var ag in new[] { marcado, chegou })
        {
            (await ContasAsync(ag)).Should().Be(0, "o cenário: sem conta");
            var pede = (await troca.PreverTrocaAsync(ag, semPrecoB)).Valor!;
            (pede.PedeValor, pede.ValorPara).Should().Be((true, (decimal?)null));
            var previa = (await troca.PreverTrocaAsync(ag, semPrecoB, 300m)).Valor!;
            (previa.ValorPara, previa.AReceber).Should().Be((300m, 300m));
            (await ContasAsync(ag)).Should().Be(0, "a prévia não grava");

            var r = await troca.TrocarAsync(ag, semPrecoB, 300m);

            r.Sucesso.Should().BeTrue(r.Mensagem);
            r.Valor!.Cobertura.Should().BeNull("a conta entrou: nada a explicar");
            var conta = await ContaAsync(a, ag);
            (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((300m, 0m), "o ato faz o que a prévia disse");
        }

        var sem = await troca.TrocarAsync(semValor, semPrecoB);
        sem.Sucesso.Should().BeTrue(sem.Mensagem);
        sem.Valor!.Cobertura.Should().Be("Sem preço em Serviços e preços: o valor se combina no balcão.");
        (await ContasAsync(semValor)).Should().Be(0, "sem o valor combinado não nasce conta");
    }
}
