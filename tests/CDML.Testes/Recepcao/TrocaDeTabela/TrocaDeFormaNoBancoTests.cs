using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeTabela.TrocaSemAnsNaCorrecaoNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca passa a valer a qualquer instante, sem o chegou ou após o chegou"): a troca da FORMA do atendimento
/// num caminho só, no cenário da cliente: convênio principal SEM ANS (assistência: particular pela tabela dela), perfil Recepção com as
/// permissões de produção (SEM Recepcao.CorrigirAtendimento), antes da chegada, em atendimento e já pago. Sobre um PostgreSQL de
/// verdade e dados fictícios. A consulta custa R$ 280 no particular, R$ 173 no cartão e R$ 320 na assistência; o "cartão sem tabela"
/// não tem preço. Marcado na quinta, 12/11/2026, para a quarta, 18/11/2026.
/// Prova negativa: com a regra antiga de volta (o domínio recusando antes da chegada, ou o serviço exigindo CorrigirAtendimento),
/// os testes daqui caem.
/// </summary>
public class TrocaDeFormaNoBancoTests
{
    private const string Motivo = "Marcado na forma errada no balcão";

    private static IServicoDoAtendimento Servico(T.Cenario c)
    {
        T.Recepcao(c.A); // a recepção de produção: marca, registra chegada e recebe; não tem a correção do gerente
        return c.A.Servico<IServicoDoAtendimento>();
    }

