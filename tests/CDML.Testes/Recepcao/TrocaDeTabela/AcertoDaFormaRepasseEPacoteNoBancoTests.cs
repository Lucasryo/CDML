using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114 (Chefe, 05/12/2026): o que a troca de forma faz com o repasse já fechado e com a sessão de pacote. Repasse fechado não trava:
/// na troca de tabela é só o aviso (o percentual segue a devolução registrada no caixa); na ida para operadora, com regra de valor
/// fixo, o que foi repassado sai como ajuste no próximo repasse. A sessão de pacote que o atendimento gastou volta ao pacote.
/// O mesmo cenário de <see cref="AcertoDaFormaNoBancoTests"/> (assistência sem ANS, perfil Recepção do catálogo), dados fictícios.
/// </summary>
public class AcertoDaFormaRepasseEPacoteNoBancoTests
{
    /// <summary>Particular pago (R$ 280), atendido, com o repasse de novembro fechado em 02/12 pela regra dada.</summary>
    private static async Task<Guid> AtendidoComRepasseFechadoAsync(Cenario c, TipoDeRepasse tipo, decimal valor)
    {
        var a = c.A;
        ComoGestora(a);
        var regra = await a.Servico<IServicoDeRepasses>().IncluirRegraAsync(new NovaRegraDeRepasse(c.Profissional, null, null, tipo, valor, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        ComoGestora(a);
        var atendido = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        var quemRecebe = await a.ContraparteAsync("Dra. Exemplo Delta", CDML.Dominio.Cadastros.TipoDeContraparte.Profissional);
        var fechou = await a.Servico<IServicoDeRepasses>().FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10), quemRecebe));
        fechou.Sucesso.Should().BeTrue(fechou.Mensagem);
        (await a.Banco().Set<ItemDaProducaoNoFechamento>().AsNoTracking().Where(i => i.AgendamentoId == id).SumAsync(i => i.Valor))
            .Should().Be(tipo == TipoDeRepasse.Percentual ? 280m * valor / 100m : valor);
        ComoRecepcao(a);
        return id;
    }

    private static Task<int> AjustesAsync(AmbienteComBanco a) => a.Banco().Set<AjusteDeRepasse>().AsNoTracking().CountAsync();

    [FatoComBanco]
    public async Task Com_o_repasse_fechado_a_troca_de_tabela_nao_trava_so_avisa_e_nao_lanca_ajuste()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendidoComRepasseFechadoAsync(c, TipoDeRepasse.Percentual, 30m);

        var previa = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: false);
        previa.AvisoDoRepasse.Should().Be("O repasse de Dra. Exemplo Delta deste atendimento já foi fechado e não se refaz aqui: a devolução, quando registrada no caixa, abate o repasse do próximo mês.");

        var feito = await TabelaAsync(c, id, c.Assistencia, "Assistência Fictícia Delta", gravar: true);

        (feito.ADevolver, feito.AvisoDoRepasse).Should().Be((107m, previa.AvisoDoRepasse));
        (await LerAsync(a, id)).TabelaDoConvenioId.Should().Be(c.Assistencia, "o repasse fechado não trava a troca");
        (await AjustesAsync(a)).Should().Be(0, "o percentual segue o dinheiro: quem abate é a devolução ligada ao atendimento");
        (await a.Banco().Set<ItemDaProducaoNoFechamento>().AsNoTracking().Where(i => i.AgendamentoId == id).SumAsync(i => i.Valor)).Should().Be(84m, "fechado é fechado");
    }

    [FatoComBanco]
    public async Task Com_o_repasse_fechado_por_valor_fixo_a_ida_para_operadora_tira_o_repassado_como_ajuste_no_proximo_repasse()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await AtendidoComRepasseFechadoAsync(c, TipoDeRepasse.ValorFixo, 60m);

        var previa = await ParaConvenioAsync(c, id, gravar: false);
        previa.AvisoDoRepasse.Should().Be("O repasse de Dra. Exemplo Delta deste atendimento já foi fechado: a diferença (−R$ 60,00) entra como ajuste no repasse de 12/2026.");
        (await AjustesAsync(a)).Should().Be(0, "a prévia não grava");

        var feito = await ParaConvenioAsync(c, id, gravar: true);

        feito.ADevolver.Should().Be(280m);
        (await LerAsync(a, id)).ConvenioId.Should().Be(c.Operadora);
        var ajuste = await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().SingleAsync();
        (ajuste.Ano, ajuste.Mes, ajuste.Valor).Should().Be((2026, 12, -60m));
        ajuste.Motivo.Should().Contain("de particular para convênio");
        (await a.Banco().Set<ItemDaProducaoNoFechamento>().AsNoTracking().Where(i => i.AgendamentoId == id).SumAsync(i => i.Valor)).Should().Be(60m, "fechado é fechado");
    }

    [FatoComBanco]
    public async Task A_sessao_de_pacote_que_o_atendimento_gastou_volta_ao_pacote_na_ida_para_operadora()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoGestora(a);
        var pacotes = a.Servico<IServicoDePacotes>();
        var noCatalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 5", TipoDeAgendamento.Consulta, null, 5, 900m, 90));
        noCatalogo.Sucesso.Should().BeTrue(noCatalogo.Mensagem);
        var venda = await pacotes.VenderAsync(new VendaDePacote(c.Paciente, noCatalogo.Valor));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        ComoRecepcao(a);
        var id = await MarcarAsync(c, null);
        (await ContasAsync(a, id)).Should().BeEmpty("coberto pelo pacote: sem conta");
        await ChegarAsync(c, id);
        ComoGestora(a);
        var atendido = await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(id);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        (await a.Banco().Set<ConsumoDePacote>().AsNoTracking().SingleAsync(x => x.AgendamentoId == id)).DevolvidoEm.Should().BeNull("a sessão foi gasta");
        ComoRecepcao(a);

        var previa = await ParaConvenioAsync(c, id, gravar: false);
        previa.Cobertura.Should().Be("Convênio: sem conta no balcão. A sessão do pacote volta ao pacote.");
        (await a.Banco().Set<ConsumoDePacote>().AsNoTracking().SingleAsync(x => x.AgendamentoId == id)).DevolvidoEm.Should().BeNull("a prévia não grava");

        var feito = await ParaConvenioAsync(c, id, gravar: true);

        feito.Cobertura.Should().Be(previa.Cobertura);
        var consumo = await a.Banco().Set<ConsumoDePacote>().AsNoTracking().SingleAsync(x => x.AgendamentoId == id);
        consumo.DevolvidoEm.Should().NotBeNull("a sessão voltou ao pacote");
        consumo.MotivoDaDevolucao.Should().StartWith(ServicoDaTrocaDeAtendimento.OrigemDoConvenio);
        (await LerAsync(a, id)).ConvenioId.Should().Be(c.Operadora);
    }

    /// <summary>
    /// Qualidade (N1): recebido no balcão e sem conta viva ligada ao atendimento (a conta perdeu a chave), a ida para a operadora
    /// diz o que devolver pelo líquido do balcão, igual à prévia da troca de forma da Recepção.
    /// </summary>
    [FatoComBanco]
    public async Task Recebido_no_balcao_sem_conta_viva_a_ida_para_a_operadora_manda_devolver_o_liquido_do_balcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        var banco = a.Banco();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        var conta = await banco.Set<Titulo>().SingleAsync(t => t.ChaveDeOrigem == chave);
        banco.Entry(conta).Property(nameof(Titulo.ChaveDeOrigem)).CurrentValue = null;
        await banco.SaveChangesAsync();
        (await ContasAsync(a, id)).Should().BeEmpty("o cenário: sem conta viva ligada ao atendimento");

        var previa = await ParaConvenioAsync(c, id, gravar: false);

        (previa.Convenio, previa.Pago, previa.ADevolver).Should().Be((true, 280m, 280m));
        previa.Cobertura.Should().Contain("devolver R$ 280,00 ao paciente");
    }
}
