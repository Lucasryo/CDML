using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Ligacoes;
using CDML.Web.Telas.Financeiro;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;

namespace CDML.Testes.Telas;

/// <summary>"Importar extrato" como Trilha viva: a tradução do que a tela sabe em estados, e a tela de Conciliação usando-a (prévia).</summary>
public class TrilhaDaConciliacaoTests : ContextoDasTelas
{
    private static PainelDaConciliacao Painel(int conciliadas, int sugeridas, int semPar, decimal diferenca) =>
        new(Guid.NewGuid(), "Banco Exemplo", conciliadas + sugeridas + semPar, conciliadas, sugeridas, semPar, 1000m, null, 1000m - diferenca, diferenca, []);

    private static PreviaDaImportacao Previa() => new(Guid.NewGuid(), "extrato-outubro.ofx", null, null, null, 40, 2, 1,
        Enumerable.Range(1, 43).Select(i => new LinhaDaPrevia(i, null, "linha", 1m, "Entra", null)).ToList());

    private static EstadoDaEtapa[] Estados(EstadoTrilha t) => t.Etapas.Select(e => e.Estado).ToArray();

    [Fact]
    public void Sem_arquivo_a_primeira_etapa_espera_a_pessoa_e_o_resto_esta_pendente()
    {
        var t = TrilhaDaConciliacao.Montar(new("Banco Exemplo", null, false, null, null));

        t.Etapas.Select(e => e.Id).Should().Equal("arquivo", "linhas", "pares", "confirmar", "diferenca");
        Estados(t).Should().Equal(EstadoDaEtapa.Espera, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente);
        t.Etapas[0].Selo.Should().Be("Precisa de você");
        t.Contexto.Should().Be("Banco Exemplo");
    }

    [Fact]
    public void Lendo_o_arquivo_e_a_unica_etapa_atual()
    {
        var t = TrilhaDaConciliacao.Montar(new(null, "extrato-outubro.ofx", true, null, null));

        Estados(t).Should().Equal(EstadoDaEtapa.Feita, EstadoDaEtapa.Atual, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente, EstadoDaEtapa.Pendente);
        t.Etapas[0].Detalhe.Should().Be("extrato-outubro.ofx");
        t.Etapas[1].Selo.Should().Be("Lendo");
    }

    [Fact]
    public void Com_a_previa_as_linhas_estao_lidas_e_os_pares_vem_depois_de_importar()
    {
        var t = TrilhaDaConciliacao.Montar(new(null, "extrato-outubro.ofx", false, Previa(), null));

        Estados(t).Take(3).Should().Equal(EstadoDaEtapa.Feita, EstadoDaEtapa.Feita, EstadoDaEtapa.Pendente);
        t.Etapas[1].Detalhe.Should().Be("43 linhas");
        t.Etapas[1].Subs.Should().Equal(new SubetapaDaTrilha("Entram", "40"), new SubetapaDaTrilha("Já importadas", "2"), new SubetapaDaTrilha("Recusadas, com o motivo", "1"));
        t.Etapas[2].Detalhe.Should().Be("depois de importar");
    }

    [Fact]
    public void Com_sugeridas_confirmar_precisa_da_pessoa_com_a_acao_e_a_diferenca_espera()
    {
        var t = TrilhaDaConciliacao.Montar(new("Banco Exemplo", null, false, null, Painel(5, 3, 2, 120.50m)));

        Estados(t).Should().Equal(EstadoDaEtapa.Feita, EstadoDaEtapa.Feita, EstadoDaEtapa.Feita, EstadoDaEtapa.Espera, EstadoDaEtapa.Pendente);
        t.Etapas[2].Detalhe.Should().Be("3 sugeridos");
        t.Etapas[3].Acao.Should().Be(new AcaoDaEtapa(TrilhaDaConciliacao.ConfirmarSugeridas, "Confirmar as 3"));
        t.RotuloDoContador.Should().Be("3 de 5 etapas concluídas");
    }

