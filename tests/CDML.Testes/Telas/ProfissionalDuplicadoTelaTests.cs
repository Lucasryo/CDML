using Bunit;
using CDML.Aplicacao.Faturamento;
using CDML.Web.Contratos;
using TelaDaEquipe = CDML.Web.Telas.Configuracao.Equipe;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v111 (dono, 04/12/2026): o fim do profissional duplicado, na tela. O guia mostra quem já existe e segura o "Próximo" até a
/// pessoa decidir; "Usar este cadastro" abre o que já existe com o e-mail digitado; a Equipe avisa o par parecido e o Master
/// junta, com a prévia do que passa e o motivo. Sobre a prévia. Dados inventados.
/// </summary>
public class ProfissionalDuplicadoTelaTests : ContextoDasTelas
{
    private IRenderedComponent<TelaDaEquipe> Abrir()
    {
        var t = RenderComponent<TelaDaEquipe>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    private static void AbrirGuia(IRenderedComponent<TelaDaEquipe> t)
    {
        NaFila(t, () => t.Find("[data-acao=nova-pessoa]").Click());
        Esperar(t, () => t.FindAll("#pr-nome").Count == 1);
    }

    private static void Proximo(IRenderedComponent<TelaDaEquipe> t) => NaFila(t, () => t.Find("[data-acao=fluxo-principal]").Click());

    private static void EsperarPasso(IRenderedComponent<TelaDaEquipe> t, string passo) =>
        Esperar(t, () => t.FindAll($"[data-fluxo=nova-pessoa] [data-passo-do-fluxo={passo}].fluxo__etapa--agora").Count == 1);

    /// <summary>O par parecido sem passar pelo guia (como o cadastro que já estava duplicado antes da v111).</summary>
    private async Task DuplicarAsync(string nome, string numero) =>
        (await Services.GetRequiredService<IProfissionaisDaClinica>().SalvarAsync(null, new DadosDoProfissional(nome, "CRM", numero, "SP", "225125"))).Ok.Should().BeTrue();

    [Fact]
    public void O_guia_mostra_quem_ja_existe_segura_o_proximo_e_segue_com_e_outra_pessoa()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.FindAll("[data-ja-existe]").Should().BeEmpty();
        t.Find("#pr-nome").Input("helena prado");
        Esperar(t, () => t.FindAll("[data-ja-existe]").Count == 1);
        var aviso = t.Find("[data-ja-existe]");
        aviso.TextContent.Should().Contain("Já existe: Dra. Helena Prado").And.Contain("CRM 000101/SP").And.Contain("nenhum agendamento").And.Contain("com acesso");
        aviso.QuerySelectorAll("button").Select(b => b.TextContent.Trim()).Should().Equal("Usar este cadastro", "É outra pessoa");
        aviso.QuerySelector("[data-acao=usar-este-cadastro]")!.ClassList.Should().Contain("botao--principal", "usar o que já existe é a ação principal");
        var proximo = t.Find("[data-acao=fluxo-principal]");
        proximo.HasAttribute("disabled").Should().BeTrue("enquanto a pessoa não decide, o guia não segue");
        t.Markup.Should().Contain("Já existe um cadastro parecido: use-o ou diga que é outra pessoa.");

        NaFila(t, () => t.Find("[data-acao=e-outra-pessoa]").Click());
        Esperar(t, () => t.FindAll("[data-ja-existe]").Count == 0);
        t.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeFalse();

        // No passo do conselho, o MESMO registro não oferece "É outra pessoa": o motor recusaria.
        t.Find("#pr-email").Input("helena.outra@exemplo.com.br");
        Proximo(t);
        EsperarPasso(t, "oquefaz");
        NaFila(t, () => t.Find("[data-papel='Profissional de saúde']").Click());
        Proximo(t);
        EsperarPasso(t, "conselho");
        t.Find("#pr-numero").Input("000101");
        Esperar(t, () => t.FindAll("[data-ja-existe]").Count == 1);
        t.Find("[data-ja-existe]").TextContent.Should().Contain("É o mesmo registro: não dá para cadastrar de novo.");
        t.FindAll("[data-acao=e-outra-pessoa]").Should().BeEmpty();
        t.Find("[data-acao=fluxo-principal]").HasAttribute("disabled").Should().BeTrue();

        // Outro número: é outra pessoa mesmo. Cadastra, e a Equipe não avisa o par (a escolha ficou gravada).
        t.Find("#pr-numero").Input("000606");
        Esperar(t, () => t.FindAll("[data-ja-existe]").Count == 0);
        t.Find("#pr-cbo").Input("225125");
        Proximo(t);
        EsperarPasso(t, "valores");
        NaFila(t, () => t.Find("[data-acao=fluxo-pular]").Click());
        EsperarPasso(t, "resumo");
        Proximo(t);
        Esperar(t, () => t.FindAll("[data-profissional-cadastrado]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=fluxo-fechar]").Click());
        Esperar(t, () => t.FindAll("[data-profissional='000606']").Count == 1);
        t.FindAll("[data-possivel-duplicado]").Should().BeEmpty("quem disse que é outra pessoa não é avisado de novo");
    }

