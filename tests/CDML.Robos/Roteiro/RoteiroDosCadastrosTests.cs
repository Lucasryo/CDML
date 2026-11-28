using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Os cadastros que o faturamento e o balcão usam: convênio (as regras são dado, não código), profissional, especialidade
/// e o preço do particular. Cada um recusa o dado errado junto do campo e grava uma vez só com o clique duplo.
/// </summary>
public sealed class RoteiroDosCadastrosTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Convenio_configurado_entra_na_lista_com_as_regras() => RodarAsync("Roteiro · convênio", async s =>
    {
        var p = s.Pagina;
        await s.IrParaAsync("/configuracao/convenios");
        var linhas = await p.Locator("tbody tr").CountAsync();

        s.Passo("Novo convênio: o primeiro cadastro ainda sem regras");
        await p.GetByRole(AriaRole.Button, new() { Name = "Novo convênio" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Novo convênio");
        await janela.Locator("#nc-cadastro").SelectOptionAsync(new SelectOptionValue { Index = 1 });

        s.Passo("registro ANS com 3 números: a frase de erro aparece e nada é gravado");
        await janela.Locator("#nc-ans").FillAsync("123");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Configurar convênio" }).ClickAsync();
        await s.EsperarAsync();
        await Expect(janela).ToBeVisibleAsync();
        await Expect(janela.Locator(".erro-msg, [aria-invalid=true]").First).ToBeVisibleAsync();

        s.Passo("ANS 999990, envio em 45 dias, recurso em 30; clique DUPLO em Configurar convênio");
        await janela.Locator("#nc-ans").FillAsync("999990");
        await janela.Locator("#nc-envio").FillAsync("45");
        await janela.Locator("#nc-recurso").FillAsync("30");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Configurar convênio" }).DblClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de configurar o convênio");

        s.Passo("o convênio aparece uma vez, com o ANS e o prazo de envio");
        await Expect(p.Locator("tbody tr")).ToHaveCountAsync(linhas + 1);
        var linha = p.Locator("tbody tr").Filter(new() { HasText = "999990" });
        await Expect(linha).ToHaveCountAsync(1);
        await Expect(linha).ToContainTextAsync("Envio em 45 dias");
    });

    [FatoDoRoteiro]
    public Task Profissional_cadastrado_e_desativado() => RodarAsync("Roteiro · profissional", async s =>
    {
        var p = s.Pagina;
        var nome = $"Dra. Ofélia Fictícia Ramos {Ajuda.Sufixo()}";
        await s.IrParaAsync("/configuracao/equipe");

        // Rodada v89: a Equipe tem UM botão, "Nova pessoa": quem é → o que faz (cartões) → conselho → valores → resumo (v91: o passo Agenda saiu com a grade).
        s.Passo($"Nova pessoa: \"{nome}\", profissional sem acesso ao sistema, CRM 000999/SP");
        await p.GetByRole(AriaRole.Button, new() { Name = "Nova pessoa" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Nova pessoa");
        await janela.Locator("#pr-nome").FillAsync(nome);
        await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(janela).ToHaveAttributeAsync("data-passo", "2");
        await janela.Locator("[data-papel='Profissional sem acesso ao sistema']").ClickAsync();
        await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
        await Expect(janela).ToHaveAttributeAsync("data-passo", "3");
        await janela.Locator("#pr-numero").FillAsync("000999");
        await Ajuda.EscolherAsync(janela, "pr-uf", "São Paulo");

        // Do conselho (passo 3) ao resumo (5): Pular adia os valores; o Cadastrar grava tudo.
        async Task AteOResumoAsync()
        {
            await janela.Locator("[data-acao=fluxo-principal]").ClickAsync();
            for (var passo = 4; passo <= 4; passo++)
            {
                await Expect(janela).ToHaveAttributeAsync("data-passo", passo.ToString(System.Globalization.CultureInfo.InvariantCulture));
                await janela.Locator("[data-acao=fluxo-pular]").ClickAsync();
            }

            await Expect(janela).ToHaveAttributeAsync("data-passo", "5");
        }

        s.Passo("CBO com 2 números: no Cadastrar, o guia volta ao conselho com a frase de erro e nada é gravado");
        await janela.Locator("#pr-cbo").FillAsync("12");
        await AteOResumoAsync();
        await janela.GetByRole(AriaRole.Button, new() { Name = "Cadastrar" }).ClickAsync();
        await Expect(janela).ToHaveAttributeAsync("data-passo", "3");
        await Expect(janela.Locator("#pr-cbo-erro")).ToBeVisibleAsync();

        s.Passo("CBO 225125 e clique DUPLO em Cadastrar");
        await janela.Locator("#pr-cbo").FillAsync("225125");
        await AteOResumoAsync();
        await janela.GetByRole(AriaRole.Button, new() { Name = "Cadastrar" }).DblClickAsync();
        await Expect(janela.Locator("[data-profissional-cadastrado]")).ToBeVisibleAsync();
        await janela.Locator("[data-acao=fluxo-fechar]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de cadastrar");
        var linha = p.Locator("tbody tr").Filter(new() { HasText = nome });
        await Expect(linha).ToHaveCountAsync(1);
        await Expect(linha).ToContainTextAsync("Ativo");

        s.Passo("Desativar (e confirmar, se a tela pedir)");
        await linha.GetByRole(AriaRole.Button, new() { Name = "Desativar" }).ClickAsync();
        var confirmar = p.GetByRole(AriaRole.Alertdialog);
        try
        {
            await confirmar.WaitForAsync(new() { Timeout = 2_000 });
            await confirmar.Locator("button").Last.ClickAsync();
        }
        catch (TimeoutException)
        {
            // sem confirmação: desativar tem volta (Reativar)
        }

        await s.EsperarAsync();
        await s.ConferirAsync("depois de desativar");
        s.Passo("some da lista; com \"Mostrar desativados\", aparece desativado");
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome })).ToHaveCountAsync(0);
        await p.GetByLabel("Mostrar desativados").CheckAsync();
        await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome })).ToContainTextAsync("Desativado");
    });

    [FatoDoRoteiro]
    public Task Especialidade_nova_entra_na_lista_uma_vez() => RodarAsync("Roteiro · especialidade", async s =>
    {
        var p = s.Pagina;
        var nome = $"Medicina do sono {Ajuda.Sufixo()}";
        await s.IrParaAsync("/configuracao/especialidades");
        var especialidades = await Ajuda.ContagemDaAbaAsync(p, "aba-especialidades");

        s.Passo($"Nova especialidade \"{nome}\" e clique DUPLO em Incluir");
        await p.GetByRole(AriaRole.Button, new() { Name = "Nova especialidade" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Nova especialidade");
        await janela.Locator("#es-nome").FillAsync(nome);
        await Expect(janela.Locator("#es-titulo")).ToHaveCountAsync(0); // v90: o título livre saiu; "Quem atende" é só a escolha
        await janela.GetByRole(AriaRole.Button, new() { Name = "Incluir" }).DblClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de incluir");

        s.Passo("a especialidade aparece uma vez, no fim da lista (sem ordem, vai para o fim): última página");
        await Expect(p.Locator("#aba-especialidades")).ToContainTextAsync((especialidades + 1).ToString(Ajuda.PtBr));
        var paginas = p.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^Página \d+$") });
        if (await paginas.CountAsync() > 0)
        {
            await paginas.Last.ClickAsync();
            await s.EsperarAsync();
        }

        await Expect(p.Locator("tbody tr").Filter(new() { HasText = nome })).ToHaveCountAsync(1);
    });

    [FatoDoRoteiro]
    public Task Preco_novo_do_particular_vale_a_partir_de_hoje() => RodarAsync("Roteiro · preço do particular", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Exame de rotina {Ajuda.Sufixo()}";
        await s.IrParaAsync("/configuracao/particular");
        var vigentes = await Ajuda.ContagemDaAbaAsync(p, "aba-vigentes");

        s.Passo($"Novo preço: Exame, \"{descricao}\", R$ 199,90, a partir de hoje (o dia já vem preenchido)");
        await p.GetByRole(AriaRole.Button, new() { Name = "Novo preço" }).ClickAsync();
        var janela = Ajuda.Janela(p, "Novo preço do particular");
        await Expect(janela.Locator("#np-de")).ToHaveValueAsync(Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr));
        await janela.Locator("#np-tipo-Exame").ClickAsync();
        await janela.Locator("#np-descricao").FillAsync(descricao);
        await janela.Locator("#np-valor").FillAsync("199,90");
        s.Passo("clique DUPLO em Incluir o preço");
        await janela.GetByRole(AriaRole.Button, new() { Name = "Incluir o preço" }).DblClickAsync();
        await Expect(janela).ToBeHiddenAsync();
        await s.ConferirAsync("depois de incluir o preço");

        s.Passo("o preço vale hoje, uma vez");
        await Expect(p.Locator("#aba-vigentes")).ToContainTextAsync((vigentes + 1).ToString(Ajuda.PtBr));
        var linha = p.Locator("tbody tr").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1);
        await Expect(linha).ToContainTextAsync("199,90");
    });
}
