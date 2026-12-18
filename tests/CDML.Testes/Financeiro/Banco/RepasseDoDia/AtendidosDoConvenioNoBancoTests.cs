using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco.RepasseDoDia;

/// <summary>
/// v122 (A29): a aba Convênios dos Indicadores mostra os atendimentos de convênio do período mesmo sem resposta do convênio
/// (D070: atendido na agenda, pela data do horário). PostgreSQL de verdade, dados inventados.
/// </summary>
public class AtendidosDoConvenioNoBancoTests
{
    [FatoComBanco]
    public async Task Atendido_de_convenio_sem_resposta_entra_na_aba_e_o_particular_nao()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        var hoje = CenarioDoRepasseDoDia.Hoje;
        var convenio = await c.A.Servico<IServicoDeConvenios>().CriarAsync(
            new DadosDoConvenioDeFaturamento(await c.A.ContraparteAsync("Convênio Fictício Beta", TipoDeContraparte.Convenio), "654321", await c.A.CategoriaAsync("1.03")));
        convenio.Sucesso.Should().BeTrue(convenio.Mensagem);
        var doConvenio = await c.AtendidoAsync(hoje.AddDays(-2), 9);
        var outroDoConvenio = await c.AtendidoAsync(hoje.AddDays(-1), 10);
        await c.AtendidoAsync(hoje.AddDays(-1), 11);   // fica particular
        var banco = c.A.Banco();
        await banco.Set<Agendamento>().Where(a => a.Id == doConvenio || a.Id == outroDoConvenio)
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.ConvenioId, (Guid?)convenio.Valor));

        var novembro = await c.A.Servico<IConsultasDoFaturamento>().IndicadoresDosConveniosAsync(new DateOnly(2026, 11, 1), hoje);

        novembro.Convenios.Should().BeEmpty("nenhum convênio respondeu");
        novembro.Atendidos.Should().Equal(new AtendidosDoConvenio(convenio.Valor, "Convênio Fictício Beta", 2, 0));
        novembro.ConveniosNoPeriodo.Should().Be(1, "a aba não conta zero");

        // Prova negativa: em outubro não houve atendimento; a aba fica vazia de verdade.
        var outubro = await c.A.Servico<IConsultasDoFaturamento>().IndicadoresDosConveniosAsync(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31));
        (outubro.Atendidos.Count, outubro.ConveniosNoPeriodo).Should().Be((0, 0));
    }
}