    [Fact]
    public void Usar_este_cadastro_abre_o_que_ja_existe_na_aba_acesso_com_o_email_digitado()
    {
        var t = Abrir();
        AbrirGuia(t);
        t.Find("#pr-nome").Input("Rafael Moura");
        t.Find("#pr-email").Input("rafael.moura@exemplo.com.br");
        Esperar(t, () => t.FindAll("[data-ja-existe]").Count == 1);
        t.Find("[data-ja-existe]").TextContent.Should().Contain("Dr. Rafael Moura").And.Contain("sem acesso");

        NaFila(t, () => t.Find("[data-acao=usar-este-cadastro]").Click());
        Esperar(t, () => t.FindAll("[data-aba-do-profissional=acesso] [data-criar-acesso]").Count == 1);
        t.FindAll("[data-fluxo=nova-pessoa]").Should().BeEmpty("o guia do cadastro novo sai: não nasce o segundo cadastro");
        t.Find("[data-flutuante=profissional]").TextContent.Should().Contain("Dr. Rafael Moura");
        t.Find("#pr-email").GetAttribute("value").Should().Be("rafael.moura@exemplo.com.br", "o login digitado vai para o cadastro que já existe");

        NaFila(t, () => t.Find("[data-acao=salvar-profissional]").Click());
        Esperar(t, () => t.FindAll("[data-senha-provisoria]").Count == 1);
        t.FindAll("[data-profissional]").Should().HaveCount(3, "continuam os três: nenhum cadastro novo");
    }

    [Fact]
    public async Task A_equipe_avisa_o_possivel_duplicado_e_o_master_junta_com_previa_e_motivo()
    {
        await DuplicarAsync("Rafael Souza Moura", "000707");
        var perguntas = ResponderSimATudo();
        var t = Abrir();
        var selos = t.FindAll("[data-possivel-duplicado]");
        selos.Should().HaveCount(2, "os dois cadastros parecidos levam o aviso");
        var doNovo = t.Find("[data-profissional='000707'] [data-possivel-duplicado]");
        doNovo.TextContent.Should().Contain("Possível duplicado").And.Contain("juntar com Dr. Rafael Moura");

        NaFila(t, () => doNovo.Click());
        Esperar(t, () => t.FindAll("[data-juntar] [data-o-que-passa]").Count == 1);
        var popout = t.Find("[data-flutuante=juntar-profissionais]");
        popout.ClassList.Should().Contain("modal--detalhe", "pop-out grande");
        popout.QuerySelectorAll("[data-grade-de-opcoes=jp-fica] [role=radio]").Select(o => o.TextContent.Trim()).Should().Equal("Dr. Rafael Moura · CRM 000202/SP", "Rafael Souza Moura · CRM 000707/SP");
        popout.QuerySelector("[data-grade-de-opcoes=jp-fica] [aria-checked=true]")!.TextContent.Should().Contain("Dr. Rafael Moura", "de partida, fica o cadastro que já existia");
        popout.QuerySelector("[data-o-que-passa]")!.TextContent.Should().Contain("Fica").And.Contain("Sai (fica desativado)").And.Contain("Rafael Souza Moura");
        popout.QuerySelector("[data-aviso-da-juncao]").Should().BeNull("a prévia não tem avisos para este par");
        t.Markup.Should().NotContain("@if");

        // Sem o motivo, não junta nem pergunta.
        NaFila(t, () => t.Find("[data-acao=juntar]").Click());
        Esperar(t, () => t.Markup.Contains("Diga por que são a mesma pessoa.", StringComparison.Ordinal));
        perguntas.Should().BeEmpty();

        t.Find("#jp-motivo").Input("Cadastrado de novo junto com o login");
        NaFila(t, () => t.Find("[data-acao=juntar]").Click());
        Esperar(t, () => t.FindAll("[data-juntar]").Count == 0 && t.FindAll("[data-profissional='000707']").Count == 0);
        perguntas.Should().Equal("Juntar Rafael Souza Moura em Dr. Rafael Moura?");
        t.FindAll("[data-possivel-duplicado]").Should().BeEmpty("juntado, o aviso sai");
        t.FindAll("[data-profissional='000202']").Should().ContainSingle();

        t.Find("[data-filtro-inativos]").Change(true);
        Esperar(t, () => t.FindAll("[data-profissional='000707']").Count == 1);
        t.Find("[data-profissional='000707']").ParentElement!.TextContent.Should().Contain("Desativado", "nada se apaga: o que saiu fica desativado");
    }

    [Fact]
    public async Task Trocar_qual_fica_refaz_a_previa_e_pessoas_diferentes_tira_o_aviso()
    {
        await DuplicarAsync("Bruna Lopes Teixeira", "000808");
        var t = Abrir();
        NaFila(t, () => t.Find("[data-profissional='000808'] [data-possivel-duplicado]").Click());
        Esperar(t, () => t.FindAll("[data-juntar] [data-o-que-passa]").Count == 1);
        t.Find("[data-o-que-passa]").TextContent.Should().Contain("Fica").And.Contain("Bruna Teixeira · CRP 000303/SP");

        NaFila(t, () => t.FindAll("[data-grade-de-opcoes=jp-fica] [role=radio]")[1].Click());
        Esperar(t, () => t.FindAll("[data-grade-de-opcoes=jp-fica] [aria-checked=true]").Count == 1
            && t.Find("[data-grade-de-opcoes=jp-fica] [aria-checked=true]").TextContent.Contains("Bruna Lopes Teixeira", StringComparison.Ordinal));
        t.Find("[data-o-que-passa] .resumo-acao__linha--forte").TextContent.Should().Contain("Bruna Lopes Teixeira · CRM 000808/SP", "o que fica agora é o outro");

        NaFila(t, () => t.Find("[data-acao=sao-diferentes]").Click());
        Esperar(t, () => t.FindAll("[data-juntar]").Count == 0 && t.FindAll("[data-possivel-duplicado]").Count == 0);
        t.FindAll("[data-profissional='000808']").Should().ContainSingle("os dois continuam ativos");
        t.FindAll("[data-profissional='000303']").Should().ContainSingle();
    }
}
