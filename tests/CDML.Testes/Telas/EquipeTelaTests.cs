using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Design;
using CDML.Web.Telas.Configuracao;
using TelaDaEquipe = CDML.Web.Telas.Configuracao.Equipe;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// A Equipe (ADENDO v88: Profissionais + Usuários e acessos, cada pessoa uma vez) e o guia "Novo profissional" (dono, 28/11/2026:
/// "a grade e as opções do profissional deveriam vir já no cadastro… colocar como guia"), sobre a prévia. Dados inventados.
/// </summary>
public class EquipeTelaTests : ContextoDasTelas
{
    private IRenderedComponent<TelaDaEquipe> Abrir()
    {
        var t = RenderComponent<TelaDaEquipe>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    private static void Proximo(IRenderedComponent<TelaDaEquipe> t) => NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());

    private static void EsperarPasso(IRenderedComponent<TelaDaEquipe> t, int passo) =>
        Esperar(t, () => t.FindAll($"[data-fluxo=novo-profissional][data-passo='{passo}']").Count == 1);

    private static void AbrirGuia(IRenderedComponent<TelaDaEquipe> t)
    {
        NaFila(t, () => t.Find("[data-acao=novo-profissional]").Click());
        Esperar(t, () => t.FindAll("#pr-nome").Count == 1);
    }

    private static void PreencherQuem(IRenderedComponent<TelaDaEquipe> t, string nome, string numero, string cbo)
    {
        t.Find("#pr-nome").Input(nome);
        t.Find("#pr-numero").Input(numero);
        t.Find("#pr-cbo").Input(cbo);
    }

    [Fact]
    public void Cada_pessoa_aparece_uma_vez_com_o_selo_do_que_falta_e_quem_so_tem_acesso_tambem()
    {
        var t = Abrir();
        t.FindAll("[data-profissional]").Should().HaveCount(3, "os três profissionais ativos da prévia");
        var helena = t.Find("[data-profissional='000101']").ParentElement!;
        helena.TextContent.Should().Contain("Dra. Helena Prado").And.Contain("Clínica geral").And.Contain("CRM 000101/SP").And.Contain("Consultório");
        helena.QuerySelector("[data-selos]")!.TextContent.Should().Contain("Completo", "a prévia dá à Dra. Helena agenda, acesso, preço e repasse");
        t.FindAll("tr").Count(tr => tr.TextContent.Contains("Helena Prado", StringComparison.Ordinal)).Should().Be(1, "o usuário ligado à médica não vira outra linha");

        var bruna = t.Find("[data-profissional='000303']").ParentElement!;
        bruna.QuerySelector("[data-selos-faltam]")!.GetAttribute("data-selos-faltam").Should().Be("Sem agenda|Sem acesso|Sem preço|Sem repasse");
        bruna.QuerySelector("[data-selo-falta]")!.TextContent.Should().StartWith("Sem agenda", "à vista, o primeiro que falta");
        bruna.QuerySelector("[data-selo-mais]")!.TextContent.Should().StartWith("+3").And.Contain("Sem acesso, Sem preço, Sem repasse");
        NaLista(t, "tr", tr => tr.TextContent.Contains("Joana Recepção", StringComparison.Ordinal)).TextContent.Should().Contain("Não atende").And.Contain("Recepção");

        t.Find("[data-filtro-inativos]").Change(true);
        Esperar(t, () => t.FindAll("[data-profissional]").Count == 4);
        t.Find("[data-profissional='000404']").ParentElement!.TextContent.Should().Contain("Desativado");
    }

    [Fact]
    public void O_guia_novo_profissional_grava_tudo_no_cadastrar_e_diz_o_que_ainda_falta()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("[data-flutuante=novo-profissional]").ClassList.Should().Contain("modal--fluxo");
        t.FindAll("[data-passo-do-fluxo]").Select(p => p.GetAttribute("data-passo-do-fluxo")).Should().Equal("quem", "agenda", "acesso", "valores", "resumo");
        t.Find("#pr-uf").TextContent.Should().Contain("SP", "a UF mais usada no cadastro já vem escolhida");

