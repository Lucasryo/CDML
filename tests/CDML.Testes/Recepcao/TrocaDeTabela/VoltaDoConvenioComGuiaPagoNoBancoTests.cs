using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao.TrocaDeTabela;

/// <summary>
/// v118 (achado Q9 da Qualidade): particular pago, passa para a operadora (devolver tudo) e depois para a assistência sem ANS. A linha
/// seguia mandando devolver tudo; certo é a diferença para o preço novo. Dados fictícios: particular R$ 280, assistência R$ 173.
/// </summary>
public class VoltaDoConvenioComGuiaPagoNoBancoTests
{
    private const string Motivo = "Marcado na forma errada no balcão";

    [FatoComBanco]
    public async Task Da_operadora_para_a_assistencia_o_devolver_e_so_a_diferenca_e_ao_particular_nao_ha_o_que_devolver()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        var servico = a.Servico<IServicoDoAtendimento>();
        var ida = await servico.TrocarFormaAsync(id, c.Operadora, Motivo);
        ida.Sucesso.Should().BeTrue(ida.Mensagem);
        ida.Valor!.ADevolver.Should().Be(280m);

        var previa = await servico.PreverTrocaDeFormaAsync(id, c.Assistencia);
        (previa.Valor!.ValorPara, previa.Valor.ADevolver).Should().Be((173m, 107m));
        var volta = await servico.TrocarFormaAsync(id, c.Assistencia, Motivo);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        (await ADevolverAsync(a, id)).Should().Be(107m, "a conta passa a mandar devolver só a diferença");
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 280m), "a conta não desce abaixo do recebido");

        var particular = await servico.TrocarFormaAsync(id, null, Motivo);
        particular.Sucesso.Should().BeTrue(particular.Mensagem);
        (await ADevolverAsync(a, id)).Should().Be(0m);
    }

    /// <summary>Q10: o pop-out do extra diz quanto a clínica deve ao paciente.</summary>
    [FatoComBanco]
    public async Task O_acrescentar_procedimento_avisa_o_que_a_clinica_deve_ao_paciente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        var balcao = a.Servico<IServicoDosProcedimentosNoBalcao>();
        (await balcao.PrepararAsync(id))!.ADevolverAoPaciente.Should().Be(0m);

        var troca = await a.Servico<IServicoDoAtendimento>().TrocarFormaAsync(id, c.Assistencia, Motivo);
        troca.Sucesso.Should().BeTrue(troca.Mensagem);
        (await balcao.PrepararAsync(id))!.ADevolverAoPaciente.Should().Be(107m);
    }

    /// <summary>Notas da revisão do Q9: os mesmos passos antes da chegada e com a consulta já atendida.</summary>
    [FatoComBanco]
    public Task Antes_da_chegada_a_volta_tambem_devolve_so_a_diferenca() => VoltaAsync(atendido: false);

    [FatoComBanco]
    public Task Ja_atendido_a_volta_tambem_devolve_so_a_diferenca() => VoltaAsync(atendido: true);

    private static async Task VoltaAsync(bool atendido)
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var id = await MarcarAsync(c, null);
        var servico = a.Servico<IServicoDoAtendimento>();
        if (atendido) await ChegarAsync(c, id);
        await ReceberAsync(c, id, new ParteInformada(FormaNoBalcao.Dinheiro, 280m));
        if (atendido) (await servico.MarcarAtendidoAsync(id)).Sucesso.Should().BeTrue();

        var ida = await servico.TrocarFormaAsync(id, c.Operadora, Motivo);
        ida.Sucesso.Should().BeTrue(ida.Mensagem);
        var volta = await servico.TrocarFormaAsync(id, c.Assistencia, Motivo);
        volta.Sucesso.Should().BeTrue(volta.Mensagem);

        (await ADevolverAsync(a, id)).Should().Be(107m);
        (await ContaUnicaAsync(a, id)).Should().Be((280m, 280m));
    }

    private static async Task<decimal> ADevolverAsync(AmbienteComBanco a, Guid id)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(id);
        var contas = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            a.Banco().Set<CDML.Dominio.Financeiro.Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null));
        return contas.Single().ADevolver ?? 0m;
    }
}
