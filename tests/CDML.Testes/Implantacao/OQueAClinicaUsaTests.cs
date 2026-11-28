using Bunit;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Testes.Telas;
using CDML.Web.Moldura;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Implantacao;

/// <summary>
/// "O que a clínica usa?" (v88): o 1º passo do guia da configuração. Liga e desliga os Recursos que já existem, de uma vez; o que
/// fica desligado sai do menu e do Ctrl K pela regra de sempre (RotasDosRecursos).
/// </summary>
public class OQueAClinicaUsaTests : ContextoDasTelas
{
    [Fact]
    public void Cada_uso_liga_recursos_que_existem_e_nenhum_recurso_esta_em_dois_usos()
    {
        var chaves = OQueAClinicaUsa.Usos.SelectMany(u => u.Chaves).ToList();
        chaves.Should().OnlyHaveUniqueItems();
        chaves.Should().OnlyContain(c => CatalogoDeRecursos.Achar(c) != null);
        OQueAClinicaUsa.Usos.Select(u => u.Nome).Should().Equal("Convênio", "Pacotes", "WhatsApp", "Portal do paciente", "Exames de imagem", "Estoque", "DMED");
    }

    [Fact]
    public void Respondida_so_com_a_regra_de_uma_chave_principal_e_a_resposta_grava_todas_as_chaves_explicitas()
    {
        OQueAClinicaUsa.Respondida([]).Should().BeFalse();
        OQueAClinicaUsa.Respondida([CatalogoDeRecursos.Autorizacoes]).Should().BeFalse("só a chave principal marca a resposta");
        OQueAClinicaUsa.Respondida([CatalogoDeRecursos.Guias]).Should().BeTrue();

        var m = OQueAClinicaUsa.Mudancas(new Dictionary<string, bool> { ["convenio"] = false, ["dmed"] = true }, "Production");
        m.Should().HaveCount(7, "seis recursos do convênio e o da DMED");
        m.Where(x => x.Chave != CatalogoDeRecursos.Dmed).Should().OnlyContain(x => x.Ligado == false && x.Escopo == EscopoDoRecurso.Ambiente && x.Alvo == "Production");
        m.Single(x => x.Chave == CatalogoDeRecursos.Dmed).Ligado.Should().BeTrue("explícito, nunca \"herda\": é o que marca a resposta");
    }

    [Fact]
    public void O_roteiro_comeca_pelo_que_a_clinica_usa_so_quando_foi_lido()
    {
        var semLer = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 2, 0, 1, 0, 5, true, [], 1));
        semLer.Passos.Should().NotContain(p => p.Id == RoteiroDaPrimeiraConfiguracao.OQueUsa, "quem não lê os recursos (não Master) não vê o passo");

        var falta = RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 2, 0, 1, 0, 5, true, [], 1, OQueUsaRespondido: false));
        falta.Passos[0].Id.Should().Be(RoteiroDaPrimeiraConfiguracao.OQueUsa);
        falta.Passos[0].Pronto.Should().BeFalse();
        falta.Passos[0].Endereco.Should().Be("configuracao/recursos?passo=o-que-usa");
        falta.ProntoParaAbrir.Should().BeFalse();

        RoteiroDaPrimeiraConfiguracao.Avaliar(new FatosDaClinica([], 2, 0, 1, 0, 5, true, [], 1, OQueUsaRespondido: true)).Passos[0].Pronto.Should().BeTrue();
    }

    [Fact]
    public async Task Desligar_o_convenio_tira_o_faturamento_do_menu_e_o_passo_fica_pronto()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/recursos?passo=o-que-usa");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Recursos>();
        Esperar(t, () => t.FindAll("[data-flutuante=o-que-usa] [data-interruptor-uso=convenio]").Count == 1);
        t.FindAll(".sobreposto .botao--principal").Should().ContainSingle("uma ação principal só: Salvar");
        t.Find("[data-interruptor-uso=convenio]").GetAttribute("aria-checked").Should().Be("true", "já vem com o estado de hoje");

        NaFila(t, () => t.Find("[data-interruptor-uso=convenio]").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-o-que-usa]").Click());
        var notificacoes = Services.GetRequiredService<CDML.Web.Design.Notificacoes>();
        Esperar(t, () => notificacoes.Itens.Any(n => n.Texto.Contains("Convênio saiu do menu", StringComparison.Ordinal)));

        var desligados = await Services.GetRequiredService<IServicoDeRecursos>().DesligadosAsync();
        var menu = RotasDosRecursos.SemDesligados(MenuDoSistema.Grupos, desligados);
        menu.SelectMany(g => g.Itens).Should().NotContain(i => i.Href.StartsWith("faturamento", StringComparison.Ordinal) || i.Href == "configuracao/convenios");
        menu.SelectMany(g => g.Itens).Should().Contain(i => i.Href == "estoque", "o resto continua");
        (await Services.GetRequiredService<CDML.Web.Contratos.IPrimeiraConfiguracao>().AvaliarAsync()).Passos
            .Single(p => p.Id == RoteiroDaPrimeiraConfiguracao.OQueUsa).Pronto.Should().BeTrue();
    }
}
