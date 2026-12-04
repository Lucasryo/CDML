using Bunit;
using CDML.Aplicacao.Gestao;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Situacao;
using CDML.Web.Telas.Gestao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v113, Erros do sistema na tela (bUnit, sobre a prévia): a lista agrupada com contagem, tela e versão; "Marcar como resolvido"
/// tira da lista e deixa trilha na auditoria; o resolvido que volta reabre; quem não é Master não lê. Dados fictícios.
/// </summary>
public class CaixaDeErrosTelaTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Quando = new(2026, 12, 4, 14, 0, 0, TimeSpan.Zero);

    private static ErroVisto Visto(char letra, string tipo, string local, long vezes, string tela = "/recepcao") =>
        new(new string(letra, 64), tipo, local, $"CDML.Aplicacao.{local}\nCDML.Web.Telas.Algo.AbrirAsync", tela, "1.0.0+abc1234", vezes, Quando, Quando.AddMinutes(vezes));

    private IServicoDaCaixaDeErros Caixa => Services.GetRequiredService<IServicoDaCaixaDeErros>();

    private IRenderedComponent<CaixaDeErrosDoSistema> Abrir()
    {
        var t = RenderComponent<CaixaDeErrosDoSistema>();
        Esperar(t, () => t.FindAll("[data-resumo-da-caixa]").Count == 1);
        return t;
    }

    [Fact]
    public void Sem_erro_nenhum_diz_que_nao_ha_e_a_visao_mora_na_porta_da_auditoria()
    {
        var t = Abrir();
        t.Markup.Should().Contain("Nenhum erro em aberto");
        t.Find("[data-numero=abertos]").TextContent.Should().Be("0");
        t.Find("[data-porta=auditoria]").Should().NotBeNull();
    }

    [Fact]
    public async Task Lista_agrupada_do_mais_recente_ao_mais_antigo_com_vezes_tela_e_versao()
    {
        await Caixa.SomarAsync([Visto('a', "InvalidOperationException", "ServicoDoBalcao.ReceberAsync", 3), Visto('b', "TimeoutException", "ConsultasDaAgenda.DiaAsync", 1, "/recepcao/agenda")]);
        await Caixa.SomarAsync([Visto('a', "InvalidOperationException", "ServicoDoBalcao.ReceberAsync", 4, "/recepcao/caixa")]);

        var t = Abrir();

        t.Find("[data-numero=abertos]").TextContent.Should().Be("2");
        var erros = t.FindAll("[data-erro]");
        erros.Select(e => e.QuerySelector("[data-tipo]")!.TextContent).Should().Equal("InvalidOperationException", "TimeoutException");
        erros[0].QuerySelector("[data-vezes]")!.TextContent.Should().Be("7 vezes");
        erros[1].QuerySelector("[data-vezes]")!.TextContent.Should().Be("1 vez");
        erros[0].QuerySelector("[data-local]")!.TextContent.Should().Contain("ServicoDoBalcao.ReceberAsync");
        erros[0].QuerySelector("[data-quando]")!.TextContent.Should().Contain("/recepcao/caixa").And.Contain("1.0.0+abc1234").And.Contain("04/12/2026 às 11:04", "a hora é a de Brasília");
        erros[0].QuerySelectorAll("[data-pilha] li").Should().HaveCount(2);
    }

    [Fact]
    public async Task Marcar_como_resolvido_tira_da_lista_deixa_trilha_e_o_erro_reabre_se_voltar()
    {
        await Caixa.SomarAsync([Visto('c', "NullReferenceException", "ServicoDaFicha.AbrirAsync", 2)]);
        var t = Abrir();

        await t.Find("[data-acao=resolver-erro]").ClickAsync(new());
        Esperar(t, () => t.FindAll("[data-erro]").Count == 0);

        t.Find("[data-numero=abertos]").TextContent.Should().Be("0");
        t.Find("[data-numero=resolvidos]").TextContent.Should().Be("1");
        var hoje = Services.GetRequiredService<IRelogio>().Hoje;
        var trilha = await Services.GetRequiredService<IConsultasDaAuditoria>().ListarAsync(new FiltroDaAuditoria(hoje.AddDays(-1), hoje.AddDays(1), Busca: "NullReferenceException"));
        trilha.Itens.Should().Contain(l => l.Acao == "sistema.erro-resolvido" && l.Texto.Contains("ServicoDaFicha.AbrirAsync"));

        await t.Find("[data-acao=mostrar-resolvidos]").ClickAsync(new());
        Esperar(t, () => t.FindAll("[data-erro][data-resolvido=sim]").Count == 1);
        t.Find("[data-erro]").TextContent.Should().Contain("Resolvido").And.Contain("resolvido por");
        t.FindAll("[data-acao=resolver-erro]").Should().BeEmpty("o resolvido não tem mais o botão");

        var depois = Services.GetRequiredService<IRelogio>().Agora.AddMinutes(1);
        await Caixa.SomarAsync([Visto('c', "NullReferenceException", "ServicoDaFicha.AbrirAsync", 1) with { PrimeiraVez = depois, UltimaVez = depois }]);
        var lista = await Caixa.ListarAsync(false);
        lista.Abertos.Should().Be(1);
        lista.Erros.Single().Vezes.Should().Be(3);
        lista.Erros.Single().Reaberturas.Should().Be(1);
    }

    [Fact]
    public void Caixa_que_nao_consegue_gravar_diz_isso_na_tela_em_vez_de_parecer_vazia()
    {
        var porGravar = Services.GetRequiredService<CDML.Web.Situacao.ErrosPorGravar>();
        porGravar.SomarVisto(Visto('e', "InvalidOperationException", "X.Y", 3));
        porGravar.GravacaoFalhou(Quando);
        porGravar.GravacaoFalhou(Quando.AddMinutes(20));   // a segunda falha seguida não muda o "desde"

        var t = Abrir();

        t.Find("[data-caixa-sem-gravar]").TextContent.Should().Contain("não está gravando desde 04/12/2026 às 11:00").And.Contain("3 erros esperam a gravação");
        t.Markup.Should().NotContain("Nenhum erro em aberto", "caixa vazia por não gravar não pode se ler como sistema sem erro");
        t.Markup.Should().Contain("Nada gravado na caixa");

        // Prova negativa: a gravação voltou, o aviso sai e o vazio volta a ser o de sempre.
        porGravar.GravacaoDeuCerto();
        var depois = Abrir();
        depois.FindAll("[data-caixa-sem-gravar]").Should().BeEmpty();
        depois.Markup.Should().Contain("Nenhum erro em aberto");
    }

    [Theory]
    [InlineData("recepcao")]
    [InlineData("financeiro")]
    [InlineData("gerente")]
    public async Task Quem_nao_e_master_nao_le_nem_resolve(string perfil)
    {
        await Caixa.SomarAsync([Visto('d', "InvalidOperationException", "X.Y", 1)]);
        var id = (await Caixa.ListarAsync(false)).Erros.Single().Id;
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, perfil).Should().BeTrue();

        await FluentActions.Awaiting(() => Caixa.ListarAsync(false)).Should().ThrowAsync<UnauthorizedAccessException>();
        (await Caixa.ResolverAsync(id)).Sucesso.Should().BeFalse();

        VerComoMaster();
        (await Caixa.ListarAsync(false)).Abertos.Should().Be(1, "a recusa não resolveu nada");
    }
}
