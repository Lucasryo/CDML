using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Situacao;
using CDML.Testes.Telas;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Gestao.RecusasDoSistema;

namespace CDML.Testes.Situacao.RecusasVisiveis;

/// <summary>
/// v114 (Bloco 3i), Gestão › Auditoria › Recusas na tela (bUnit, sobre a prévia): vazio diz que não há; com recusas, o total de
/// hoje, um bloco por dia com a frase, as vezes, o motivo, o perfil, a tela, o campo e a operação; nunca quem foi. Dados fictícios.
/// </summary>
public class RecusasTelaTests : ContextoDasTelas
{
    private IServicoDasRecusas Recusas => Services.GetRequiredService<IServicoDasRecusas>();

    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-resumo-das-recusas]").Count == 1);
        return t;
    }

    [Fact]
    public void Sem_recusa_diz_que_nao_ha_e_a_visao_mora_na_porta_da_auditoria()
    {
        var t = Abrir();
        t.Markup.Should().Contain("Nenhuma recusa no período");
        t.Find("[data-numero=hoje]").TextContent.Should().Be("0");
        t.Find("[data-porta=auditoria]").Should().NotBeNull();
    }

    [Fact]
    public async Task Um_bloco_por_dia_com_a_frase_as_vezes_o_motivo_e_onde()
    {
        var relogio = Services.GetRequiredService<IRelogio>();
        var hoje = relogio.Hoje;
        var q = relogio.Agora.AddHours(-1);
        RecusaVista V(DateOnly dia, string motivo, string frase, string campo, string perfil, long vezes) =>
            RecusaVista.De(new RecusaOuvida(dia, motivo, frase, campo, "ServicoDoBalcao.ReceberAsync", perfil, q), "/recepcao") with { Vezes = vezes, UltimaVez = q.AddMinutes(10) };
        await Recusas.SomarAsync([
            V(hoje, "Sem permissão", "Você não tem permissão para registrar recebimentos. Peça ao gestor para liberar.", "", "Recepção", 4),
            V(hoje, "Regra", "O caixa \"…\" está fechado: abra o seu caixa antes de lançar em dinheiro.", "conta", "Recepção", 1),
            V(hoje.AddDays(-1), "Regra", "Informe o valor.", "valor", "Financeiro", 2),
        ]);

        var t = Abrir();

        t.Find("[data-numero=hoje]").TextContent.Should().Be("5");
        t.Find("[data-numero=periodo]").TextContent.Should().Be("7");
        t.FindAll("[data-dia-das-recusas]").Should().HaveCount(2);
        var deHoje = t.Find($"[data-dia-das-recusas='{hoje:yyyy-MM-dd}']");
        deHoje.QuerySelector("[data-vezes-no-dia]")!.TextContent.Should().Contain("5 vezes").And.Contain("2 frases diferentes");
        var linhas = deHoje.QuerySelectorAll("[data-recusa]");
        linhas[0].QuerySelector("[data-frase]")!.TextContent.Should().StartWith("Você não tem permissão para registrar recebimentos");
        linhas[0].QuerySelector("[data-vezes]")!.TextContent.Should().Be("4 vezes");
        linhas[0].QuerySelector("[data-motivo]")!.TextContent.Should().Be("Sem permissão");
        linhas[1].QuerySelector("[data-onde]")!.TextContent.Should().Contain("Recepção").And.Contain("/recepcao").And.Contain("campo conta").And.Contain("ServicoDoBalcao.ReceberAsync");
        t.Find("[data-privacidade]").TextContent.Should().Contain("nunca se guarda quem");
    }
}
