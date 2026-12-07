using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Recepcao.ReceberNoBalcao;

namespace CDML.Testes.Telas;

/// <summary>
/// Teste de uso 01/12. U4: o receber da chegada com o resumo à direita, a forma em 1 clique e o que falta já preenchido.
/// U5: na lista do dia só um "Chegou" é botão cheio, o da linha de agora ou da próxima. Cada um com a prova negativa.
/// </summary>
public class ReceberDivididoEChegouTests : ContextoDasTelas
{
    private async Task<IRenderedComponent<Tela>> AbrirAsync(bool aoLado)
    {
        var marta = (await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(Services.GetRequiredService<IRelogio>().Hoje))
            .Itens.Single(a => a.Paciente == "Marta Coelho Dias");
        var t = RenderComponent<Tela>(p => p.Add(x => x.AgendamentoId, marta.AgendamentoId).Add(x => x.Embutido, true).Add(x => x.ResumoAoLado, aoLado)
            .Add(x => x.RotuloDaAcao, total => $"Receber {total} e registrar chegada").Add(x => x.RotuloDoCancelar, "Só registrar a chegada"));
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-pe-do-receber] button").Count > 0);
        return t;
    }

    [Fact]
    public async Task U4_resumo_e_receber_a_direita_e_dividir_em_um_clique_com_o_que_falta()
    {
        var t = await AbrirAsync(aoLado: true);
        t.FindAll("[data-acao=dividir]").Should().ContainSingle("a Marta da prévia é particular com preço");
        t.FindAll("[data-lado-do-receber] [data-resumo=total]").Should().ContainSingle("o resumo mora à direita");
        t.FindAll(".balcao-receber__campos [data-resumo]").Should().BeEmpty("e não se repete à esquerda");
        t.FindAll("[data-lado-do-receber] [data-pe-do-receber] [data-acao=receber]").Should().ContainSingle("o Receber fica logo embaixo do resumo");

        NaFila(t, () => t.Find("[data-acao=dividir]").Click());
        Esperar(t, () => t.FindAll("[data-dividir]").Count == 1);
        t.FindAll("[data-usar][aria-pressed=true]").Should().BeEmpty("LQ7: o Dividir começa sem forma ligada (era PIX e dinheiro, um palpite)");
        t.Find("[data-falta]").TextContent.Should().Be("Escolha as formas: toque em cada uma que a pessoa usa.");
        t.Find("[data-acao=receber]").GetAttribute("data-leva-a").Should().Be("[data-dividir]", "nota 1 da Qualidade: sem forma no Dividir, o Receber trava e diz o porquê");
        foreach (var ligada in t.FindAll("[data-usar][aria-pressed=true]").Select(b => b.GetAttribute("data-usar")).ToList())
            NaFila(t, () => t.Find($"[data-usar={ligada}]").Click());
        t.FindAll("[data-usar][aria-pressed=true]").Should().BeEmpty();

        var primeira = t.FindAll("[data-usar]")[0].GetAttribute("data-usar")!;
        NaFila(t, () => t.Find($"[data-usar={primeira}]").Click());
        t.Find($"[data-usar={primeira}]").GetAttribute("aria-pressed").Should().Be("true", "um clique liga a forma (era caixa de marcar + digitar)");
        t.Find("[data-falta]").TextContent.Should().Be("As formas fecham o total.", "a forma ligada já vem com o que falta");
        t.FindAll($"[data-lado-do-receber] [data-resumo=forma-{primeira}]").Should().ContainSingle("cada forma usada aparece no resumo");

        NaFila(t, () => t.Find($"[data-usar={primeira}]").Click());
        t.Find("[data-falta]").TextContent.Should().Be("Escolha as formas: toque em cada uma que a pessoa usa.", "prova negativa: desligada, a forma deixa de contar e nenhuma fica ligada");
    }

    [Fact]
    public async Task U4_sem_o_lado_o_embutido_continua_como_antes()
    {
        var t = await AbrirAsync(aoLado: false);
        t.FindAll("[data-lado-do-receber]").Should().BeEmpty("prova negativa: Agendar e os outros hospedeiros não mudam");
        if (t.FindAll("[data-acao=receber]").Count == 1) t.FindAll("[data-receber-embutido] [data-resumo=total]").Should().ContainSingle();
    }

    private static AgendamentoNaTela Linha(string nome, int hora) => new(
        Guid.NewGuid(), Guid.NewGuid(), nome, null, Guid.NewGuid(), "Dra. Teste", new DateOnly(2026, 11, 12), new TimeOnly(hora, 0), new TimeOnly(hora, 30),
        CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta, null, null, false, default, null, null, null, null, default, null, null, null, null, null, 0);

    [Fact]
    public void U5_um_Chegou_cheio_so_o_da_linha_de_agora_ou_da_proxima()
    {
        var nove = Linha("Ana Teste", 9); var dez = Linha("Bia Teste", 10); var onze = Linha("Caio Teste", 11);
        var itens = new[] { nove, dez, onze };
        RotulosDaRecepcao.ChegadaEmDestaque(itens, new TimeOnly(9, 50), _ => true).Should().Be(dez.AgendamentoId, "às 09:50, a de 10:00 é a de agora");
        RotulosDaRecepcao.ChegadaEmDestaque(itens, new TimeOnly(9, 5), _ => true).Should().Be(nove.AgendamentoId);
        RotulosDaRecepcao.ChegadaEmDestaque(itens, new TimeOnly(9, 50), a => a != dez).Should().Be(nove.AgendamentoId,
            "quem já chegou não conta: das que restam, a mais perto de agora");
        RotulosDaRecepcao.ChegadaEmDestaque(itens, new TimeOnly(9, 50), _ => false).Should().BeNull("prova negativa: ninguém para chegar, nenhum cheio");
    }

    [Fact]
    public void U5_na_tela_so_um_Chegou_e_principal()
    {
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-acao-rapida=chegada]").Count > 1);
        t.FindAll("[data-acao-rapida=chegada].botao--principal").Should().ContainSingle("uma ação principal por vista");
        t.FindAll("[data-acao-rapida=chegada].botao--secundario").Should().NotBeEmpty("prova negativa: os outros existem, em contorno");
    }
}
