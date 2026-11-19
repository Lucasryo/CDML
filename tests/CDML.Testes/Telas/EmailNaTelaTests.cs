using AngleSharp.Dom;
using Bunit;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tela = CDML.Web.Telas.Configuracao.Integracoes;

namespace CDML.Testes.Telas;

/// <summary>A aba E-mail de Integrações sobre a prévia (modo Arquivo, dados fictícios): estado, e-mail de teste e último teste.</summary>
public class EmailNaTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> AbrirAbaEmail()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/integracoes");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-teste-email]").Count == 1);
        return t;
    }

    [Fact]
    public void Mostra_o_modo_o_remetente_e_que_ainda_nao_houve_teste()
    {
        var t = AbrirAbaEmail();

        t.FindAll("[data-modo-email] input").Single(i => i.HasAttribute("checked")).Parent!.TextContent.Should().StartWith("Arquivo");
        var selo = t.Find("[data-situacao-email] .selo");
        selo.TextContent.Should().Be("Só em arquivo (nada sai)");
        selo.ClassList.Should().Contain("selo--atencao");
        t.Markup.Should().NotContain(">Configurado<", "no modo Arquivo nada sai: o selo não diz \"configurado\"");
        t.Find("[data-remetente]").TextContent.Should().Contain("financeiro@clinica-ficticia.exemplo").And.Contain("Nada sai para o paciente");
        t.FindAll("[data-pendencias-email]").Should().BeEmpty("na prévia nada falta configurar");
        t.Find("[data-ultimo-teste]").TextContent.Should().Contain("Nenhum teste feito ainda");
    }

    [Fact]
    public void Teste_aceito_mostra_o_aviso_de_sucesso_e_vira_o_ultimo_teste_com_data_quem_e_endereco_mascarado()
    {
        var t = AbrirAbaEmail();

        t.Find("#email-teste-para").Input("gestora.ficticia@exemplo.com.br");
        t.Find("[data-acao=enviar-email-teste]").Click();

        Esperar(t, () => t.FindAll("[data-resultado-teste]").Count == 1);
        var aviso = t.Find("[data-resultado-teste]");
        aviso.ClassList.Should().Contain("aviso--sucesso");
        aviso.TextContent.Should().Contain("Nada foi enviado");
        var ultimo = t.Find("[data-ultimo-teste]").TextContent;
        ultimo.Should().Contain("Aceito").And.Contain("12/11/2026 às 10:00").And.Contain("g***@exemplo.com.br");
        ultimo.Should().NotContain("gestora.ficticia@");
        t.FindAll("#email-teste-para-erro").Should().BeEmpty();
    }

    [Fact]
    public void Endereco_invalido_mostra_o_erro_junto_do_campo_e_nada_e_testado()
    {
        var t = AbrirAbaEmail();

        t.Find("#email-teste-para").Input("sem-arroba");
        t.Find("[data-acao=enviar-email-teste]").Click();

        Esperar(t, () => t.FindAll("#email-teste-para-erro").Count == 1);
        t.Find("#email-teste-para-erro").TextContent.Should().Contain("endereço de e-mail válido");
        t.FindAll("[data-resultado-teste]").Should().BeEmpty();
        t.Find("[data-ultimo-teste]").TextContent.Should().Contain("Nenhum teste feito ainda");
    }

    [Fact]
    public void Recusa_do_provedor_aparece_como_erro_e_envio_nao_confirmado_como_atencao()
    {
        var t = AbrirAbaEmail();

        t.Find("#email-teste-para").Input("recusa@exemplo.com.br");
        t.Find("[data-acao=enviar-email-teste]").Click();
        Esperar(t, () => t.FindAll("[data-resultado-teste]").Count == 1);
        t.Find("[data-resultado-teste]").ClassList.Should().Contain("aviso--erro");

        t.Find("#email-teste-para").Input("lento@exemplo.com.br");
        t.Find("[data-acao=enviar-email-teste]").Click();
        Esperar(t, () => t.Find("[data-resultado-teste]").ClassList.Contains("aviso--atencao"));
        t.Find("[data-ultimo-teste]").TextContent.Should().Contain("Não confirmado");
    }

    [Fact]
    public void O_Gerente_configura_o_financeiro_mas_nao_ve_as_abas_de_e_mail_e_WhatsApp()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new UsuarioGerente());
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/integracoes?aba=email");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-clinica], #pix").Count > 0 || t.FindAll("[role=tab]").Count > 0);

        t.FindAll("[role=tab]").Select(a => a.TextContent.Trim()).Should().Equal(["PIX", "Feriados", "Dados da clínica"],
            "configurar o e-mail e o WhatsApp manda mensagem a paciente: segue só do Master (Integracoes.Configurar)");
        t.FindAll("[data-teste-email]").Should().BeEmpty("o endereço ?aba=email não abre a aba que a pessoa não tem");
        t.FindAll("[data-acao=enviar-email-teste]").Should().BeEmpty();
    }

    private sealed class UsuarioGerente : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Bruno Gerente";
        public bool Pode(string permissao) => permissao is CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Ver or CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.Configurar;
    }

    [Fact]
    public void Remover_feriado_da_clinica_pergunta_antes_e_cancelar_nao_remove()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/integracoes?aba=feriados");
        var t = RenderComponent<Tela>();
        var camada = RenderComponent<CDML.Web.Design.CamadaDeDialogos>();
        Esperar(t, () => t.FindAll("[data-acao=novo-feriado]").Count == 1);

        Esperar(t, () => t.FindAll("[data-acao=remover-feriado]").Count > 0);
        var antes = t.FindAll("[data-acao=remover-feriado]").Count;
        var data = t.FindAll("[data-acao=remover-feriado]")[0].Closest("tr")!.QuerySelector("td.num")!.TextContent.Trim();

        NaFila(t, () => t.Find("[data-acao=remover-feriado]").Click());
        camada.WaitForElement("[data-flutuante=confirmacao]").TextContent.Should().Contain($"Remover o feriado de {data}?").And.Contain("volta a ser útil");
        camada.Find("[data-sim]").ClassList.Should().Contain("botao--perigo");
        camada.Find("[data-nao]").Click();
        Esperar(t, () => camada.FindAll("[data-flutuante=confirmacao]").Count == 0);
        t.FindAll("[data-acao=remover-feriado]").Should().HaveCount(antes, "cancelar não remove");

        NaFila(t, () => t.Find("[data-acao=remover-feriado]").Click());
        camada.WaitForElement("[data-sim]").Click();
        Esperar(t, () => t.FindAll("[data-acao=remover-feriado]").Count == antes - 1);
    }
}
