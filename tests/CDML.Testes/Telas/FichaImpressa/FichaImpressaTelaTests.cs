using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Previa;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A ficha cadastral impressa (dono, 17/12/2026, issue #10): a folha A4 com timbre, os dados de cadastro e "—" no que falta,
/// sem nada clínico e sem rodapé; o botão "Imprimir ficha" só para quem tem a permissão. Dados fictícios da prévia.
/// </summary>
public class FichaImpressaTelaTests : ContextoDasTelas
{
    private Guid Paciente(string nome) =>
        Services.GetRequiredService<IPacientesNaTela>().BuscarAsync(nome).GetAwaiter().GetResult().First(p => p.Nome.Contains(nome, StringComparison.Ordinal)).PacienteId;

    private void VerComo(string perfil) => Services.GetRequiredService<VerComoNaPrevia>().Escolher(UsuarioDaPrevia.IdFixo, perfil).Should().BeTrue();

    [Fact]
    public void A_folha_traz_os_dados_de_cadastro_com_travessao_no_que_falta_e_nada_clinico()
    {
        VerComo("recepcao");
        var id = Paciente("José Roberto Alves");
        var t = RenderComponent<TelaDaFichaImpressa>(p => p.Add(x => x.Id, id));
        Esperar(t, () => t.FindAll("[data-ficha-impressa]").Count == 1);

        var folha = t.Find("article.declaracao[data-ficha-impressa]");
        folha.QuerySelector(".timbre").Should().NotBeNull("o timbre da clínica, com CNPJ e endereço da configuração");
        folha.QuerySelector("[data-dado=nome]")!.TextContent.Should().Contain("José Roberto Alves");
        foreach (var m in new[] { "cpf", "nascimento", "sexo", "rg", "mae", "endereco", "telefones", "email", "convenio", "carteirinha" })
        {
            folha.QuerySelector($"[data-dado={m}]").Should().NotBeNull(m);
            folha.QuerySelector($"[data-dado={m}]")!.TextContent.Trim().Should().NotBeEmpty(m);
        }

        folha.QuerySelector("[data-dado=rg]")!.TextContent.Trim().Should().Be("—", "a prévia não tem RG: nunca palpite");
        folha.QuerySelectorAll("footer").Should().BeEmpty("sem rodapé nem \"Impresso por\"");
        folha.TextContent.Should().NotContainAny("Impresso por", "Alergia", "Evolução", "Diagnóstico", "CID");
        t.Find(".declaracao-acoes [data-acao=imprimir]").Should().NotBeNull();
    }

    [Fact]
    public void O_botao_imprimir_ficha_aparece_para_a_recepcao_e_nao_para_o_profissional()
    {
        VerComo("recepcao");
        var id = Paciente("José Roberto Alves");
        var t = RenderComponent<FichaCompleta>(p => p.Add(x => x.Id, id));
        Esperar(t, () => t.FindAll("[data-acao=imprimir-ficha]").Count == 1);
        t.Find("[data-acao=imprimir-ficha]").GetAttribute("href").Should().Be($"recepcao/pacientes/{id}/ficha-impressa");

        VerComoProfissional();
        var p = RenderComponent<FichaCompleta>(x => x.Add(y => y.Id, id));
        Esperar(p, () => p.FindAll(".ficha-cab").Count > 0);
        p.FindAll("[data-acao=imprimir-ficha]").Should().BeEmpty("o profissional não tem Recepcao.ImprimirFicha");
    }

    [Fact]
    public void Sem_a_permissao_a_folha_nao_monta()
    {
        var id = Paciente("José Roberto Alves");
        VerComoProfissional();
        var t = RenderComponent<TelaDaFichaImpressa>(p => p.Add(x => x.Id, id));
        Esperar(t, () => t.FindAll(".estado-vazio, [data-estado=vazio]").Count > 0 || t.FindAll("[data-ficha-impressa]").Count > 0);
        t.FindAll("[data-ficha-impressa]").Should().BeEmpty("o serviço recusa quem não tem a permissão");
    }
}
