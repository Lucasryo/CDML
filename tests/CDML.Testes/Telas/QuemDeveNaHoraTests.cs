using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Contas a receber, "quem deve": a escolha com busca e CPF, a origem pelo tipo do cadastro, o que a última conta deixa
/// preenchido, o vencimento de hoje e o cadastro na hora sem sair da conta. Sobre a prévia; dados inventados.
/// </summary>
public class QuemDeveNaHoraTests : ContextoDasTelas
{
    private IRenderedComponent<ContasAReceber> AbrirNova()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("receber");
        var t = RenderComponent<ContasAReceber>();
        Esperar(t, () => t.FindAll("[data-acao=nova]").Count > 0);
        NaFila(t, () => t.Find("[data-acao=nova]").Click());
        Esperar(t, () => t.FindAll("#n-quem").Count == 1);
        return t;
    }

    /// <summary>O valor da pílula marcada num campo segmentado.</summary>
    private static string? Escolhido(IRenderedFragment t, string seletor) => t.Find($"{seletor} [aria-checked=true]").GetAttribute("data-valor");

    [Fact]
    public void Abre_vencendo_hoje_com_quem_deve_em_branco_e_pacientes_antes_dos_convenios()
    {
        var t = AbrirNova();
        t.Find("#n-venc").GetAttribute("value").Should().Be("12/11/2026", "o particular paga na marcação ou na chegada: vence hoje");
        t.Find("#n-quem").ClassList.Should().Contain("escolha--vazia", "quem deve o sistema não sabe");
        NaFila(t, () => t.Find("#n-quem").Click());
        var grupos = t.FindAll("[data-escolha-popout=n-quem] .campo-escolha__grupo").Select(g => g.TextContent).ToList();
        grupos.Should().NotContain("Fornecedores", "fornecedor recebe da clínica, não deve");
        grupos.IndexOf("Pacientes").Should().BeLessThan(grupos.IndexOf("Convênios"));
    }

    [Fact]
    public void Quem_deve_escolhido_traz_cpf_origem_e_o_que_a_ultima_conta_diz()
    {
        var t = AbrirNova();
        EscolherNoChip(t, "n-quem", "Convênio Fictício A");
        Esperar(t, () => t.Markup.Contains("Preenchido como na última conta", StringComparison.Ordinal));
        Escolhido(t, "#n-origem").Should().Be(nameof(OrigemDoTitulo.Convenio), "convênio é origem convênio");
        t.Find("#n-desc").GetAttribute("value").Should().StartWith("Convênio · lote");

        EscolherNoChip(t, "n-quem", "Ana Paula Ferreira");
        Esperar(t, () => t.Find("#n-desc").GetAttribute("value") == "Particular · recibo 1204");
        t.Find("#n-quem").TextContent.Should().Contain("000.000.001-91", "o paciente traz o CPF");
        Escolhido(t, "#n-origem").Should().Be(nameof(OrigemDoTitulo.Particular), "trocar quem deve troca o que veio sozinho");
    }

    [Fact]
    public void Cadastrar_paciente_na_hora_volta_escolhido_como_particular()
    {
        var t = AbrirNova();
        NaFila(t, () => t.Find("#n-quem").Click());
        NaFila(t, () => t.Find("[data-escolha-busca]").Input("Paciente Novo Fictício"));
        NaFila(t, () => t.Find("[data-escolha-cadastrar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora=contraparte]").Count == 1);
        Escolhido(t, "#cnh-papel").Should().Be(nameof(PapelDaContraparte.Cliente), "em Contas a receber, o cadastro na hora já vem como paciente");
        NaFila(t, () => t.Find("[data-acao=cadastrar-e-usar]").Click());
        Esperar(t, () => t.FindAll("[data-cadastro-na-hora]").Count == 0);

        var novo = Services.GetRequiredService<BancoDaPrevia>().Contrapartes.Single(c => c.Nome == "Paciente Novo Fictício");
        novo.Tipo.Should().Be(TipoDeCadastro.Paciente);
        t.Find("#n-quem").GetAttribute("data-valor").Should().Be(novo.Id.ToString());
        Escolhido(t, "#n-origem").Should().Be(nameof(OrigemDoTitulo.Particular));
    }

    [Fact]
    public void Descricao_longa_com_aspas_e_sinais_grava_e_a_tela_continua_de_pe()
    {
        // Pentest 20/11: na produção da v48, a tela caiu depois de lançar uma conta com descrição assim (do lado do navegador; não
        // reproduz na v49). Este teste prende o que o servidor faz: grava, mostra como texto e a tela segue respondendo.
        var t = AbrirNova();
        EscolherNoChip(t, "n-quem", "Ana Paula Ferreira");
        Esperar(t, () => t.Find("#n-desc").GetAttribute("value") == "Particular · recibo 1204");
        var descricao = "PENTEST " + new string('x', 180) + " \"aspas\" <b>negrito</b> <img src=x onerror=alert(1)> =1+1";
        t.Find("#n-desc").Input(descricao);
        EscolherNoChip(t, "n-cat", "Consultas particulares");
        t.Find("#n-valor").Change("1,00");
        NaFila(t, () => t.Find("[data-acao=confirmar-nova]").Click());
        Esperar(t, () => t.FindAll("#n-quem").Count == 0 || t.FindAll(".erro-msg, [data-recusa]").Count > 0);
        t.FindAll(".erro-msg, [data-recusa]").Select(e => e.TextContent.Trim()).Should().BeEmpty("a conta grava sem recusa");
        Esperar(t, () => t.Markup.Contains("PENTEST xxxx", StringComparison.Ordinal));
        t.FindAll("img[src=x], b").Should().BeEmpty("a descrição sai como texto, nunca como HTML");
        t.FindAll("[data-acao=nova]").Should().NotBeEmpty("a tela continua de pé e pronta para outra conta");
    }
}
