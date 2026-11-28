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

    private static readonly string[] SoQuemEOQueFaz = ["quem", "oquefaz", "resumo"];

    private static void Proximo(IRenderedComponent<TelaDaEquipe> t) => NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());

    private static void EsperarPasso(IRenderedComponent<TelaDaEquipe> t, string passo) =>
        Esperar(t, () => t.FindAll($"[data-fluxo=nova-pessoa] [data-passo-do-fluxo={passo}].fluxo__etapa--agora").Count == 1);

    private static void AbrirGuia(IRenderedComponent<TelaDaEquipe> t)
    {
        NaFila(t, () => t.Find("[data-acao=nova-pessoa]").Click());
        Esperar(t, () => t.FindAll("#pr-nome").Count == 1);
    }

    /// <summary>Quem é (nome e e-mail) → o que faz (o cartão) → próximo.</summary>
    private static void QuemEOQueFaz(IRenderedComponent<TelaDaEquipe> t, string nome, string? email, string cartao)
    {
        t.Find("#pr-nome").Input(nome);
        if (email is not null) t.Find("#pr-email").Input(email);
        Proximo(t);
        EsperarPasso(t, "oquefaz");
        NaFila(t, () => t.Find($"[data-papel='{cartao}']").Click());
        Proximo(t);
    }

    private static void Conselho(IRenderedComponent<TelaDaEquipe> t, string numero, string cbo)
    {
        EsperarPasso(t, "conselho");
        t.Find("#pr-numero").Input(numero);
        t.Find("#pr-cbo").Input(cbo);
    }

    private static void PularAteOResumo(IRenderedComponent<TelaDaEquipe> t)
    {
        while (t.FindAll("[data-fluxo=nova-pessoa] [data-passo-do-fluxo=resumo].fluxo__etapa--agora").Count == 0)
            NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());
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
        t.FindAll("[data-acao=nova-pessoa]").Should().ContainSingle("v89: um botão só");
        t.FindAll("[data-acao=novo-profissional], [data-acao=convidar-pessoa]").Should().BeEmpty();
        NaLista(t, "tr", tr => tr.TextContent.Contains("Joana Recepção", StringComparison.Ordinal)).TextContent.Should().Contain("Não atende").And.Contain("Recepção");

        t.Find("[data-filtro-inativos]").Change(true);
        Esperar(t, () => t.FindAll("[data-profissional]").Count == 4);
        t.Find("[data-profissional='000404']").ParentElement!.TextContent.Should().Contain("Desativado");
    }

    [Fact]
    public void Nova_pessoa_profissional_de_saude_grava_tudo_no_cadastrar_e_diz_o_que_ainda_falta()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("[data-flutuante=nova-pessoa]").ClassList.Should().Contain("modal--fluxo");
        t.FindAll("[data-passo-do-fluxo]").Select(p => p.GetAttribute("data-passo-do-fluxo")).Should().Equal(SoQuemEOQueFaz, "antes de escolher, não há os passos do profissional");

        QuemEOQueFaz(t, "Dra. Lívia Campos", "livia.campos@exemplo.com.br", "Profissional de saúde");
        t.FindAll("[data-passo-do-fluxo]").Select(p => p.GetAttribute("data-passo-do-fluxo")).Should().Equal("quem", "oquefaz", "conselho", "agenda", "valores", "resumo");
        Conselho(t, "000505", string.Empty);
        t.Find("#pr-uf").TextContent.Should().Contain("SP", "a UF mais usada no cadastro já vem escolhida");
        EscolherNoChip(t, "pr-especialidade", "Clínica geral");
        t.Find("#pr-cbo").GetAttribute("value").Should().Be("225125", "o CBO vem sugerido pelos colegas da mesma especialidade");
        Proximo(t);

        EsperarPasso(t, "agenda");
        NaFila(t, () => t.Find("[data-fluxo-pilulas=pg-atalhos] [data-valor=manha-e-tarde]").Click());
        Esperar(t, () => t.Find("[data-previa-da-semana]").GetAttribute("data-previa-da-semana") == "80");
        t.Find("[data-previa-total]").TextContent.Should().Contain("80 horários por semana", "o total fica à vista no topo dos dias, sem rolar");
        t.Find("[data-titulo-dos-dias]").TextContent.Should().NotContain("@").And.NotContain("{", "nada do Razor aparece na tela (Qualidade, v89)");
        t.Markup.Should().NotContain("@if", "nenhum @if do Razor vira texto no HTML");
        Proximo(t);

        EsperarPasso(t, "valores");
        t.Find("[data-fluxo-corpo]").TextContent.Should().Contain("Repasses", "sem o passo do Financeiro registrado, os valores ficam em Repasses");
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());

        EsperarPasso(t, "resumo");
        t.Find("[data-resumo-papel]").TextContent.Should().Contain("Profissional de saúde");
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
    public void Nova_pessoa_da_recepcao_so_ganha_o_acesso_e_o_painel_de_chamada_fica_no_mais()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("#pr-nome").Input("Rita Recepção Fictícia");
        t.Find("#pr-email").Input("rita@exemplo.com.br");
        Proximo(t);
        EsperarPasso(t, "oquefaz");
        var cartoes = t.FindAll("[data-papel]").Select(c => c.GetAttribute("data-papel")).ToList();
        cartoes.Should().Contain(["Recepção", "Profissional de saúde", "Enfermagem", "Financeiro", "Gerente", "Master", "Profissional sem acesso ao sistema"]);
        cartoes.Should().NotContain("Painel de chamada", "é conta de TV, não pessoa: fica no Mais");
        NaFila(t, () => t.Find("[data-acao=mais-perfis]").Click());
        Esperar(t, () => t.FindAll("[data-papel='Painel de chamada']").Count == 1);
        t.Find("[data-papel='Recepção']").TextContent.Should().Contain("Agenda, chegada e recebimento no balcão", "UMA linha curta por cartão (QA v89)");
        t.Find("[data-papel='Recepção']").GetAttribute("title").Should().Contain("Pacientes, agenda", "o detalhe do que a pessoa vê fica na dica");
        t.Find("[data-papel='Gerente']").TextContent.Should().Contain("Tudo, menos acessos e integrações");

        NaFila(t, () => t.Find("[data-papel='Recepção']").Click());
        Proximo(t);
        EsperarPasso(t, "resumo");
        t.FindAll("[data-passo-do-fluxo]").Select(p => p.GetAttribute("data-passo-do-fluxo")).Should().Equal(SoQuemEOQueFaz, "quem não atende não passa pelos passos do profissional");
        Proximo(t);
        Esperar(t, () => t.FindAll("[data-pessoa-cadastrada]").Count == 1);
        t.Find("[data-senha-provisoria]").TextContent.Should().Contain("rita@exemplo.com.br");
        NaFila(t, () => t.Find("[data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("tr").Any(tr => tr.TextContent.Contains("Rita Recepção Fictícia", StringComparison.Ordinal)));
    }

    [Fact]
    public void Profissional_sem_acesso_ao_sistema_dispensa_o_email_e_nao_ganha_login()
    {
        var t = Abrir();
        AbrirGuia(t);
        QuemEOQueFaz(t, "Dr. Sem Login Exemplo", null, "Profissional sem acesso ao sistema");
        Conselho(t, "000808", "225125");
        Proximo(t);
        PularAteOResumo(t);
        t.Find("[data-resumo-acesso]").TextContent.Should().Contain("Não entra no sistema");
        Proximo(t);
        Esperar(t, () => t.FindAll("[data-profissional-cadastrado]").Count == 1);
        t.FindAll("[data-senha-provisoria]").Should().BeEmpty("sem acesso, sem senha");
        NaFila(t, () => t.Find("[data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-profissional='000808']").Count == 1);
        t.Find("[data-profissional='000808']").ParentElement!.TextContent.Should().Contain("Sem acesso");
    }

    [Fact]
    public void Prova_negativa_sem_escolher_o_que_faz_nao_segue_e_com_email_repetido_volta_ao_o_que_faz_sem_gravar()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("#pr-nome").Input("Dr. Exemplo Repetido");
        t.Find("#pr-email").Input("joana@exemplo.com.br");
        Proximo(t);
        EsperarPasso(t, "oquefaz");
        t.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue("sem cartão escolhido, o Próximo fica desligado (QA v89)");
        t.Find("[data-motivo-do-botao]").TextContent.Should().Be("Escolha o que a pessoa faz.");

        NaFila(t, () => t.Find("[data-papel='Profissional de saúde']").Click());
        Proximo(t);
        Conselho(t, "000707", "225125");
        Proximo(t);
        PularAteOResumo(t);
        Proximo(t);

        EsperarPasso(t, "oquefaz");
        Esperar(t, () => t.FindAll("#pr-email-acesso-erro").Count == 1);
        t.Find("#pr-email-acesso-erro").TextContent.Should().Contain("Já existe um usuário com esse e-mail");
        t.FindAll("[data-profissional='000707']").Should().BeEmpty("nada pela metade: o profissional não entra sem o acesso");
    }

    [Fact]
    public void Recusa_do_cadastro_volta_ao_passo_do_conselho_e_aparece_junto_do_campo()
    {
        var t = Abrir();
        AbrirGuia(t);
        QuemEOQueFaz(t, "Dra. Lívia Campos", null, "Profissional sem acesso ao sistema");
        Conselho(t, "000101", "2251");
        Proximo(t);
        PularAteOResumo(t);
        Proximo(t);

        EsperarPasso(t, "conselho");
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
        QuemEOQueFaz(t, "Dra. Exemplo Especialidade", null, "Profissional sem acesso ao sistema");
        EsperarPasso(t, "conselho");
        t.Find("#pr-especialidade").TagName.Should().Be("BUTTON", "é escolha no pop-out, não texto livre nem select nativo");
        t.Find("#pr-conselho").TagName.Should().Be("BUTTON", "a sigla vai na guia como código: não se digita");
        NaFila(t, () => t.Find("#pr-especialidade").Click());
        Esperar(t, () => t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Count > 1);
        var opcoes = t.FindAll("[data-escolha-popout=pr-especialidade] [role=option]").Select(o => o.TextContent).ToList();
        opcoes[0].Should().Contain("Nenhuma", "dá para tirar a especialidade");
        opcoes.Should().Contain(o => o.Contains("Pediatria", StringComparison.Ordinal))
            .And.NotContain(o => o.Contains("Pediatra", StringComparison.Ordinal), "v90: o título livre da especialidade saiu (fica no banco, sem uso)")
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
        t.FindAll("[data-acao=nova-pessoa]").Should().BeEmpty();
        t.FindAll("[data-acao=editar]").Should().BeEmpty();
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
