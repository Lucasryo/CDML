using Bunit;
using CDML.Web.Telas.Configuracao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Robô das mudanças, v91 (regra do dono): nunca chave de modelo na tela. Os modelos do WhatsApp aparecem com o exemplo preenchido
/// ("Olá, Maria! Seu horário na Clínica Exemplo com Dra. Ana…"); as chaves só existem na definição que vai para a Meta (copiada,
/// nunca à vista). Prévia com dados fictícios.
/// </summary>
public class ModeloSemChaveNaTelaTests : ContextoDasTelas
{
    [Fact]
    public void A_aba_do_WhatsApp_mostra_o_modelo_preenchido_e_copia_a_definicao_com_as_chaves()
    {
        JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetVoidResult();
        Services.GetRequiredService<NavigationManager>().NavigateTo("configuracao/integracoes?aba=whatsapp");
        var t = RenderComponent<CDML.Web.Telas.Configuracao.Integracoes>();
        Esperar(t, () => t.FindAll("[data-exemplo-do-modelo]").Count > 0);

        t.Find("[data-whatsapp]").TextContent.Should().NotContain("{{").And.NotContain("}}", "nenhuma chave à vista");
        t.Find("[data-modelo=cdml_confirmacao_de_horario] [data-exemplo-do-modelo]").TextContent
            .Should().StartWith("Olá, Maria! Seu horário na Clínica Exemplo com Dra. Ana está marcado para terça-feira, 01/12, às 09:30.");

        NaFila(t, () => t.Find("[data-modelo=cdml_confirmacao_de_horario] [data-acao=copiar-para-a-meta]").Click());
        var copiado = JSInterop.Invocations["navigator.clipboard.writeText"].Single().Arguments[0] as string;
        copiado.Should().StartWith("Olá, {{primeiro_nome}}! Seu horário na {{clinica}}", "a definição exata vai para a Meta, só pela área de transferência");
        t.Find("[data-modelo=cdml_confirmacao_de_horario] [data-acao=copiar-para-a-meta]").TextContent.Should().Be("Copiado");
    }

    [Fact]
    public void Modelos_do_CRM_sem_chave_na_lista_nem_nas_variaveis_e_a_variavel_entra_no_texto_pelo_botao()
    {
        var t = RenderComponent<AbaDoCrmWhatsApp>();
        Esperar(t, () => t.FindAll("[data-crm-whatsapp]").Count == 1);
        t.Find("[data-crm-whatsapp]").TextContent.Should().NotContain("{{").And.NotContain("primeiro_nome", "a coluna Variáveis diz o nome que a pessoa lê");

        NaFila(t, () => t.Find("[data-acao=novo-modelo]").Click());
        Esperar(t, () => t.FindAll("#mc-corpo").Count == 1);
        t.Find("[data-flutuante=modelo-crm]").TextContent.Should().NotContain("{{", "nem a dica nem a lista de variáveis mostram chave");
        NaFila(t, () => t.Find("#mc-corpo").Input("Olá,"));
        NaFila(t, () => t.Find("[data-variavel=primeiro_nome]").Click());
        t.Find("#mc-corpo").GetAttribute("value").Should().Be("Olá, {{primeiro_nome}}", "a chave fica na definição, que vai para a Meta");
        t.Find("[data-previa-do-modelo]").TextContent.Should().Contain("Olá, Ana").And.NotContain("{{");
        t.Find("[data-flutuante=modelo-crm]").TextContent.Should().NotContain("{{");
    }
}
