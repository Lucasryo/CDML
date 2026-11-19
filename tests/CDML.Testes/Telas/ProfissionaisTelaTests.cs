using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using CDML.Web.Telas.Configuracao;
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
        EscolherNoChip(t, "pr-conselho", conselho);
        t.Find("#pr-numero").Input(numero);
        EscolherNoChip(t, "pr-uf", uf);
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

        Preencher(t, "Dra. Lívia Campos", "CRM", "000505", "SP", "2251");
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
        Esperar(t, () => t.FindAll("#pr-especialidade").Count == 1);
        t.Find("#pr-especialidade").TagName.Should().Be("BUTTON", "é escolha no pop-out, não texto livre nem select nativo");

        NaFila(t, () => t.Find("#pr-especialidade").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Count > 1);
        var opcoes = t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Select(o => o.TextContent).ToList();
        opcoes[0].Should().Contain("Nenhuma", "dá para tirar a especialidade");
        opcoes.Should().Contain(o => o.Contains("Pediatria", StringComparison.Ordinal) && o.Contains("Pediatra", StringComparison.Ordinal))
            .And.Contain(o => o.Contains("Fonoaudiologia", StringComparison.Ordinal))
            .And.NotContain(o => o.Contains("Cardiologia", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#pr-especialidade").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-especialidade]").Count == 0);

        Preencher(t, "Dra. Bruna Exemplo", "CRM", "000606", "SP", "225124");
        EscolherNoChip(t, "pr-especialidade", "Pediatria");
        t.Find("[data-acao=salvar-profissional]").Click();
        Esperar(t, () => t.FindAll("[data-profissional='000606']").Count == 1);
        t.Find("[data-profissional='000606']").TextContent.Should().Contain("Pediatria");
    }

    [Fact]
    public void Conselho_e_UF_se_escolhem_da_tabela_do_TISS_e_o_novo_vem_com_a_UF_da_clinica()
    {
        var t = Abrir();
        t.Find("[data-acao=novo-profissional]").Click();
        Esperar(t, () => t.FindAll("#pr-uf").Count == 1);

        t.Find("#pr-conselho").TagName.Should().Be("BUTTON", "a sigla vai na guia como código: não se digita");
        t.Find("#pr-uf").TagName.Should().Be("BUTTON");
        t.Find("#pr-conselho").TextContent.Should().Contain("CRM");
        t.Find("#pr-uf").TextContent.Should().Contain("SP", "a UF mais usada no cadastro já vem escolhida");

        NaFila(t, () => t.Find("#pr-uf").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-uf] [role=option]").Count == 27);
        NaFila(t, () => t.Find("[data-escolha-popout=pr-uf] [data-escolha-busca]").Input("rio"));
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-uf] [role=option]").Count == 3);
        t.FindAll("[data-escolha-popout=pr-uf] [role=option]").Select(o => o.GetAttribute("data-opcao")).Should().BeEquivalentTo(["RJ", "RN", "RS"]);
    }

    [Fact]
    public void Sigla_antiga_fora_da_tabela_aparece_marcada_para_ser_trocada()
    {
        EscolhasDoConselho.Ufs("XX")[0].Should().Be(new OpcaoDeEscolha("XX", "XX", "fora da tabela do TISS: escolha outro"));
        EscolhasDoConselho.Ufs("rj").Should().HaveCount(27, "a sigla em minúscula é a mesma UF");
        EscolhasDoConselho.Conselhos(null).Select(o => o.Valor).Should().StartWith(["CRM", "CRP"]).And.EndWith("OUTROS").And.HaveCount(15);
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
