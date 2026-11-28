using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Usuários e acessos, no banco de verdade (não é prévia): a gestora convida uma recepcionista; ela entra pela primeira
/// vez num navegador separado (senha provisória, senha nova, aplicativo) e a barreira de cada tela, que lê o perfil REAL
/// dela, deixa abrir a recepção e fecha o dinheiro e os acessos.
/// </summary>
public sealed class RoteiroDosAcessosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private static readonly string[] TelasQueARecepcaoNaoAbre = ["/pagar", "/receber", "/caixa", "/faturamento/guias", "/acessos"];

    [FatoDoRoteiro]
    public Task Recepcionista_convidada_entra_e_so_abre_as_telas_dela() => RodarAsync("Roteiro · acesso da recepção", async s =>
    {
        var p = s.Pagina;
        var sufixo = Ajuda.Sufixo();
        var email = $"recepcao.{sufixo}@clinica.exemplo";
        await s.IrParaAsync("/acessos");
        var pessoas = await Ajuda.ContagemDaAbaAsync(p, "aba-Pessoas");

        // Rodada v89: UM jeito de cadastrar gente, a "Nova pessoa" da Equipe: quem é → o que faz (cartão Recepção) → resumo.
        s.Passo($"Nova pessoa: Rita Fictícia {sufixo}, {email}, Recepção (clique duplo no Cadastrar)");
        await p.Locator("[data-acao=nova-pessoa]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Nova pessoa");
        await janela.Locator("#pr-nome").FillAsync($"Rita Fictícia {sufixo}");
        await janela.Locator("#pr-email").FillAsync(email);
        await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await janela.Locator("[data-papel='Recepção']").ClickAsync();
        await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(janela.Locator("[data-resumo-papel]")).ToContainTextAsync("Recepção");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Cadastrar" }).DblClickAsync();
        await Expect(janela.Locator("[data-pessoa-cadastrada]")).ToBeVisibleAsync();
        var senhaProvisoria = (await janela.Locator("[data-senha-provisoria] code").InnerTextAsync()).Trim();
        await s.ConferirAsync("depois de criar o acesso");
        await janela.Locator("[data-acao=fluxo-fechar]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync();

        s.Passo("um acesso só, na lista de Usuários e acessos");
        await s.IrParaAsync("/acessos");
        await Expect(p.Locator("#aba-Pessoas")).ToContainTextAsync((pessoas + 1).ToString(Ajuda.PtBr));
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = email })).ToHaveCountAsync(1);

        s.Passo("noutro navegador, a recepcionista faz o primeiro acesso");
        await using var dela = await Ambiente.Navegador.NewContextAsync(new() { BaseURL = Ambiente.Servidor.Endereco, Locale = "pt-BR" });
        var pagina = await dela.NewPageAsync();
        await AmbienteDosRobos.PrimeiroAcessoAsync(pagina, email, senhaProvisoria, "girassol-amarelo-no-balcao-41");

        s.Passo("ela abre a Recepção do dia");
        await pagina.GotoAsync("/recepcao");
        await Expect(pagina.GetByRole(AriaRole.Heading, new() { Name = "Recepção", Level = 1 })).ToBeVisibleAsync();

        foreach (var tela in TelasQueARecepcaoNaoAbre)
        {
            s.Passo($"ela tenta {tela}: a barreira fecha");
            await pagina.GotoAsync(tela);
            await pagina.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Expect(pagina).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("acesso-negado"));
        }
    });
}