        PreencherQuem(t, "Dra. Lívia Campos", "000505", string.Empty);
        EscolherNoChip(t, "pr-especialidade", "Clínica geral");
        t.Find("#pr-cbo").GetAttribute("value").Should().Be("225125", "o CBO vem sugerido pelos colegas da mesma especialidade");
        Proximo(t);

        EsperarPasso(t, 2);
        t.Find("[data-previa-da-semana]").GetAttribute("data-previa-da-semana").Should().Be("0");
        NaFila(t, () => t.Find("[data-fluxo-pilulas=pg-atalhos] [data-valor=manha-e-tarde]").Click());
        Esperar(t, () => t.Find("[data-previa-da-semana]").GetAttribute("data-previa-da-semana") == "80");
        t.Find("[data-previa-da-semana]").TextContent.Should().Contain("80 horários por semana").And.Contain("08:00–18:00, pausa 12:00–14:00");
        t.Find("[data-previa-total]").TextContent.Should().Contain("80 horários por semana", "o total fica à vista no topo dos dias, sem rolar");
        Proximo(t);

        EsperarPasso(t, 3);
        t.Find("#pr-acesso-CriarAgora").GetAttribute("aria-checked").Should().Be("true", "para o Master, criar o acesso agora já vem escolhido");
        Esperar(t, () => t.FindAll("#pr-email").Count == 1);
        t.Find("#pr-perfil").TextContent.Should().Contain("Consultório", "o perfil Consultório já vem marcado");
        t.Find("#pr-email").Input("livia.campos@exemplo.com.br");
        Proximo(t);

