using Bunit;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// Modelos de evolução no fluxo REAL do médico (pedido do dono, 06/12; revisão do PR #24), na tela do Atendimento sobre a prévia (o
/// motor de verdade sobre dados fictícios): com a PA e o pulso de hoje já gravados (v116: os campos de sinais saíram da
/// evolução; a medida chega gravada), usa o modelo "Consulta de rotina", os sinais de hoje entram nas
/// lacunas deles, o F2 vai à primeira lacuna que sobrou, finalizar com lacuna em aberto abre "Conferir antes de assinar", e com o
/// texto completo finaliza direto. Prova negativa (feita): sem os sinais de hoje no uso, ou sem a lacuna na conferência, cai.
/// </summary>
public class ModeloDaEvolucaoNoFluxoDoMedicoTests : ContextoDasTelas
{
    public ModeloDaEvolucaoNoFluxoDoMedicoTests() => VerComoProfissional();

    private NavigationManager Nav => Services.GetRequiredService<NavigationManager>();

    [Fact]
    public async Task O_medico_mede_usa_o_modelo_completa_as_lacunas_e_so_finaliza_direto_sem_lacuna()
    {
        var perguntas = ResponderSimATudo();
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var linha = (await consultorio.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var iniciado = await consultorio.IniciarAsync(linha.AgendamentoId);
        iniciado.Ok.Should().BeTrue(iniciado.Mensagem);
        // 1. A medida de hoje (PA 130×84 e pulso 72) já está gravada neste atendimento; o painel "Sinais de hoje" a mostra.
        (await consultorio.SalvarEvolucaoAsync(iniciado.Id!.Value, new CDML.Aplicacao.Consultorio.EvolucaoInformada(null, null,
            new CDML.Aplicacao.Consultorio.SinaisVitais(130, 84, 72, null, null, null), null, null))).Ok.Should().BeTrue();
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, iniciado.Id!.Value));
        Esperar(t, () => t.FindAll("[data-usar-modelo]").Count == 1);
        Esperar(t, () => t.FindAll("[data-sinais-de-hoje] [data-sinal]").Count >= 2);

        // 2. Usa o modelo da própria médica: os sinais de hoje entram nas lacunas deles; o resto fica lacuna e o cursor vai à primeira.
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(""));
        NaFila(t, () => t.Find("#at-modelo-evolucao").Click());
        Esperar(t, () => t.FindAll("[data-opcao^='texto:']").Any(o => o.TextContent.Contains("Consulta de rotina", StringComparison.Ordinal)));
        NaFila(t, () => t.FindAll("[data-opcao^='texto:']").First(o => o.TextContent.Contains("Consulta de rotina", StringComparison.Ordinal)).Click());
        Esperar(t, () => (t.Find("[data-campo-evolucao]").GetAttribute("value") ?? string.Empty).StartsWith("Queixa:", StringComparison.Ordinal));
        var usado = t.Find("[data-campo-evolucao]").GetAttribute("value")!;
        usado.Should().Contain("PA: 130/84 mmHg · FC: 72 bpm", "o medido hoje neste atendimento entra no lugar da lacuna");
        Esperar(t, () => t.FindAll("[data-lacunas-a-completar]").Count == 1);
        t.Find("[data-lacunas-a-completar]").TextContent.Should().Be("4 lacunas a completar");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto.Contains("2 preenchidas com os sinais de hoje", StringComparison.Ordinal));
        JSInterop.VerifyInvoke("cdmlEscrita.proximaLacuna").Arguments.Should().Equal("at-texto", true, false);

        // 3. Completa só a queixa e tenta finalizar: a lacuna que sobrou vira aviso antes da pergunta (o texto é do médico: só avisa).
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(usado.Replace("Queixa: ___", "Queixa: cefaleia há dois dias", StringComparison.Ordinal)));
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        Esperar(t, () => t.FindAll("[data-conferir-antes-de-assinar] [data-aviso=ModeloSemPreencher]").Count >= 1);
        perguntas.Should().BeEmpty("a conferência vem antes de perguntar se finaliza");
        NaFila(t, () => t.Find("[data-conferir-antes-de-assinar] [data-aviso=ModeloSemPreencher] [data-acao=ir-ao-trecho]").Click());
        Nav.Uri.Should().NotEndWith("/consultorio", "voltar ao trecho não finaliza");

        // 4. Completa tudo: finaliza direto, sem a conferência das lacunas.
        const string Completo = "Queixa: cefaleia há dois dias\nExame físico: sem alterações\nPA: 130/84 mmHg · FC: 72 bpm\nConduta: analgésico simples\nRetorno: 30 dias";
        NaFila(t, () => t.Find("[data-campo-evolucao]").Input(Completo));
        t.FindAll("[data-lacunas-a-completar]").Should().BeEmpty("sem lacuna, nada a completar");
        NaFila(t, () => t.Find("[data-acao=finalizar]").Click());
        t.WaitForAssertion(() => Nav.Uri.Should().EndWith("/consultorio"), Prazo);
        perguntas.Should().Equal("Finalizar o atendimento?");
    }
}
