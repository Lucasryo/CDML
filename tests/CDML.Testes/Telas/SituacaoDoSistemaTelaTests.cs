using Bunit;
using CDML.Web.Moldura;
using CDML.Web.Situacao;
using CDML.Web.Telas.Gestao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v113, Situação do sistema na tela (bUnit): os quatro números, a fila do banco com aviso, a tabela por tela (as mais lentas
/// primeiro, com "ver todas") e o estado sem medidas. A visão mora na porta Auditoria. Números fictícios.
/// </summary>
public class SituacaoDoSistemaTelaTests : ContextoDasTelas
{
    private sealed class RetratoFixo(RetratoDoSistema retrato) : ISituacaoDoSistema
    {
        public RetratoDoSistema Retrato() => retrato;
    }

    private static readonly DateTimeOffset Subiu = new(2026, 12, 4, 11, 0, 0, TimeSpan.Zero);

    private static RetratoDoSistema Retrato(BancoAgora banco, IReadOnlyList<TempoDeResposta> telas) => new(
        Subiu, Subiu.AddHours(3), "1.0.0+abc1234", 7, 12, 2, 9, banco, 5, 1, 412, 0,
        telas.Count == 0 ? null : new TempoDeResposta("Todas as telas", 120, 85, 640, 2300, 3), telas,
        [new TempoDeResposta("/", 10, 30, 60, 90, 0)], [new MedidorBruto("kestrel.active_connections", 9)], ConsultasLentas: 3, PedidosComFalha: 2);

    private IRenderedComponent<PainelDaSituacao> Abrir(RetratoDoSistema retrato)
    {
        Services.AddSingleton<ISituacaoDoSistema>(new RetratoFixo(retrato));
        return RenderComponent<PainelDaSituacao>();
    }

    [Fact]
    public void Mostra_sessoes_resposta_fila_do_banco_e_erros_e_a_tabela_das_telas()
    {
        var t = Abrir(Retrato(new BancoAgora(3, 5, 100, 0, 4.2, true),
        [
            new("/recepcao", 80, 60, 640, 2300, 3), new("/pacientes/{id}", 40, 110, 300, 800, 0),
        ]));

        t.FindAll("[data-numero] .indicador__rotulo").Select(r => r.TextContent).Should().Equal("Sessões abertas", "Resposta das telas", "Fila do banco", "Erros na última hora");
        t.Find("[data-numero=sessoes]").TextContent.Should().Contain("7").And.Contain("pico de 12");
        t.Find("[data-numero=resposta]").TextContent.Should().Contain("640 ms").And.Contain("3 lentas").And.Contain("meta: até 1,0 s", "a meta de serviço fica ao lado do medido");
        t.Find("[data-numero=fila-do-banco]").TextContent.Should().Contain("0").And.Contain("3 conexões em uso, 5 livres");
        t.Find("[data-numero=erros]").TextContent.Should().Contain("1").And.Contain("5 desde o último reinício");
        t.FindAll("[data-aviso-fila]").Should().BeEmpty("sem fila, sem aviso");
        t.Find("[data-aviso-erros]").TextContent.Should().Contain("1 erro na última hora");
        t.Find("[data-aviso-erros] a").GetAttribute("href").Should().Be("gestao/erros", "o número leva à caixa de erros num clique");
        t.Find("[data-linha=pedidos]").TextContent.Should().Contain("2 pedidos em atendimento agora, em 9 conexões abertas");
        t.Find("[data-tela='/recepcao'] td[data-rotulo='95%']").TextContent.Should().Contain("640 ms", "no celular a tabela vira cartão e cada número leva o nome");
        t.FindAll("[data-tela]").Select(l => l.GetAttribute("data-tela")).Should().Equal("/recepcao", "/pacientes/{id}");
        t.Find("[data-tela='/recepcao']").TextContent.Should().Contain("2,3 s").And.Contain("60 ms");
        t.Find("[data-lido-em]").TextContent.Should().Contain("1.0.0+abc1234").And.Contain("04/12 às 08:00", "a hora é a de Brasília");
        t.Find("[data-linha=banco]").TextContent.Should().Contain("de até 100").And.Contain("em média 4 ms").And.Contain("3 consultas lentas desde o último reinício");
        t.Find("[data-linha=pedidos]").TextContent.Should().Contain("Respostas com falha do servidor desde o último reinício: 2");
        t.FindAll("[data-servidor] li > p").Should().HaveCount(3, "cada linha é uma frase só: solta no li (flex em coluna), cada número caía numa linha");
        t.Find("[data-porta=auditoria]").Should().NotBeNull();
    }

    [Fact]
    public void Com_pedido_esperando_conexao_avisa_e_sem_medida_diz_que_nao_ha()
    {
        var comFila = Abrir(Retrato(new BancoAgora(100, 0, 100, 4, null, true), []));
        comFila.Find("[data-aviso-fila]").TextContent.Should().Contain("4 pedidos esperando uma conexão do banco");
        comFila.Find("[data-tempo-por-tela]").TextContent.Should().Contain("Ainda sem medidas");
        comFila.Find("[data-numero=resposta]").TextContent.Should().Contain("—").And.Contain("sem medidas ainda");
    }

    [Fact]
    public void Sem_medida_do_banco_a_fila_nao_vira_zero()
    {
        var t = Abrir(Retrato(new BancoAgora(0, 0, 0, 0, null, false), []));
        t.Find("[data-numero=fila-do-banco]").TextContent.Should().Contain("—").And.Contain("sem medida do banco ainda");
        t.FindAll("[data-aviso-fila]").Should().BeEmpty();
    }

    [Fact]
    public void Com_muitas_telas_mostra_as_doze_mais_lentas_e_o_ver_todas()
    {
        var telas = Enumerable.Range(1, 15).Select(n => new TempoDeResposta($"/tela-{(char)('a' + n)}", 10, 50, 1000 - n, 1200, 0)).ToList();
        var t = Abrir(Retrato(new BancoAgora(1, 1, 10, 0, null, true), telas));
        t.FindAll("[data-tela]").Should().HaveCount(12);
        t.Find("[data-acao=ver-todas-as-telas]").Click();
        t.FindAll("[data-tela]").Should().HaveCount(15);
    }

    [Fact]
    public void A_visao_some_da_porta_com_o_recurso_desligado()
    {
        RotasDosRecursos.Abre(CDML.Dominio.Recursos.RecursosDaQualidade.RotaDaSituacao, new HashSet<string> { CDML.Dominio.Recursos.RecursosDaQualidade.SituacaoDoSistema })
            .Should().BeFalse("recurso desligado fecha a rota e tira a aba");
        RotasDosRecursos.Abre(CDML.Dominio.Recursos.RecursosDaQualidade.RotaDaSituacao, new HashSet<string>()).Should().BeTrue();
    }
}