        EsperarPasso(t, 4);
        t.Find("[data-fluxo-corpo]").TextContent.Should().Contain("Repasses", "sem o passo do Financeiro registrado, os valores ficam em Repasses");
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());

        EsperarPasso(t, 5);
        t.Find("[data-resumo-agenda]").TextContent.Should().Contain("80 horários por semana");
        t.Find("[data-resumo-acesso]").TextContent.Should().Contain("livia.campos@exemplo.com.br");
        t.Find("[data-acao=fluxo-principal]").TextContent.Should().Contain("Cadastrar");
        Proximo(t);

        Esperar(t, () => t.FindAll("[data-profissional-cadastrado]").Count == 1);
        t.Find("[data-senha-provisoria]").TextContent.Should().Contain("Senha provisória");
        t.Find("[data-ainda-falta]").TextContent.Should().Contain("Sem preço").And.Contain("Sem repasse").And.NotContain("Sem agenda");
        t.Find("[data-acao=fluxo-principal]").TextContent.Should().Contain("Ver a agenda dele");

        NaFila(t, () => t.Find("[data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-profissional='000505']").Count == 1);
        t.Find("[data-profissional='000505']").ParentElement!.QuerySelector("[data-selos-faltam]")!.GetAttribute("data-selos-faltam").Should().Be("Sem preço|Sem repasse");
    }

    [Fact]
    public void Acesso_recusado_no_cadastrar_volta_ao_passo_acesso_e_nada_fica_gravado()
    {
        var t = Abrir();
        AbrirGuia(t);
        PreencherQuem(t, "Dr. Exemplo Repetido", "000707", "225125");
        Proximo(t);
        EsperarPasso(t, 2);
        NaFila(t, () => t.Find("[data-fluxo-pilulas=pg-atalhos] [data-valor=clinica]").Click());
        Proximo(t);
        EsperarPasso(t, 3);
        NaFila(t, () => t.Find("#pr-acesso-CriarAgora").Click());
        Esperar(t, () => t.FindAll("#pr-email").Count == 1);
        t.Find("#pr-email").Input("joana@exemplo.com.br");
        Proximo(t);
        EsperarPasso(t, 4);
        Proximo(t);
        EsperarPasso(t, 5);
        Proximo(t);

        EsperarPasso(t, 3);
        Esperar(t, () => t.FindAll("#pr-email-erro").Count == 1);
        t.Find("#pr-email-erro").TextContent.Should().Contain("Já existe um usuário com esse e-mail");
        t.FindAll("[data-profissional='000707']").Should().BeEmpty("nada pela metade: o profissional não entra sem o acesso");
    }

    [Fact]
    public void Recusa_do_cadastro_volta_ao_passo_quem_e_e_aparece_junto_do_campo()
    {
        var t = Abrir();
        AbrirGuia(t);
        PreencherQuem(t, "Dra. Lívia Campos", "000101", "2251");
        Proximo(t);
        EsperarPasso(t, 2);
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());
        EsperarPasso(t, 3);
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());
        EsperarPasso(t, 4);
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());
        EsperarPasso(t, 5);
        Proximo(t);

        EsperarPasso(t, 1);
        Esperar(t, () => t.FindAll("#pr-cbo-erro").Count == 1);
        t.Find("#pr-cbo-erro").TextContent.Should().Be("O CBO tem 6 números.");
    }

    [Fact]
    public void O_selo_abre_o_profissional_direto_na_aba_que_falta_e_a_grade_e_a_mesma_peca_da_agenda()
    {
        var t = Abrir();
        var bruna = t.Find("[data-profissional='000303']").ParentElement!;
        NaFila(t, () => bruna.QuerySelector("[data-selo-falta='Sem agenda']")!.Click());

        Esperar(t, () => t.FindAll("[data-flutuante=profissional] [data-aba-do-profissional=agenda]").Count == 1);
        var janela = t.Find("[data-flutuante=profissional]");
        janela.ClassList.Should().Contain("modal--detalhe").And.Contain("modal--acao").And.NotContain("lateral");
        t.FindAll("[data-flutuante=profissional] [data-turnos] [data-dia-da-grade]").Should().HaveCount(7, "a mesma grade semanal da Agenda");
        t.FindAll("[data-flutuante=profissional] [role=tab]").Select(a => a.TextContent).Should().Equal("Quem é", "Agenda", "Acesso", "Valores e repasse");

        NaFila(t, () => t.Find("[data-fluxo-pilulas=pg-atalhos] [data-valor=manha-e-tarde]").Click());
        NaFila(t, () => t.Find("[data-acao=salvar-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=profissional]").Count == 0);
        Esperar(t, () => t.Find("[data-profissional='000303']").ParentElement!.QuerySelector("[data-selos-faltam]")?.GetAttribute("data-selos-faltam")?.Contains("Sem agenda", StringComparison.Ordinal) == false);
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
    public void A_especialidade_se_escolhe_do_cadastro_e_conselho_e_UF_da_tabela_do_TISS()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("#pr-especialidade").TagName.Should().Be("BUTTON", "é escolha no pop-out, não texto livre nem select nativo");
        t.Find("#pr-conselho").TagName.Should().Be("BUTTON", "a sigla vai na guia como código: não se digita");
        NaFila(t, () => t.Find("#pr-especialidade").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Count > 1);
        var opcoes = t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Select(o => o.TextContent).ToList();
        opcoes[0].Should().Contain("Nenhuma", "dá para tirar a especialidade");
        opcoes.Should().Contain(o => o.Contains("Pediatria", StringComparison.Ordinal) && o.Contains("Pediatra", StringComparison.Ordinal))
            .And.NotContain(o => o.Contains("Cardiologia", StringComparison.Ordinal));
        NaFila(t, () => t.Find("#pr-especialidade").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-especialidade]").Count == 0);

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
    public void Sem_a_permissao_de_configurar_so_le_e_sem_ser_Master_nao_ve_quem_so_tem_acesso()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir();
        t.FindAll("[data-acao=novo-profissional]").Should().BeEmpty();
        t.FindAll("[data-acao=editar]").Should().BeEmpty();
        t.FindAll("[data-acao=convidar-pessoa]").Should().BeEmpty();
        t.FindAll("button[data-selo-falta]").Should().BeEmpty("o selo só abre para quem pode configurar");
        t.FindAll("[data-profissional]").Should().HaveCount(3);
        t.Markup.Should().NotContain("Joana Recepção", "quem só tem acesso aparece só para o Master");
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Ana Faturamento";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Ver;
    }
}