    [Fact]
    public void Confirmando_gira_so_enquanto_grava_e_a_falha_fica_na_etapa_com_Tentar_de_novo()
    {
        var painel = Painel(5, 3, 2, 120.50m);

        TrilhaDaConciliacao.Montar(new(null, null, false, null, painel, Confirmando: true)).Etapas[3]
            .Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Atual && e.Selo == "Confirmando" && e.Acao == null);
        var falha = TrilhaDaConciliacao.Montar(new(null, null, false, null, painel, FalhaAoConfirmar: "Outra pessoa confirmou antes.")).Etapas[3];
        falha.Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Falha && e.Selo == "Falhou" && e.Detalhe == "Nada foi confirmado");
        falha.Acao.Should().Be(new AcaoDaEtapa(TrilhaDaConciliacao.TentarDeNovo, "Tentar de novo"));
    }

    [Fact]
    public void Tudo_confirmado_com_diferenca_pede_para_explicar_e_sem_diferenca_conclui()
    {
        var comDiferenca = TrilhaDaConciliacao.Montar(new(null, null, false, null, Painel(8, 0, 2, -64.90m)));
        comDiferenca.Etapas[3].Estado.Should().Be(EstadoDaEtapa.Feita);
        comDiferenca.Etapas[4].Should().Match<EtapaDaTrilha>(e => e.Estado == EstadoDaEtapa.Espera && e.Detalhe == Formato.Dinheiro(-64.90m));
        comDiferenca.Etapas[4].Acao.Should().Be(new AcaoDaEtapa(TrilhaDaConciliacao.VerSemPar, "Ver as 2 sem par"));

        var fechada = TrilhaDaConciliacao.Montar(new(null, null, false, null, Painel(10, 0, 0, 0m)));
        Estados(fechada).Should().AllBeEquivalentTo(EstadoDaEtapa.Feita);
        fechada.Etapas[4].Detalhe.Should().Be("sem diferença");
    }

    [Fact]
    public void Na_tela_a_trilha_mostra_quem_precisa_agir_e_confirmar_pela_trilha_conclui_a_etapa()
    {
        var t = RenderComponent<Conciliacao>();
        Esperar(t, () => t.FindAll("[data-trilha-conciliacao] .trilha__contador").Count == 1);

        t.Find("[data-trilha-conciliacao] .trilha__contador").TextContent.Should().Be("3/5");
        t.Find("[data-trilha-conciliacao] li[data-id=confirmar]").ClassList.Should().Contain("etapa--espera");
        t.FindAll("[data-acao=confirmar-sugeridas]").Should().BeEmpty("a confirmação em lote mora na etapa da trilha, uma ação só");
        t.Find("[data-acao-trilha=confirmar-sugeridas]").TextContent.Should().Be("Confirmar as 3");

        t.Find("[data-acao-trilha=confirmar-sugeridas]").Click();
        ResponderSim(t);

        Esperar(t, () => t.Find("[data-trilha-conciliacao] li[data-id=confirmar]").ClassList.Contains("etapa--feita"));
        t.Find("[data-trilha-conciliacao] .trilha__contador").TextContent.Should().Be("4/5");
        t.Find("[data-trilha-conciliacao] [data-trilha-aviso]").TextContent.Should().StartWith("Confirmação concluída");
    }

    [Fact]
    public void No_formulario_de_importacao_a_trilha_acompanha_o_arquivo_e_as_linhas_lidas()
    {
        var t = RenderComponent<Conciliacao>();
        Esperar(t, () => t.FindAll("[data-acao=importar]").Count > 0);
        t.Find("[data-acao=importar]").Click();
        Esperar(t, () => t.FindAll("[data-trilha-importacao] li[data-id=arquivo]").Count == 1);
        t.Find("[data-trilha-importacao] li[data-id=arquivo]").ClassList.Should().Contain("etapa--espera");

        var conta = t.Find("#cc-conta-importar");
        conta.Change(conta.QuerySelectorAll("option").First(o => o.TextContent.Contains("Banco Pioneiro", StringComparison.Ordinal)).GetAttribute("value"));
        // O seletor de arquivo só entra na tela no redesenho que a escolha da conta provoca.
        Esperar(t, () => t.FindComponents<InputFile>().Count == 1);
        t.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("<OFX></OFX>", "extrato-pioneiro.ofx"));

        Esperar(t, () => t.Find("[data-trilha-importacao] li[data-id=linhas]").ClassList.Contains("etapa--feita"));
        t.Find("[data-trilha-importacao] li[data-id=arquivo] .etapa__det").TextContent.Should().Be("extrato-pioneiro.ofx");
        t.Find("[data-trilha-importacao] li[data-id=pares] .etapa__det").TextContent.Should().Be("depois de importar");
    }
}
