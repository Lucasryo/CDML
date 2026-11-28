using Bunit;
using CDML.Web.Contratos;
using CDML.Dominio.Recepcao;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v89, ponto 4 (dono): a "Modalidade" sai da Tabela do particular. O preço novo é por tipo, especialidade e profissional; o preço antigo
/// gravado com um tipo de atendimento da agenda continua valendo e aparece na linha como "só em …". Sobre a prévia (dados fictícios).
/// </summary>
public class TabelaDoParticularSemModalidadeTests : ContextoDasTelas
{
    [Fact]
    public void O_novo_preco_nao_tem_Modalidade_e_a_tabela_nao_tem_a_coluna()
    {
        var t = RenderComponent<TelaDaTabelaDoParticular>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=novo-preco]").Count > 0);
        t.FindAll("thead th").Select(th => th.TextContent.Trim()).Should().Contain("Especialidade, exame ou sessão").And.NotContain("Modalidade");
        NaFila(t, () => t.Find("[data-acao=novo-preco]").Click());
        Esperar(t, () => t.FindAll("#np-especialidade").Count == 1);
        t.FindAll("#np-tipo-atendimento").Should().BeEmpty();
        t.Markup.Should().NotContain("Modalidade").And.NotContain("modalidade");
        t.FindAll("#np-tipo, #np-prof, #np-especialidade").Should().HaveCount(3, "tipo, profissional e especialidade");
        // QA de design v89: lê-se na ordem em que a pessoa pensa — tipo e especialidade lado a lado; o profissional embaixo.
        var primeiraLinha = t.Find("#np-tipo").Closest(".grade");
        primeiraLinha.Should().NotBeNull();
        primeiraLinha!.QuerySelectorAll("#np-especialidade").Should().HaveCount(1, "a especialidade fica ao lado do tipo");
        primeiraLinha.QuerySelectorAll("#np-prof").Should().BeEmpty("o profissional fica embaixo");
        t.Markup.IndexOf("id=\"np-especialidade\"", StringComparison.Ordinal).Should().BeLessThan(t.Markup.IndexOf("id=\"np-prof\"", StringComparison.Ordinal));
        // O foco ao abrir tem de cair num elemento que recebe foco; senão fica fora do pop-out e o Esc não fecha.
        var focos = t.FindAll("[data-foco]");
        focos.Should().ContainSingle();
        focos[0].TagName.ToLowerInvariant().Should().BeOneOf(["button", "input", "select", "textarea"], "cdml.abrirFlutuante chama focus() nele");
        focos[0].Id.Should().Be("np-especialidade");
    }

    [Fact]
    public async Task O_preco_antigo_com_tipo_de_atendimento_continua_e_aparece_como_so_em()
    {
        var tabela = Services.GetRequiredService<ITabelaDoParticularNaTela>();
        var lidos = await tabela.LerAsync();
        // v90: exame do cadastro não entra em preço de consulta; o preço antigo daqui é de um tipo de consulta da agenda.
        var tipos = lidos.TiposDeAtendimento.Where(t => lidos.Exames.All(e => e.Id != t.Id)).ToList();
        tipos.Should().NotBeEmpty("a prévia tem os tipos de atendimento da agenda");
        var tipo = tipos[0];
        // O jeito de antes (v88): o preço gravado com um tipo de atendimento da agenda. A tela não oferece mais; o serviço continua aceitando.
        (await tabela.IncluirPrecoAsync(TipoDeAgendamento.Consulta, null, null, "Consulta fictícia antiga", 199m, Services.GetRequiredService<CDML.Aplicacao.Portas.IRelogio>().Hoje.AddDays(-30),
            null, tipo.Id)).Ok.Should().BeTrue();

        var t = RenderComponent<TelaDaTabelaDoParticular>();
        Esperar(t, () => t.FindAll("tr[data-preco='Consulta fictícia antiga']").Count == 1);
        t.Find("tr[data-preco='Consulta fictícia antiga']").TextContent.Should().Contain($"só em {tipo.Rotulo}");
    }
}
