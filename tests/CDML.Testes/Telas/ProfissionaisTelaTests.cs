using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Profissionais;

namespace CDML.Testes.Telas;

/// <summary>Profissionais da clínica sobre a prévia (dados inventados): lista, recusas junto do campo, cadastro e desativar.</summary>
public class ProfissionaisTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    private static void Preencher(IRenderedComponent<Tela> t, string nome, string conselho, string numero, string uf, string cbo)
    {
        t.Find("#pr-nome").Input(nome);
        t.Find("#pr-conselho").Input(conselho);
        t.Find("#pr-numero").Input(numero);
        t.Find("#pr-uf").Input(uf);
        t.Find("#pr-cbo").Input(cbo);
    }

    [Fact]
    public void Lista_os_ativos_com_conselho_numero_UF_e_CBO_e_mostra_os_desativados_a_pedido()
    {
        var t = Abrir();

        t.FindAll("[data-profissional]").Should().HaveCount(3);
        var helena = t.Find("[data-profissional='000101']").ParentElement!;
        helena.TextContent.Should().Contain("Dra. Helena Prado").And.Contain("Clínica geral").And.Contain("CRM 000101/SP").And.Contain("225125");

        t.Find("[data-filtro-inativos]").Change(true);
        Esperar(t, () => t.FindAll("[data-profissional]").Count == 4);
        t.Find("[data-profissional='000404']").ParentElement!.TextContent.Should().Contain("Desativado");
    }

    [Fact]
    public void O_cadastro_abre_no_popout_grande_com_a_miniatura_e_nunca_no_painel_lateral()
    {
        var t = Abrir();
        t.Find("[data-acao=novo-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-nome").Count == 1);

        var janela = t.Find("[data-flutuante=profissional]");
        janela.ClassList.Should().Contain("modal--detalhe").And.Contain("modal--acao").And.NotContain("lateral");
        janela.QuerySelector(".flutua__miniatura").Should().NotBeNull();
    }

    [Fact]
    public void Recusas_do_servico_aparecem_junto_do_campo_e_o_cadastro_entra_na_lista()
    {
        var t = Abrir();
        t.Find("[data-acao=novo-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-nome").Count == 1);

        Preencher(t, "Dra. Lívia Campos", "XYZ", "000505", "SP", "225125");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-conselho-erro").Count == 1);
        t.Find("#pr-conselho-erro").TextContent.Should().Contain("Conselho fora da tabela do TISS");

        t.Find("#pr-conselho").Input("CRM");
        t.Find("#pr-cbo").Input("2251");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-cbo-erro").Count == 1);
        t.Find("#pr-cbo-erro").TextContent.Should().Be("O CBO tem 6 números.");

        t.Find("#pr-cbo").Input("225125");
        t.Find("#pr-numero").Input("000101");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-numero-erro").Count == 1);
        t.Find("#pr-numero-erro").TextContent.Should().Contain("Já existe profissional com CRM 000101/SP");

        t.Find("#pr-numero").Input("000505");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("[data-profissional]").Count == 4);
        t.FindAll("#pr-nome").Should().BeEmpty("o formulário fecha depois de salvar");
        Services.GetRequiredService<Notificacoes>().Itens.Should().Contain(n => n.Texto == "Dra. Lívia Campos cadastrado. Já pode ir na guia.");
    }

    [Fact]
    public void Desativar_pergunta_antes_e_o_profissional_sai_da_lista_dos_ativos()
    {
        var t = Abrir();
        var camada = RenderComponent<CamadaDeDialogos>();

        t.Find("[data-profissional='000303']").ParentElement!.QuerySelector("[data-acao=desativar]")!.Click();
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-profissional]").Count == 2);
        t.FindAll("[data-profissional='000303']").Should().BeEmpty();
    }

    [Fact]
    public void A_especialidade_se_escolhe_do_cadastro_e_nao_se_digita()
    {
        var t = Abrir();
        t.Find("[data-acao=novo-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-especialidade option").Count > 1);

        var opcoes = t.FindAll("#pr-especialidade option").Select(o => o.TextContent).ToList();
        opcoes.Should().Contain(["Pediatria · Pediatra", "Fonoaudiologia · Fonoaudiólogo(a)", "Psicologia · Psicólogo(a)", "Coleta de exames · Responsável pela coleta"]).And.NotContain(o => o.Contains("Cardiologia", StringComparison.Ordinal));
        t.Find("#pr-especialidade").TagName.Should().Be("SELECT", "é escolha da lista, não texto livre");

        Preencher(t, "Dra. Bruna Exemplo", "CRM", "000606", "SP", "225124");
        t.Find("#pr-especialidade").Change("Pediatria");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("[data-profissional='000606']").Count == 1);
        t.Find("[data-profissional='000606']").TextContent.Should().Contain("Pediatria");
    }

    [Fact]
    public void Sem_a_permissao_de_configurar_so_le()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir();

        t.FindAll("[data-acao=novo-profissional]").Should().BeEmpty();
        t.FindAll("[data-acao=editar]").Should().BeEmpty();
        t.FindAll("[data-profissional]").Should().HaveCount(3);
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Faturamento";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver;
    }
}
