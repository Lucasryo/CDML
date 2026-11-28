using Bunit;
using CDML.Aplicacao.Implantacao;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Implantacao;

/// <summary>
/// "Termine a configuração" (catálogo de fluxos, onda 1): o cartão do Início e o anel do trilho, sobre a mesma avaliação do
/// roteiro. Próximo abre a tela do passo; Pular só adia. Só dados fictícios.
/// </summary>
public class TermineAConfiguracaoTests : ContextoDasTelas
{
    private static readonly FatosDaClinica Tudo = new([], 3, 0, 2, 0, 12, true, [], 4);

    /// <summary>Faltam a agenda de um profissional, o particular e a chave PIX: 3 de 6 prontos (v88: cinco passos de base e o PIX).</summary>
    private static readonly FatosDaClinica TresFaltando = Tudo with { ProfissionaisSemGrade = 1, PrecosVigentes = 0, PixConfigurado = false };

    private sealed class RoteiroFixo(Func<RoteiroAvaliado> ler) : IPrimeiraConfiguracao
    {
        public Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default) => Task.FromResult(ler());
    }

    private void Roteiro(FatosDaClinica f) => Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(f)));

    [Fact]
    public void O_proximo_do_guia_e_o_primeiro_que_falta_que_a_pessoa_abre_e_nao_pulou()
    {
        var r = RoteiroDaPrimeiraConfiguracao.Avaliar(TresFaltando);
        var nenhum = new HashSet<string>();
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(r, nenhum, _ => true)!.Id.Should().Be("profissionais");
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(r, new HashSet<string> { "profissionais" }, _ => true)!.Id.Should().Be("particular", "pular só adia: vai ao seguinte");
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(r, nenhum, href => !href.StartsWith("configuracao/profissionais", StringComparison.Ordinal))!.Id
            .Should().Be("particular", "o passo que a pessoa não abre fica para quem abre");
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(r, new HashSet<string> { "profissionais", "particular", "pix" }, _ => true)!.Id
            .Should().Be("profissionais", "pulados todos, a volta recomeça do primeiro que falta");
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(r, nenhum, _ => false).Should().BeNull("nada que ela possa abrir");
        PassosDaPrimeiraConfiguracao.ProximoDoGuia(RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo), nenhum, _ => true).Should().BeNull();
        PassosDaPrimeiraConfiguracao.QueFaltamParaElaResolver(r, _ => true).Should().Be(3);
    }

    [Fact]
    public void Cartao_mostra_o_anel_a_conta_o_proximo_passo_e_proximo_abre_a_tela_do_passo()
    {
        Roteiro(TresFaltando);
        var c = RenderComponent<TermineAConfiguracao>();
        Esperar(c, () => c.FindAll("[data-termine-a-configuracao]").Count == 1);

        c.Find("#guia-config-t").TextContent.Should().Be("Termine a configuração · 3 de 6");
        c.Find("[data-anel]").GetAttribute("aria-label").Should().Be("3 de 6 prontos");
        c.Find(".anel__texto").TextContent.Should().Be("3/6");
        c.Find(".anel__feito").GetAttribute("stroke-dasharray").Should().Be("50 100", "3 de 6 é 50% do anel");
        c.Find("[data-proximo-passo]").GetAttribute("data-proximo-passo").Should().Be("profissionais");
        c.Find("[data-proximo-passo]").TextContent.Should().Be("Próximo: Profissionais completos · 1 profissional sem agenda: abra e complete.");
        c.Find("[data-acao=proximo-passo]").GetAttribute("href").Should().Be("configuracao/profissionais", "um clique até a tela do passo");
        c.FindAll(".botao--principal").Should().ContainSingle("Próximo é a ação do cartão");
    }

    [Fact]
    public void Na_tela_que_ja_tem_a_acao_principal_o_proximo_e_secundario()
    {
        // O Painel (Registrar recebimento) mostrava duas principais quando a clínica ainda não estava pronta (v86, CI).
        Roteiro(TresFaltando);
        var c = RenderComponent<TermineAConfiguracao>(p => p.Add(x => x.AcaoPrincipal, false));
        Esperar(c, () => c.FindAll("[data-acao=proximo-passo]").Count == 1);
        c.FindAll(".botao--principal").Should().BeEmpty();
    }

    [Fact]
    public void Pular_adia_o_passo_e_da_a_volta_sem_perder_nenhum()
    {
        Roteiro(TresFaltando);
        var c = RenderComponent<TermineAConfiguracao>();
        Esperar(c, () => c.FindAll("[data-acao=pular-passo]").Count == 1);

        string Proximo() => c.Find("[data-proximo-passo]").GetAttribute("data-proximo-passo")!;
        c.Find("[data-acao=pular-passo]").Click();
        Proximo().Should().Be("particular");
        c.Find("[data-acao=pular-passo]").Click();
        Proximo().Should().Be("pix");
        c.Find("[data-acao=pular-passo]").Click();
        Proximo().Should().Be("profissionais", "depois do último, volta ao primeiro que falta");
        c.Find("#guia-config-t").TextContent.Should().EndWith("3 de 6", "pular não conta como pronto");
    }

    [Fact]
    public void Com_um_passo_so_nao_ha_pular_e_pronta_nao_mostra_o_cartao()
    {
        Roteiro(Tudo with { PrecosVigentes = 0 });
        var c = RenderComponent<TermineAConfiguracao>();
        Esperar(c, () => c.FindAll("[data-termine-a-configuracao]").Count == 1);
        c.FindAll("[data-acao=pular-passo]").Should().BeEmpty("não há para onde pular");

        using var outro = new ContextoDasTelas();
        outro.Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo)));
        var pronta = outro.RenderComponent<TermineAConfiguracao>();
        pronta.FindAll("[data-termine-a-configuracao]").Should().BeEmpty("a clínica pronta não tem o que terminar");
    }

    [Fact]
    public void Leitura_que_falha_deixa_o_inicio_sem_o_cartao()
    {
        Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => throw new InvalidOperationException("banco fora")));
        var c = RenderComponent<TermineAConfiguracao>();
        c.FindAll("[data-termine-a-configuracao]").Should().BeEmpty("é dica, não bloqueio");
    }

    [Fact]
    public void Anel_do_trilho_conta_os_prontos_e_leva_a_lista_inteira()
    {
        Roteiro(TresFaltando);
        var c = RenderComponent<AnelDaConfiguracao>();
        Esperar(c, () => c.FindAll("[data-anel-da-configuracao]").Count == 1);
        var a = c.Find("[data-anel-da-configuracao]");
        a.GetAttribute("href").Should().Be("configuracao/inicial");
        a.GetAttribute("aria-label").Should().Be("Termine a configuração: 3 de 6 prontos");
        c.Find(".trilho__guia-conta").TextContent.Should().Be("3 de 6");
        c.FindAll(".anel--pequeno .anel__texto").Should().BeEmpty("no trilho, o número fica embaixo do anel");

        using var outro = new ContextoDasTelas();
        outro.Services.AddScoped<IPrimeiraConfiguracao>(_ => new RoteiroFixo(() => RoteiroDaPrimeiraConfiguracao.Avaliar(Tudo)));
        outro.RenderComponent<AnelDaConfiguracao>().FindAll("[data-anel-da-configuracao]").Should().BeEmpty();
    }
}
