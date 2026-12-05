using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using G = CDML.Testes.Recepcao.CorrecoesDoGerenteNoBancoTests;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v114: a troca de forma que entra ou sai do convênio COM guia (operadora ANS), pela recepção (sem Recepcao.CorrigirAtendimento),
/// e o pacote na prévia (revisão da Qualidade, B1: a prévia tem de dizer o que o ato faz). Sobre um PostgreSQL de verdade e dados
/// fictícios. Hoje é quinta, 12/11/2026. A consulta com preventivo custa R$ 250 no particular.
/// </summary>
public class TrocaDeFormaComGuiaNoBancoTests
{
    private const string Motivo = "Marcado na forma errada no balcão";

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    private static Task<List<Titulo>> ContasAsync(AmbienteComBanco a, Guid ag)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(ag);
        return a.Banco().Set<Titulo>().AsNoTracking().Include(t => t.Parcelas).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null).ToListAsync();
    }

    private static Task<int> SessoesAsync(AmbienteComBanco a, Guid ag) =>
        a.Banco().Set<ConsumoDePacote>().AsNoTracking().CountAsync(x => x.AgendamentoId == ag && x.DevolvidoEm == null);

    private static async Task VenderPacoteAsync(T.Cenario c)
    {
        G.Gestora(c);
        var pacotes = c.A.Servico<IServicoDePacotes>();
        var catalogo = (await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90))).Valor;
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo))).Sucesso.Should().BeTrue();
        G.Recepcao(c);
    }

    [FatoComBanco]
    public async Task Antes_da_chegada_o_particular_vira_convenio_e_volta_e_a_previa_nao_grava_nada()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await G.ConvenioAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        var servico = a.Servico<IServicoDoAtendimento>();
        var trilhaAntes = await a.Banco().Set<RegistroDeAuditoria>().CountAsync();

        var previa = await servico.PreverTrocaDeFormaAsync(ag, convenio);

        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        (previa.Valor!.ValorDe, previa.Valor.ValorPara, previa.Valor.AReceber, previa.Valor.ADevolver).Should().Be((250m, null, 0m, 0m));
        previa.Valor.Aviso.Should().Contain("a conta a receber do particular sai").And.Contain("guia");
        var lido = await LerAsync(a, ag);
        (lido.ConvenioId, lido.Situacao).Should().Be(((Guid?)null, SituacaoDoAgendamento.Agendado), "a prévia não mexe no agendamento");
        (await ContasAsync(a, ag)).Should().ContainSingle().Which.ValorTotal.Should().Be(250m, "a prévia não mexe na conta");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync()).Should().Be(trilhaAntes, "a prévia não escreve trilha");

        var ida = await servico.TrocarFormaAsync(ag, convenio, null);
        ida.Sucesso.Should().BeTrue(ida.Mensagem);
        lido = await LerAsync(a, ag);
        (lido.ConvenioId, lido.Situacao, lido.ChegouEm).Should().Be(((Guid?)convenio, SituacaoDoAgendamento.Agendado, (DateTimeOffset?)null), "troca sem registrar chegada");
        (await ContasAsync(a, ag)).Should().BeEmpty("no convênio com guia não há conta no balcão");

        var deVolta = await servico.PreverTrocaDeFormaAsync(ag, null);
        (deVolta.Valor!.ValorDe, deVolta.Valor.ValorPara, deVolta.Valor.AReceber).Should().Be((null, 250m, 250m));
        var volta = await servico.TrocarFormaAsync(ag, null, null);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await LerAsync(a, ag)).ConvenioId.Should().BeNull();
        (await ContasAsync(a, ag)).Should().ContainSingle("uma conta só, pelo preço da tabela").Which.ValorTotal.Should().Be(250m);
        (await T.TrilhaAsync(a, ServicoDoAtendimento.AcaoDaFormaAntesDaChegada)).Should().HaveCount(2);
    }

    /// <summary>B1 (a): quem sai do convênio com pacote ativo fica coberto pelo pacote; a prévia não manda cobrar e o ato não lança conta.</summary>
    [FatoComBanco]
    public async Task Do_convenio_para_o_particular_com_pacote_a_previa_diz_coberto_e_nenhuma_conta_entra()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await G.ConvenioAsync(c);
        await VenderPacoteAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        var servico = a.Servico<IServicoDoAtendimento>();
        (await servico.TrocarFormaAsync(ag, convenio, null)).Sucesso.Should().BeTrue();

        var previa = await servico.PreverTrocaDeFormaAsync(ag, null);

        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        (previa.Valor!.ValorPara, previa.Valor.AReceber).Should().Be((null, 0m), "coberto pelo pacote: nada a cobrar");
        previa.Valor.Aviso.Should().Contain("Coberto pelo pacote Consultas · 3 sessões").And.NotContain("será usada agora");
        (await servico.TrocarFormaAsync(ag, null, null)).Sucesso.Should().BeTrue();
        (await ContasAsync(a, ag)).Should().BeEmpty("o pacote cobre: nenhuma conta entra");
        (await SessoesAsync(a, ag)).Should().Be(0, "a sessão só sai no atendimento");
    }

    /// <summary>B1 (b): já atendido pelo convênio, a troca para o particular coberto usa uma sessão no ato, e a prévia avisa antes.</summary>
    [FatoComBanco]
    public async Task Ja_atendido_do_convenio_para_o_particular_com_pacote_a_previa_avisa_que_a_sessao_sai_agora()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var convenio = await G.ConvenioAsync(c);
        await VenderPacoteAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, c.Com);
        var servico = a.Servico<IServicoDoAtendimento>();
        (await servico.TrocarFormaAsync(ag, convenio, null)).Sucesso.Should().BeTrue();
        (await servico.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null))).Sucesso.Should().BeTrue();
        (await servico.MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        var atendido = await LerAsync(a, ag);
        (atendido.Situacao, atendido.Guia).Should().Be((SituacaoDoAgendamento.Atendido, GuiaDoAtendimento.Pendente), "sem guia criada, a forma ainda se troca");
        (await SessoesAsync(a, ag)).Should().Be(0, "convênio não gasta pacote");

        var previa = await servico.PreverTrocaDeFormaAsync(ag, null);

        previa.Valor!.Aviso.Should().Contain("Coberto pelo pacote Consultas · 3 sessões").And.Contain("uma sessão do pacote será usada agora");
        (previa.Valor.ValorPara, previa.Valor.AReceber).Should().Be((null, 0m));
        (await SessoesAsync(a, ag)).Should().Be(0, "a prévia não gasta sessão");
        var r = await servico.TrocarFormaAsync(ag, null, Motivo);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await SessoesAsync(a, ag)).Should().Be(1, "o atendimento já foi feito: a sessão sai no ato da troca");
        (await ContasAsync(a, ag)).Should().BeEmpty();
    }
}