    private static async Task<Guid> MarcadoAsync(T.Cenario c, Guid? convenio)
    {
        T.Recepcao(c.A);
        c.A.Relogio.Hoje = T.Marcacao;
        var r = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, T.Dia, new TimeOnly(10, 0), TipoDeAgendamento.Consulta, convenio));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    private static Task<List<RegistroDeAuditoria>> TrilhaAsync(AmbienteComBanco a, string acao) =>
        a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == acao).ToListAsync();

    [FatoComBanco]
    public async Task Antes_da_chegada_a_recepcao_ve_o_valor_novo_e_troca_para_a_assistencia_sem_registrar_chegada()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await MarcadoAsync(c, null);
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Assistencia);

        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor.Should().BeEquivalentTo(new PreviaDaForma("particular", "Assistência Fictícia Sul", 280m, 320m, 0m, 320m, 0m, false, null));
        var antes = await T.LerAsync(a, id);
        (antes.TabelaDoConvenioId, antes.Situacao).Should().Be(((Guid?)null, SituacaoDoAgendamento.Agendado), "a prévia não grava nada");
        (await T.ContasAsync(a, id)).Single().ValorTotal.Should().Be(280m, "a prévia não mexe na conta");

        var r = await servico.TrocarFormaAsync(id, c.Assistencia, null);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await T.LerAsync(a, id);
        (depois.ConvenioId, depois.TabelaDoConvenioId, depois.Situacao, depois.ChegouEm).Should()
            .Be(((Guid?)null, (Guid?)c.Assistencia, SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null), "troca a forma e não registra chegada");
        (await T.ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Which.ValorTotal.Should().Be(320m);
        r.Valor!.Feito.Should().Contain("Passou para a tabela de Assistência Fictícia Sul").And.Contain(Dinheiro.Formatar(320m));
        var trilha = (await TrilhaAsync(a, ServicoDoAtendimento.AcaoDaFormaAntesDaChegada)).Should().ContainSingle().Subject;
        trilha.Resumo.Should().Contain("Antes da chegada").And.Contain("passou de particular para a tabela de Assistência Fictícia Sul");
        a.Relogio.Hoje = T.Dia;
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(id))!.ValorSugerido.Should().Be(320m, "o balcão já cobra pela tabela da assistência antes de receber");
    }

    [FatoComBanco]
    public async Task Antes_da_chegada_a_assistencia_volta_ao_particular_e_a_conta_acompanha()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await MarcadoAsync(c, c.Assistencia);
        (await T.ContasAsync(a, id)).Single().ValorTotal.Should().Be(320m);

        var r = await Servico(c).TrocarFormaAsync(id, null, null);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull();
        (await T.ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(280m);
        r.Valor.Should().BeEquivalentTo(new { De = "Assistência Fictícia Sul", Para = "particular", ValorDe = 320m, ValorPara = 280m, AReceber = 280m });
    }

    /// <summary>O caso da cliente: o médico já iniciou, o particular já pagou os R$ 280 e a forma certa era outra. A recepção resolve, com motivo.</summary>
    [FatoComBanco]
    public async Task Em_atendimento_e_pago_a_recepcao_troca_com_motivo_e_a_tela_diz_quanto_devolver()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await T.ChegouAsync(c, null, 280m, SituacaoDoAgendamento.EmAtendimento);
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Cartao);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        (previa.Valor!.ValorDe, previa.Valor.ValorPara, previa.Valor.Pago, previa.Valor.AReceber, previa.Valor.ADevolver).Should().Be((280m, 173m, 280m, 0m, 107m));
        previa.Valor.Aviso.Should().Contain("Nada é devolvido sozinho");

        var semMotivo = await servico.TrocarFormaAsync(id, c.Cartao, "  ");
        (semMotivo.Sucesso, semMotivo.Campo).Should().Be((false, "motivo"), "depois da chegada o motivo é obrigatório");
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull("sem motivo nada muda");

        var r = await servico.TrocarFormaAsync(id, c.Cartao, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var depois = await T.LerAsync(a, id);
        (depois.TabelaDoConvenioId, depois.Situacao).Should().Be(((Guid?)c.Cartao, SituacaoDoAgendamento.EmAtendimento));
        var conta = (await T.ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        conta.Parcelas.Sum(p => p.ValorBaixado).Should().Be(280m, "o recebimento não se apaga nem se devolve sozinho");
        (await T.RecebimentosAsync(a, id)).Should().Be(1);
        r.Valor!.Feito.Should().Contain("devolver " + Dinheiro.Formatar(107m));
        (await TrilhaAsync(a, ServicoDoAtendimento.AcaoDaFormaDepoisDaChegada)).Should().ContainSingle().Which.Motivo.Should().Be(Motivo);
    }

    [FatoComBanco]
    public async Task Chegou_e_pago_passa_para_a_assistencia_mais_cara_e_fica_a_diferenca_a_receber()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await T.ChegouAsync(c, null, 280m);
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Assistencia);
        (previa.Valor!.ValorPara, previa.Valor.Pago, previa.Valor.AReceber, previa.Valor.ADevolver).Should().Be((320m, 280m, 40m, 0m));

        var r = await servico.TrocarFormaAsync(id, c.Assistencia, Motivo);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var conta = (await T.ContasAsync(a, id)).Should().ContainSingle().Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((320m, 280m));
        r.Valor!.Feito.Should().Contain("falta receber " + Dinheiro.Formatar(40m));
    }

    [FatoComBanco]
    public async Task Conta_ajustada_a_mao_a_previa_avisa_que_o_preco_da_tabela_nova_entra_no_lugar()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await T.ChegouAsync(c, null);
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, PermissoesDaRecepcao.AjustarValorDoAtendimento]);
        var ajuste = await a.Servico<IServicoDaTrocaDeAtendimento>().AjustarValorAsync(id, 200m, MotivoDoAjusteDeValor.Desconto, "Campanha fictícia");
        ajuste.Sucesso.Should().BeTrue(ajuste.Mensagem);
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Assistencia);

        (previa.Valor!.ValorDe, previa.Valor.ValorPara).Should().Be((200m, 320m));
        previa.Valor.Aviso.Should().Contain("ajustado à mão para " + Dinheiro.Formatar(200m)).And.Contain(Dinheiro.Formatar(320m));
        (await servico.TrocarFormaAsync(id, c.Assistencia, Motivo)).Sucesso.Should().BeTrue();
        (await T.ContasAsync(a, id)).Should().ContainSingle().Which.ValorTotal.Should().Be(320m);
    }

    /// <summary>
    /// v114 (ordem do dono): já pago e a tabela nova sem preço não recusa mais. A prévia pede o valor combinado; sem ele a troca não
    /// grava (campo "valor"); com ele, a mesma conta vai ao valor combinado e fica a diferença a receber.
    /// </summary>
    [FatoComBanco]
    public async Task Ja_pago_e_tabela_sem_preco_a_recepcao_informa_o_valor_combinado_e_fica_a_diferenca_a_receber()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await T.ChegouAsync(c, null, pagar: 280m, SituacaoDoAgendamento.EmAtendimento);
        var servico = Servico(c);

        var semValor = await servico.PreverTrocaDeFormaAsync(id, c.SemTabela);
        (semValor.Sucesso, semValor.Valor!.PedeValor, semValor.Valor.ValorPara, semValor.Valor.Pago).Should().Be((true, true, (decimal?)null, 280m));
        semValor.Valor.Aviso.Should().Contain("informe o valor combinado");
        var recusa = await servico.TrocarFormaAsync(id, c.SemTabela, Motivo);
        (recusa.Sucesso, recusa.Campo).Should().Be((false, "valor"));
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().BeNull("sem o valor, nada muda");

        var comValor = await servico.PreverTrocaDeFormaAsync(id, c.SemTabela, 300m);
        (comValor.Valor!.PedeValor, comValor.Valor.ValorDe, comValor.Valor.ValorPara, comValor.Valor.AReceber, comValor.Valor.ADevolver).Should().Be((true, 280m, 300m, 20m, 0m));
        var r = await servico.TrocarFormaAsync(id, c.SemTabela, Motivo, 300m);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Feito.Should().Contain("falta receber");
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.SemTabela);
        var conta = (await T.ContasAsync(a, id)).Should().ContainSingle("uma conta só").Subject;
        (conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((300m, 280m));
        (await T.RecebimentosAsync(a, id)).Should().Be(1, "o recebimento continua");
    }

    [FatoComBanco]
    public async Task Tabela_sem_preco_a_previa_pede_o_valor_e_a_troca_sem_pagamento_segue()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await MarcadoAsync(c, null);
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.SemTabela);

        (previa.Sucesso, previa.Valor!.PedeValor, previa.Valor.ValorPara).Should().Be((true, true, (decimal?)null));
        (await servico.TrocarFormaAsync(id, c.SemTabela, null)).Sucesso.Should().BeTrue();
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.SemTabela);
        (await T.ContasAsync(a, id)).Should().BeEmpty("sem preço na tabela: a conta sai e o balcão cobra pelo valor informado");
    }

    [FatoComBanco]
    public async Task Mesma_forma_cancelado_e_sem_permissao_recusam_e_nada_muda()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await MarcadoAsync(c, c.Assistencia);
        var servico = Servico(c);

        var mesma = await servico.PreverTrocaDeFormaAsync(id, c.Assistencia);
        (mesma.Sucesso, mesma.Campo).Should().Be((false, "convenio"));

        a.Usuario.Entrar("Pessoa Só Leitura", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        var semPermissao = await a.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, null, null);
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));

        T.Recepcao(a);
        (await a.Servico<IServicoDaAgenda>().CancelarAsync(id, "Paciente desistiu")).Sucesso.Should().BeTrue();
        var cancelado = await Servico(c).TrocarFormaAsync(id, null, null);
        (cancelado.Sucesso, cancelado.Campo).Should().Be((false, "situacao"));
        (await T.LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Assistencia);
        (await TrilhaAsync(a, ServicoDoAtendimento.AcaoDaFormaAntesDaChegada)).Should().BeEmpty();
    }

    /// <summary>
    /// Qualidade (revisão de dd2c87bd, B1): antes da chegada, sem pagamento, a conta prevista que o financeiro parcelou. A prévia promete o
    /// valor novo; o ato tem de cumprir (antes, a prevista de sempre não mexia em conta parcelada e a conta ficava no valor velho).
    /// </summary>
    [FatoComBanco]
    public async Task Antes_da_chegada_a_conta_parcelada_pelo_financeiro_acompanha_o_valor_que_a_previa_prometeu()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var id = await MarcadoAsync(c, null);
        var prevista = (await T.ContasAsync(a, id)).Should().ContainSingle().Subject;
        a.Usuario.Entrar("Renata Gestora", UsuarioFalso.TodasAsPermissoes, Guid.NewGuid());
        (await a.Servico<IServicoDeTitulos>().CancelarAsync(prevista.Id, "Refeita em duas parcelas (fictício)")).Sucesso.Should().BeTrue();
        var banco = a.Banco();
        // A cancelada solta a chave (como o financeiro faz ao refazer a conta), e a parcelada entra com ela.
        await banco.Set<Titulo>().Where(t => t.Id == prevista.Id).ExecuteUpdateAsync(x => x.SetProperty(t => t.ChaveDeOrigem, t => t.ChaveDeOrigem + ":cancelado:teste"));
        banco.Add(Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Consulta parcelada (fictícia)", null, await a.CategoriaAsync("1.01"), T.Marcacao,
            [new ParcelaPlanejada(140m, T.Dia, T.Dia), new ParcelaPlanejada(140m, T.Dia.AddDays(30), T.Dia.AddDays(30))], null, null, OrigemDoTitulo.Atendimento,
            new Autor(Guid.NewGuid(), "Financeiro Exemplo"), a.Relogio.Agora, ServicoDoBalcao.ChaveDoAtendimento(id)));
        await banco.SaveChangesAsync();
        var servico = Servico(c);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Cartao);
        (previa.Valor!.ValorDe, previa.Valor.ValorPara).Should().Be((280m, 173m));
        var r = await servico.TrocarFormaAsync(id, c.Cartao, null);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var conta = (await T.ContasAsync(a, id)).Should().ContainSingle("a mesma conta, nunca duas").Subject;
        conta.ValorTotal.Should().Be(173m, "o ato cumpre o que a prévia mostrou");
        conta.Parcelas.OrderBy(p => p.Numero).Select(p => p.Valor).Should().Equal(140m, 33m);
        r.Valor!.Feito.Should().Contain(Dinheiro.Formatar(173m)).And.NotContain("continua em");
    }
}
