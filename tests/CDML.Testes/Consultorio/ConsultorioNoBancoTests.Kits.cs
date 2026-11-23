using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>Os kits por diagnóstico (dono, 22/11/2026) no banco de verdade: do médico, compartilhados com a clínica, a busca pelo CID e a trilha da aplicação.</summary>
public partial class ConsultorioNoBancoTests
{
    private static IServicoDosKits Kits(AmbienteComBanco a) => a.Servico<IServicoDosKits>();

    private static DadosDoKit Ivas(bool compartilhado) =>
        new("IVAS", ["J06.9"], "Coriza há ___ dias.", ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor, por 3 dias"], "Beber água.", ["Hemograma completo"], 7, compartilhado);

    [FatoComBanco]
    public async Task O_kit_e_do_medico_o_compartilhado_aparece_para_os_colegas_e_a_aplicacao_fica_na_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var criado = await Kits(a).SalvarAsync(null, Ivas(compartilhado: true));
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        (await Kits(a).SalvarAsync(null, new DadosDoKit("Só meu", null, "Texto", null, null, null, null, false))).Sucesso.Should().BeTrue();
        var ruim = await Kits(a).SalvarAsync(null, new DadosDoKit("", null, null, null, null, null, 0, false));
        ruim.Erros.Select(e => e.Campo).Should().BeEquivalentTo(["nome", "retornoEmDias"], "todos os erros de uma vez");
        (await Kits(a).KitsAsync()).Select(k => (k.Nome, k.Meu)).Should().Equal(("IVAS", true), ("Só meu", true));
        (await Kits(a).KitsAsync("j06")).Should().ContainSingle(k => k.Nome == "IVAS", "a busca acha pelo começo do CID");

        OutroDr(c);
        (await Kits(a).KitsAsync()).Select(k => (k.Nome, k.Meu, k.Autor)).Should().Equal([("IVAS", false, "Dra. Ana Exemplo")], "o compartilhado aparece; o só dela, não");
        (await Kits(a).SalvarAsync(criado.Valor, Ivas(false))).Sucesso.Should().BeFalse("só quem criou edita");
        (await Kits(a).ArquivarAsync(criado.Valor)).Sucesso.Should().BeFalse("só quem criou arquiva");

        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Kits(a).RegistrarAplicacaoAsync(id, criado.Valor, PartesDoKit.Nenhuma)).Campo.Should().Be("kit");
        (await Kits(a).RegistrarAplicacaoAsync(id, criado.Valor, PartesDoKit.Evolucao | PartesDoKit.Receita)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "consultorio.kit-aplicado")).Resumo.Should().Contain("evolução, receita").And.Contain("nada emitido");
        (await a.Banco().Set<Prescricao>().CountAsync()).Should().Be(0, "aplicar o kit não emite receita");
        (await a.Banco().Set<PedidoDeExame>().CountAsync()).Should().Be(0, "nem pedido de exame");

        (await Kits(a).ArquivarAsync(criado.Valor)).Sucesso.Should().BeTrue();
        (await Kits(a).KitsAsync()).Select(k => k.Nome).Should().Equal("Só meu");
    }
}
