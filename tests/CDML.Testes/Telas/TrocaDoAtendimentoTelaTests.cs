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
/// v100 (cliente, 01/12/2026): "Trocar atendimento" e "Ajustar valor" na tela, sobre a prévia (o motor de verdade com dados
/// fictícios). A prévia diz "de R$ X para R$ Y" antes de gravar; a recepção troca e, pela ordem do dono de 05/12/2026 (v114),
/// também ajusta o valor (a permissão nasce com a Recepção e o Gerente; o Master tem todas).
/// </summary>
public class TrocaDoAtendimentoTelaTests : ContextoDasTelas
{
    private void VerComoRecepcao() =>
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();

    /// <summary>Um particular de hoje, ainda marcado, com conta (o Master ajusta: não é de pacote) e outro tipo com preço para trocar.</summary>
    private async Task<(AgendamentoNaTela Agendamento, TrocaNaTela Troca, OpcaoDeTroca Outro)> ParticularMarcadoAsync()
    {
        var hoje = Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje;
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(hoje);
        var troca = Services.GetRequiredService<ITrocaDeAtendimentoNaTela>();
        foreach (var a in fila.Itens.Where(i => i.Particular && i.Aberto))
        {
            if (await troca.PrepararAsync(a.AgendamentoId) is { ValorAtual: > 0, Bloqueio: null, BloqueioDoAjuste: null } t
                && t.Opcoes.FirstOrDefault(o => o.Preco is > 0 && o.Preco != t.ValorAtual) is { } outro)
            {
                return (a, t, outro);
            }
        }

        throw new InvalidOperationException("A prévia não tem um particular marcado hoje com conta e outro tipo com preço.");
    }

    [Fact]
    public async Task Trocar_mostra_de_e_para_antes_de_confirmar_e_grava_com_o_tipo_novo()
    {
        var (a, antes, outro) = await ParticularMarcadoAsync();
        var feitos = 0;
        var t = RenderComponent<TrocaDoAtendimento>(p => p.Add(x => x.AgendamentoId, a.AgendamentoId).Add(x => x.OnFeito, () => feitos++));
        Esperar(t, () => t.FindAll("#tr-tipo").Count == 1);
        t.Find("[data-troca-do-atendimento]").GetAttribute("data-troca-do-atendimento").Should().Be("tipo");
        t.FindAll("[data-previa-da-troca]").Should().BeEmpty("sem escolher, não há prévia");

        // Prova negativa: confirmar sem escolher marca o campo e não grava.
        NaFila(t, () => t.Find("[data-acao=confirmar-troca]").Click());
        Esperar(t, () => t.Markup.Contains("Escolha o novo atendimento.", StringComparison.Ordinal));
        feitos.Should().Be(0);

        EscolherNoChip(t, "tr-tipo", outro.Nome);
        Esperar(t, () => t.FindAll("[data-previa-da-troca]").Count == 1);
        var valor = t.Find("[data-valor-da-troca]").TextContent;
        valor.Should().Contain(CDML.Web.Design.Formato.Dinheiro(antes.ValorAtual!.Value)).And.Contain(CDML.Web.Design.Formato.Dinheiro(outro.Preco!.Value));
        t.Find("[data-previa-da-troca]").TextContent.Should().Contain(antes.AtendimentoAtual).And.Contain(outro.Nome);

        NaFila(t, () => t.Find("[data-acao=confirmar-troca]").Click());
        Esperar(t, () => feitos == 1);
        var depois = (await Services.GetRequiredService<ITrocaDeAtendimentoNaTela>().PrepararAsync(a.AgendamentoId))!;
        (depois.TipoAtualId, depois.ValorAtual).Should().Be((outro.TipoId, outro.Preco), "sem pagamento, a conta vai ao preço do tipo novo");
    }

    [Fact]
    public async Task Ajustar_valor_pede_o_motivo_e_sem_ele_nada_muda()
    {
        var (a, antes, _) = await ParticularMarcadoAsync();
        var t = RenderComponent<TrocaDoAtendimento>(p => p.Add(x => x.AgendamentoId, a.AgendamentoId).Add(x => x.SoValor, true));
        Esperar(t, () => t.FindAll("#tr-valor").Count == 1);
        t.Find("[data-troca-do-atendimento]").GetAttribute("data-troca-do-atendimento").Should().Be("valor");

        // O motivo é obrigatório: sem ele, o campo fica marcado e o valor não muda.
        NaFila(t, () => t.Find("[data-acao=confirmar-ajuste]").Click());
        Esperar(t, () => t.Markup.Contains("Escolha o motivo: desconto, cortesia, erro de cadastro ou outro.", StringComparison.Ordinal));
        (await Services.GetRequiredService<ITrocaDeAtendimentoNaTela>().PrepararAsync(a.AgendamentoId))!.ValorAtual.Should().Be(antes.ValorAtual);
    }

    [Fact]
    public async Task A_recepcao_abre_o_ajuste_de_valor_sem_bloqueio()
    {
        // v114 (dono, 05/12/2026): a permissão de ajustar o valor nasce com a Recepção. A recusa de quem não a tem segue provada no
        // banco (TrocaDeAtendimentoNoBancoTests) e na frase do serviço.
        var (a, _, _) = await ParticularMarcadoAsync();
        VerComoRecepcao();
        var t = RenderComponent<TrocaDoAtendimento>(p => p.Add(x => x.AgendamentoId, a.AgendamentoId).Add(x => x.SoValor, true));
        Esperar(t, () => t.FindAll("#tr-valor").Count == 1);
        t.FindAll("[data-troca-bloqueada]").Should().BeEmpty();
    }

    [Fact]
    public async Task Na_recepcao_do_dia_o_detalhe_tem_trocar_e_ajustar_valor_para_o_master_e_para_a_recepcao()
    {
        var (a, _, _) = await ParticularMarcadoAsync();
        string[] AcoesDoDetalhe()
        {
            var t = RenderComponent<RecepcaoDoDia>();
            Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
            NaFila(t, () => NaLista(t, "tr[data-linha]", l => l.TextContent.Contains(a.Paciente, StringComparison.Ordinal)).Click());
            Esperar(t, () => t.FindAll("[data-acao=remarcar]").Count > 0);
            return [.. t.FindAll("[data-acao]").Select(b => b.GetAttribute("data-acao")!)];
        }

        AcoesDoDetalhe().Should().Contain(["trocar-atendimento", "ajustar-valor", TrocaDeFormaNaTela.Chave], "o Master tem todas as permissões");
        VerComoRecepcao();
        AcoesDoDetalhe().Should().Contain(["trocar-atendimento", "ajustar-valor", TrocaDeFormaNaTela.Chave],
            "v114 (ordem do dono de 05/12/2026, que substitui a decisão de 15/11): a recepção troca o atendimento e a forma e nasce ajustando o valor");
    }
}
