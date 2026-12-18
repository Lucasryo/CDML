using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using FluentAssertions;
using Folha = CDML.Web.Telas.Financeiro.DemonstrativoDoRepasse;

namespace CDML.Testes.Telas;

/// <summary>
/// v122 (teste de uso, A14 e A26): a folha do mês em que nada entra avisa na tela antes de imprimir em R$ 0,00 e leva ao "Vale
/// desde"; o mês que só teve dias fechados segue "em aberto", com os dias, e nunca se diz "Fechado". Dados inventados.
/// </summary>
public class DemonstrativoDoMesTelaTests : ContextoDasTelas
{
    private static readonly Guid Profissional = Guid.NewGuid();

    private static PreviaDoRepasse Previa(decimal total = 0m) => new(Profissional, "Dra. Fictícia Alves", null, 2026, 12, SituacaoDoRepasse.SemValor,
        "Regra vigente desde 17/12/2026: 50% do recebido.", [], [], total, null, [], null);

    private static readonly ForaDoRepasse SemRegra = new(MotivoDeFicarDeFora.SemRegra, 2, 300m, "2 atendimentos particulares (R$ 300,00) sem regra do particular.")
    { DoParticular = true, MotivoDoParticular = MotivoDoParticularDeFora.SemRegra };

    private static FechamentoDoDia Dia(int dia) =>
        new(Guid.NewGuid(), new DateOnly(2026, 12, dia), 174m, new DateTimeOffset(2026, 12, dia, 18, 0, 0, TimeSpan.FromHours(-3)), "Gestora de teste", Guid.NewGuid(), null, []);

    private IRenderedComponent<Folha> Abrir(PreviaDoRepasse previa, bool doDia = false) =>
        RenderComponent<Folha>(p => p.Add(x => x.Repasse, previa).Add(x => x.Competencia, "Dezembro de 2026").Add(x => x.DoDia, doDia)
            .Add(x => x.Agora, new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(-3))));

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    [Fact]
    public void Mes_em_que_nada_entra_avisa_antes_de_imprimir_e_leva_ao_vale_desde()
    {
        var t = Abrir(Previa() with { ParticularDeFora = [SemRegra] });

        var aviso = t.Find("[data-dem-zerado]");
        Texto(aviso).Should().Contain("Nenhum atendimento entra neste demonstrativo: ele sai em R$ 0,00.");
        aviso.Closest("[data-demonstrativo]").Should().BeNull("o aviso é da tela: o papel leva só a folha");
        t.Find("[data-acao=dem-vale-desde]").GetAttribute("href").Should().Be($"repasses/valores?profissional={Profissional}");
    }

    [Fact]
    public void Folha_com_valor_ou_do_dia_nao_avisa_de_zerado()
    {
        Abrir(Previa(150m) with { ParticularDeFora = [SemRegra] }).FindAll("[data-dem-zerado]").Should().BeEmpty("há valor no mês");
        Abrir(Previa() with { ParticularDeFora = [SemRegra] }, doDia: true).FindAll("[data-dem-zerado]").Should().BeEmpty("a folha do dia tem as suas frases");
        var semRegraNenhuma = Abrir(Previa());
        semRegraNenhuma.Find("[data-dem-zerado]");
        semRegraNenhuma.FindAll("[data-acao=dem-vale-desde]").Should().BeEmpty("sem atendimento sem regra, não há data a mudar");
    }

    [Fact]
    public void Mes_so_com_dias_fechados_segue_em_aberto_e_nao_diz_fechado()
    {
        var um = Texto(Abrir(Previa() with { FechadosNoDia = [Dia(17)] }).Find("[data-dem-situacao]"));
        um.Should().StartWith("Mês em aberto · 1 dia fechado (17/12).").And.NotContain("Fechado em");

        var tres = Texto(Abrir(Previa() with { FechadosNoDia = [Dia(17), Dia(11), Dia(12)] }).Find("[data-dem-situacao]"));
        tres.Should().StartWith("Mês em aberto · 3 dias fechados (11/12, 12/12 e 17/12).");
    }

    [Fact]
    public void Folha_do_dia_fechado_continua_dizendo_quem_fechou()
    {
        Texto(Abrir(Previa() with { FechadosNoDia = [Dia(17)] }, doDia: true).Find("[data-dem-situacao]"))
            .Should().StartWith("Fechado em 17/12/2026").And.Contain("Gestora de teste");
    }
}
