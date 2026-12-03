using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v109 (dono, 03/12/2026: "precisa acrescentar procedimento"): o pop-out da Recepção do dia sobre a prévia (o motor de verdade com
/// dados fictícios). A lista vem de Serviços e preços; escolhido, o resumo mostra o valor e o que fica a receber no extra; gravado,
/// quem hospeda relê a fila. Prova negativa: acrescentar sem escolher marca o procedimento e não grava; tirar sem motivo também não.
/// </summary>
public class AcrescentarProcedimentoTelaTests : ContextoDasTelas
{
    /// <summary>Um atendimento de hoje que já chegou (ou está em atendimento, ou foi atendido) e ainda não saiu, com procedimentos na tabela.</summary>
    private async Task<(AgendamentoNaTela Agendamento, AcrescimoNaTela Tela)> QuemChegouAsync()
    {
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(hoje);
        var servico = Services.GetRequiredService<IProcedimentosNoBalcaoNaTela>();
        foreach (var a in fila.Itens.Where(i => i.SaiuEm is null
                     && i.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido))
        {
            if (await servico.PrepararAsync(a.AgendamentoId) is { Bloqueio: null, Opcoes.Count: > 0 } t) return (a, t);
        }

        throw new InvalidOperationException("A prévia não tem quem chegou hoje com procedimento na tabela.");
    }

    [Fact]
    public async Task Escolher_mostra_o_valor_e_o_extra_e_acrescentar_grava_sem_escolher_nao()
    {
        var (a, antes) = await QuemChegouAsync();
        var feitos = 0;
        var t = RenderComponent<AcrescentarProcedimento>(p => p.Add(x => x.AgendamentoId, a.AgendamentoId).Add(x => x.OnFeito, () => feitos++));
        Esperar(t, () => t.FindAll("[data-lista-de-escolha=ap-procedimento]").Count == 1);
        t.FindAll("[data-resumo-do-acrescimo]").Should().BeEmpty("sem escolher, não há resumo");

        // Prova negativa: sem escolher, o campo fica marcado e nada é gravado.
        NaFila(t, () => t.Find("[data-acao=confirmar-acrescimo]").Click());
        Esperar(t, () => t.FindAll("#ap-procedimento-erro").Count == 1);
        t.Find("#ap-procedimento-erro").TextContent.Should().Contain("Escolha o procedimento na lista.");
        feitos.Should().Be(0);

        var opcao = antes.Opcoes[0];
        NaFila(t, () => t.Find($"[data-lista-de-escolha=ap-procedimento] [data-valor='{opcao.Id}']").Click());
        Esperar(t, () => t.FindAll("[data-resumo-do-acrescimo]").Count == 1);
        t.Find("[data-valor-do-acrescimo]").TextContent.Should().Contain(CDML.Web.Design.Formato.Dinheiro(opcao.Valor));
        t.Find("[data-fica-a-receber]").TextContent.Should().Contain(CDML.Web.Design.Formato.Dinheiro(opcao.Valor + (antes.ExtraEmAberto ?? 0m)));

        NaFila(t, () => t.Find("[data-acao=confirmar-acrescimo]").Click());
        Esperar(t, () => feitos == 1);
        var depois = (await Services.GetRequiredService<IProcedimentosNoBalcaoNaTela>().PrepararAsync(a.AgendamentoId))!;
        depois.Feitos.Should().Contain(f => f.DaRecepcao && f.Descricao == opcao.Descricao && f.PodeTirar);
        depois.ExtraEmAberto.Should().Be((antes.ExtraEmAberto ?? 0m) + opcao.Valor);
    }

    [Fact]
    public async Task Tirar_pede_o_motivo_e_com_ele_o_extra_desce()
    {
        var (a, antes) = await QuemChegouAsync();
        var servico = Services.GetRequiredService<IProcedimentosNoBalcaoNaTela>();
        var opcao = antes.Opcoes[0];
        (await servico.AcrescentarAsync(a.AgendamentoId, opcao.Id, 1, null, null)).Ok.Should().BeTrue();
        var t = RenderComponent<AcrescentarProcedimento>(p => p.Add(x => x.AgendamentoId, a.AgendamentoId));
        Esperar(t, () => t.FindAll("[data-acao=tirar-acrescido]").Count > 0);

        NaFila(t, () => t.FindAll("[data-acao=tirar-acrescido]")[^1].Click());
        Esperar(t, () => t.FindAll("#ap-motivo-tirar").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-tirar]").Click());
        Esperar(t, () => t.FindAll("#ap-motivo-tirar-erro").Count == 1);
        t.Find("#ap-motivo-tirar-erro").TextContent.Should().Contain("Diga por que vai tirar o procedimento.");

        NaFila(t, () => t.Find("#ap-motivo-tirar").Input("O paciente desistiu (fictício)"));
        NaFila(t, () => t.Find("[data-acao=confirmar-tirar]").Click());
        Esperar(t, () => t.FindAll("#ap-motivo-tirar").Count == 0);
        (await servico.PrepararAsync(a.AgendamentoId))!.ExtraEmAberto.GetValueOrDefault().Should().Be(antes.ExtraEmAberto.GetValueOrDefault());
    }
}
