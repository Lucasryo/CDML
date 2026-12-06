using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Portal;

/// <summary>
/// v115, revisão de concorrência: o orçamento só muda ao sair de Aberto, e a situação é a marca de versão. A recusa no portal e a
/// conversão na recepção leram o mesmo orçamento em aberto; a que grava depois não grava por cima da outra. Prova negativa: sem
/// <c>IsConcurrencyToken</c> na situação, a segunda gravação passa e o orçamento convertido vira recusado (ou o contrário).
/// </summary>
public partial class OrcamentoNoPortalNoBancoTests
{
    [FatoComBanco]
    public async Task Recusa_no_portal_carregada_antes_da_conversao_na_recepcao_nao_grava_por_cima()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var orcamento = await OrcamentoAsync(c, c.Ana);
        (await a.Servico<IServicoDoOrcamentoNoPortal>().EnviarAsync(orcamento)).Sucesso.Should().BeTrue();

        // O paciente leu o envio e o orçamento em aberto; a recepção converte no meio (o envio não muda: só o orçamento).
        await using var doPaciente = a.Banco();
        var envio = await doPaciente.Set<EnvioDoOrcamento>().SingleAsync();
        var o = await doPaciente.Set<OrcamentoDoParticular>().SingleAsync(x => x.Id == orcamento);
        await using (var daRecepcao = a.Banco())
        {
            var mesmo = await daRecepcao.Set<OrcamentoDoParticular>().SingleAsync(x => x.Id == orcamento);
            mesmo.ConverterEmPacote(Guid.NewGuid(), Hoje, a.Relogio.Agora);
            await daRecepcao.SaveChangesAsync();
        }

        envio.Recusar(o, "Achei caro", Hoje, a.Relogio.Agora, null).Should().BeTrue();
        var gravar = () => doPaciente.SaveChangesAsync();
        await gravar.Should().ThrowAsync<DbUpdateConcurrencyException>("a conversão já tirou o orçamento de Aberto");
        var gravado = await a.Banco().Set<OrcamentoDoParticular>().AsNoTracking().SingleAsync(x => x.Id == orcamento);
        gravado.Situacao.Should().Be(SituacaoDoOrcamento.Convertido);
        (await a.Banco().Set<EnvioDoOrcamento>().AsNoTracking().SingleAsync()).RecusadoEm.Should().BeNull("o envio e o orçamento gravam juntos ou nada");
    }

    [FatoComBanco]
    public async Task Conversao_na_recepcao_carregada_antes_da_recusa_no_portal_volta_com_a_frase_de_conflito()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var orcamento = await OrcamentoAsync(c, c.Ana);
        var link = (await a.Servico<IServicoDoOrcamentoNoPortal>().EnviarAsync(orcamento)).Valor!;

        // A recepção leu o orçamento em aberto; o paciente recusa pelo portal no meio; a conversão chega depois.
        await using var daRecepcao = a.Banco();
        var o = await daRecepcao.Set<OrcamentoDoParticular>().SingleAsync(x => x.Id == orcamento);
        (await a.Servico<IServicoDoOrcamentoNoPortal>().RecusarAsync(c.Ana, link.Token, null, null)).Sucesso.Should().BeTrue();
        o.ConverterEmPacote(Guid.NewGuid(), Hoje, a.Relogio.Agora);
        var gravar = () => daRecepcao.SaveChangesAsync();
        await gravar.Should().ThrowAsync<DbUpdateConcurrencyException>("a recusa do paciente já tirou o orçamento de Aberto");
        (await a.Banco().Set<OrcamentoDoParticular>().AsNoTracking().SingleAsync(x => x.Id == orcamento)).Situacao.Should().Be(SituacaoDoOrcamento.Recusado);

        // Pelo serviço, com a lista já relida, a recepção ouve a regra (nada é gravado).
        var depois = await a.Servico<IServicoDaRecepcaoV8A>().RecusarOrcamentoAsync(orcamento);
        (depois.Sucesso, depois.Motivo).Should().Be((false, MotivoDaFalha.Regra));
    }
}
