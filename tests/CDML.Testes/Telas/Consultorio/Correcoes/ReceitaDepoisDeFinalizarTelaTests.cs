using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v118 (M6, errei-e-agora): o médico esqueceu a receita e já finalizou. A aba Receita vazia oferecia só "Nenhuma receita"; agora
/// tem "Emitir receita", que abre o Novo documento já no paciente e com Receita marcada (o documento sai sem atendimento, com a
/// data deste). No atendimento aberto a receita se escreve ali mesmo, então o botão não aparece. Prévia, dados fictícios.
/// </summary>
public class ReceitaDepoisDeFinalizarTelaTests : ContextoDasTelas
{
    public ReceitaDepoisDeFinalizarTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    [Fact]
    public async Task Na_aba_receita_vazia_do_finalizado_emitir_receita_abre_o_novo_documento_com_receita_marcada()
    {
        var fila = await Servico.FilaAsync();
        var linhas = fila.Linhas.Where(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando).ToList();
        var id = (await Servico.IniciarAsync(linhas[0].AgendamentoId)).Id!.Value;

        var aberto = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(aberto, () => aberto.FindAll("[data-acao=gerar-receita]").Count == 1);
        aberto.FindAll("[data-acao=emitir-receita-depois]").Should().BeEmpty("no atendimento aberto a receita se escreve ali mesmo");

        (await Servico.FinalizarAsync(id, new EvolucaoInformada(null, null, null, "Evolução fictícia sem receita.", null))).Resultado.Ok.Should().BeTrue();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-receita-vazia]").Count == 1);
        t.Find("[data-receita-vazia]").TextContent.Should().Contain("Nenhuma receita neste atendimento.");
        t.FindAll("[data-grade-de-opcoes=nd-tipo]").Should().BeEmpty("o Novo documento só abre no clique");

        NaFila(t, () => t.Find("[data-acao=emitir-receita-depois]").Click());
        // A grade recolhe depois da escolha: a linha "Documento · Receita" (data-escolhido) prova o tipo já marcado.
        Esperar(t, () => t.FindAll("[data-escolhido=nd-tipo]").Count == 1
            || t.FindAll("[data-grade-de-opcoes=nd-tipo] [data-valor=receita][aria-checked=true]").Count == 1);
        if (t.FindAll("[data-escolhido=nd-tipo]").Count == 1) t.Find("[data-escolhido=nd-tipo] .escolhido__valor").TextContent.Should().Be("Receita");
        t.Markup.Should().Contain(linhas[0].Paciente, "o fluxo já começa no paciente deste atendimento");
    }
}
