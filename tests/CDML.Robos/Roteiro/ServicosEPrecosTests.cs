using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// v93 (dono, 29/11/2026): Serviços e preços num lugar só. Pelo caminho real (menu Configuração › Serviços e preços), perfil
/// Master da prévia: o Novo serviço curto cria o exame com o preço; a célula do convênio recebe o preço na própria lista (Enter
/// grava); o endereço antigo da Tabela do particular leva à tela nova. Substitui os robôs da Tabela do particular (v89–v91).
/// </summary>
public sealed class ServicosEPrecosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Novo_exame_com_preco_e_preco_do_convenio_na_celula() => RodarAsync("Roteiro · serviços e preços", async s =>
    {
        var p = s.Pagina;
        var nome = $"Exame fictício {Ajuda.Sufixo()}";
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Configuração", "Serviços e preços");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/servicos-e-precos"), new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-servicos] tr[data-linha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo($"Novo serviço: Exame \"{nome}\", Particular R$ 131,00");
        await p.Locator("[data-acao=novo-servico]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Novo serviço");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await janela.Locator("[data-novo-tipo=exame]").ClickAsync();
        await Expect(janela.Locator("[data-novo-tipo=exame]")).ToHaveAttributeAsync("aria-checked", "true", new() { Timeout = 10_000 });
        await Expect(janela.Locator("input#ns-nome")).ToBeVisibleAsync(new() { Timeout = 10_000 });   // o nome livre (v95: em todos os tipos)
        await janela.Locator("input#ns-nome").FillAsync(nome);
        await janela.Locator("#ns-preco-particular").FillAsync("131,00");
        await janela.Locator("#ns-preco-particular").PressAsync("Tab");
        await janela.Locator("[data-acao=salvar-servico]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await s.ConferirAsync("depois de criar o exame");

        s.Passo("a lista vai à pílula Exames e a linha tem o preço do particular");
        await p.Locator("#sp-busca").FillAsync(nome);
        var linha = p.Locator("[data-servicos] tr[data-linha]").Filter(new() { HasText = nome });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        // A linha já existe na lista inteira: espera a lista FILTRADA chegar (só ela) antes de clicar. O clique que sai
        // entre a busca e o redesenho se perde no Blazor (o botão da lista velha já não vale): falha da junção da v113.
        await Expect(p.Locator("[data-servicos] tr[data-linha]")).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await Expect(linha.Locator("td[data-celula=particular]")).ToContainTextAsync("131,00");

        s.Passo("o preço do primeiro convênio entra na própria célula (Enter grava)");
        var celula = linha.Locator("td.col-preco:not([data-celula=particular])").First;
        await celula.Locator("[data-acao=editar-preco]").ClickAsync();
        var campo = p.Locator("#sp-celula");
        await Expect(campo).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await campo.FillAsync("97,00");
        await campo.PressAsync("Enter");
        await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Expect(celula).ToContainTextAsync("97,00", new() { Timeout = 15_000 });
        await s.ConferirAsync("depois do preço na célula");

        s.Passo("o serviço aberto mostra o histórico com o preço");
        await linha.Locator("[data-servico]").ClickAsync();
        var aberto = p.Locator("[data-servico-aberto]");
        await Expect(aberto).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(p.Locator("[data-historico] summary")).ToContainTextAsync("Histórico de preços · 2");

        // v95.1 (dono: "remover e excluir preços e serviços"): o caminho real, pelo menu da linha e pela célula.
        s.Passo("Remover preço na célula: o preço nunca cobrado sai e a célula volta a \"—\"");
        await p.Keyboard.PressAsync("Escape");
        await Expect(aberto).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        await linha.Locator("td[data-celula=particular] [data-acao=editar-preco]").ClickAsync();
        await Expect(campo).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await p.Locator("[data-acao=remover-preco]").ClickAsync();
        await p.Locator("[data-sim]").ClickAsync();
        await Expect(campo).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await Expect(linha.Locator("td[data-celula=particular]")).ToHaveTextAsync(new Regex("—"), new() { Timeout = 15_000 });

        s.Passo("nunca usado: o menu \"…\" da linha tem Excluir; confirmado, a linha some");
        await linha.Locator("[data-menu-da-linha]").ClickAsync();
        await Expect(p.Locator("[data-item-do-menu=remover-servico]")).ToHaveCountAsync(0);
        await p.Locator("[data-item-do-menu=excluir-servico]").ClickAsync();
        await Expect(p.Locator("[data-sim]")).ToHaveTextAsync("Excluir", new() { Timeout = 10_000 });
        await p.Locator("[data-sim]").ClickAsync();
        await Expect(linha).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        await s.ConferirAsync("depois de excluir");
    });

    [FatoDoRoteiro]
    public Task Endereco_antigo_da_tabela_do_particular_leva_a_tela_nova() => RodarAsync("Roteiro · rotas antigas dos preços", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        s.Passo("/configuracao/especialidades → Serviços e preços, nas Consultas");
        await s.IrParaAsync("/configuracao/especialidades");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/servicos-e-precos\\?grupo=consultas"), new() { Timeout = 15_000 });
        await Expect(p.Locator("[data-servicos][data-grupo=consultas]")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        s.Passo("/configuracao/particular → Serviços e preços");
        await s.IrParaAsync("/configuracao/particular");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/servicos-e-precos$"), new() { Timeout = 15_000 });
        await s.ConferirAsync("rotas antigas");
    });
}
