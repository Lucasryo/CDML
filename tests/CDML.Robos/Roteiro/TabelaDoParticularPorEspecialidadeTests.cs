using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Preço do particular por tipo e especialidade (dono, 24/11/2026; v89, ponto 4: a "Modalidade" saiu). Pelo caminho real:
/// perfil Master fixado na prévia, menu Configuração › Tabela do particular, "Novo preço" com a especialidade (#np-especialidade),
/// descrição, preço e data; incluído, a linha aparece com a Especialidade preenchida. Prova negativa: nem o pop-out nem a
/// tabela falam em "Modalidade".
/// </summary>
public sealed class TabelaDoParticularPorEspecialidadeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Preco_por_especialidade_entra_na_tabela_sem_modalidade() => RodarAsync("Roteiro · preço por especialidade", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Consulta fictícia por especialidade {Ajuda.Sufixo()}";

        // O "ver como" da prévia fica no servidor, por usuário, e o robô anterior pode ter deixado outro perfil: fixa o Master.
        // O endereço redireciona ao Início, com o menu (a página do robô nasce em branco).
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Configuração", "Tabela do particular");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/particular"), new() { Timeout = 15_000 });

        var historico = await Ajuda.ContagemDaAbaAsync(p, "aba-todos");
        s.Passo("Novo preço");
        await p.Locator("[data-acao=novo-preco]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Novo preço do particular");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo("especialidade; a \"Modalidade\" não aparece mais");
        await Expect(janela.Locator("#np-tipo-atendimento")).ToHaveCountAsync(0);
        await Expect(janela.GetByText("Modalidade")).ToHaveCountAsync(0);
        var especialidade = await EscolherAsync(janela, "np-especialidade");
        s.Passo($"escolhida: {especialidade}");

        s.Passo($"descrição \"{descricao}\", R$ 230,00, a partir de hoje");
        await janela.Locator("#np-descricao").FillAsync(descricao);
        await janela.Locator("#np-valor").FillAsync("230,00");
        await janela.Locator("#np-de").FillAsync(Ajuda.Hoje.ToString("dd/MM/yyyy", Ajuda.PtBr));
        await janela.Locator("#np-de").PressAsync("Tab");   // o valor digitado entra ao sair do campo

        s.Passo("Incluir o preço");
        await janela.Locator("[data-acao=confirmar-preco]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await s.ConferirAsync("depois de incluir o preço por especialidade");

        s.Passo("a tabela tem a coluna Especialidade e não tem Modalidade");
        var cabecalho = p.Locator("main thead th");
        await Expect(cabecalho.Filter(new() { HasTextRegex = new Regex(@"^\s*Especialidade, exame ou sessão\s*$") })).ToHaveCountAsync(1);
        await Expect(cabecalho.Filter(new() { HasTextRegex = new Regex(@"^\s*Modalidade\s*$") })).ToHaveCountAsync(0);

        s.Passo("a linha nova traz a especialidade na coluna certa");
        var linha = await LinhaNaListaAsync(p, descricao, historico);
        await Expect(linha).ToContainTextAsync("230,00");
        await Expect(linha.Locator("td").Nth(await IndiceDaColunaAsync(cabecalho, "Especialidade, exame ou sessão"))).ToContainTextAsync(especialidade);
    });

    /// <summary>
    /// v90 (dono, achado na produção): com o tipo Exame, o 2º campo vira "Exame" e escolhe do cadastro de exames; a especialidade
    /// some. Incluído, a linha mostra o nome do exame na coluna "Especialidade, exame ou sessão".
    /// </summary>
    [FatoDoRoteiro]
    public Task Preco_de_exame_escolhe_o_exame_e_nao_a_especialidade() => RodarAsync("Roteiro · preço de exame", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Exame fictício por exame {Ajuda.Sufixo()}";
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Configuração", "Tabela do particular");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/particular"), new() { Timeout = 15_000 });

        var historico = await Ajuda.ContagemDaAbaAsync(p, "aba-todos");
        s.Passo("Novo preço: com Consulta, o campo é Especialidade");
        await p.Locator("[data-acao=novo-preco]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Novo preço do particular");
        await Expect(janela.Locator("#np-especialidade")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(janela.Locator("#np-exame")).ToHaveCountAsync(0);

        s.Passo("tipo Exame: o campo vira Exame e a especialidade some");
        await janela.Locator("#np-tipo-Exame").ClickAsync();
        await Expect(janela.Locator("#np-exame")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(janela.Locator("#np-especialidade")).ToHaveCountAsync(0);
        await Expect(janela.Locator("#np-exame-rotulo")).ToContainTextAsync("Exame");
        var exame = await Ajuda.EscolherAsync(janela, "np-exame");
        s.Passo($"exame escolhido: {exame}");

        await janela.Locator("#np-descricao").FillAsync(descricao);
        await janela.Locator("#np-valor").FillAsync("120,00");
        await janela.Locator("#np-valor").PressAsync("Tab");
        await janela.Locator("[data-acao=confirmar-preco]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await s.ConferirAsync("depois de incluir o preço de exame");

        s.Passo("a linha traz o nome do exame");
        var linha = await LinhaNaListaAsync(p, descricao, historico);
        await Expect(linha.Locator("[data-exame]")).ToHaveTextAsync(exame);
    });

    [FatoDoRoteiro]
    public Task Preco_de_sessao_escolhe_o_procedimento_do_cadastro() => RodarAsync("Roteiro · preço de sessão", async s =>
    {
        // v91 (dono): o tipo Sessão; o 2º campo vira "Procedimento ou sessão" e lista o cadastro "Procedimentos e sessões".
        var p = s.Pagina;
        var descricao = $"Sessão fictícia {Ajuda.Sufixo()}";
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Configuração", "Tabela do particular");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/particular"), new() { Timeout = 15_000 });

        var historico = await Ajuda.ContagemDaAbaAsync(p, "aba-todos");
        await p.Locator("[data-acao=novo-preco]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Novo preço do particular");
        await Expect(janela.Locator("#np-especialidade")).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo("tipo Sessão: o campo vira Procedimento ou sessão");
        await janela.Locator("#np-tipo-Sessao").ClickAsync();
        await Expect(janela.Locator("#np-sessao")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(janela.Locator("#np-especialidade")).ToHaveCountAsync(0);
        await Expect(janela.Locator("#np-sessao-rotulo")).ToContainTextAsync("Procedimento ou sessão");
        var procedimento = await Ajuda.EscolherAsync(janela, "np-sessao");
        s.Passo($"procedimento escolhido: {procedimento}");

        await janela.Locator("#np-descricao").FillAsync(descricao);
        await janela.Locator("#np-valor").FillAsync("245,00");
        await janela.Locator("#np-valor").PressAsync("Tab");
        await janela.Locator("[data-acao=confirmar-preco]").ClickAsync();
        await Expect(janela).ToBeHiddenAsync(new() { Timeout = 15_000 });
        await s.EsperarAsync();
        await s.ConferirAsync("depois de incluir o preço de sessão");

        s.Passo("a linha traz o nome do procedimento");
        var linha = await LinhaNaListaAsync(p, descricao, historico);
        await Expect(linha.Locator("[data-sessao]")).ToHaveTextAsync(procedimento);
        await Expect(linha).ToContainTextAsync("245,00");
    });

    /// <summary>
    /// A linha do preço que o robô criou, pelo nome (nunca pela posição). A prova de que gravou é a aba "Histórico" contar um preço a
    /// mais: ela sobe sempre. A "Valem hoje" NÃO serve (v91): quando o preço novo tem a mesma chave de um que já vale (a semente da prévia
    /// tem o preço da Infiltração, a 1ª sessão da lista; ou outro robô do mesmo job criou antes), o novo SUBSTITUI o vigente e a contagem
    /// fica igual. Depois anda pelas páginas (10 por página; no CI a linha cai na página 2, v90) até achar a linha na aba "Valem hoje".
    /// </summary>
    private static async Task<ILocator> LinhaNaListaAsync(IPage p, string descricao, int historicoAntes)
    {
        await Expect(p.Locator("#aba-todos")).ToHaveTextAsync(new Regex($@"(^|\D){historicoAntes + 1}\s*$"), new() { Timeout = 15_000 });
        var linha = p.Locator("main tbody tr").Filter(new() { HasText = descricao });
        var proxima = p.Locator("main [data-pagina-proxima]");
        for (var pagina = 1; pagina < 10 && await linha.CountAsync() == 0 && await proxima.CountAsync() > 0 && await proxima.IsEnabledAsync(); pagina++)
        {
            var contagem = await p.Locator("main [data-pagina-contagem]").InnerTextAsync();
            await proxima.ClickAsync();
            await Expect(p.Locator("main [data-pagina-contagem]")).Not.ToHaveTextAsync(contagem);
        }

        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        return linha;
    }

    /// <summary>
    /// Escolhe a primeira opção do campo pelo id, como uma pessoa: se a tela desenhar um select nativo (CampoSelecao), a primeira
    /// opção com valor; se for a escolha com busca (CampoEscolha, pop-out), a primeira opção disponível. Devolve o rótulo.
    /// </summary>
    private static async Task<string> EscolherAsync(ILocator janela, string id)
    {
        var campo = janela.Locator($"#{id}");
        await Expect(campo).ToBeAttachedAsync(new() { Timeout = 10_000 });
        if (await campo.EvaluateAsync<string>("e => e.tagName") == "SELECT")
        {
            var opcao = campo.Locator("option:not([value='']):not([disabled])").First;
            var valor = await opcao.GetAttributeAsync("value") ?? string.Empty;
            var rotulo = (await opcao.InnerTextAsync()).Trim();
            await campo.SelectOptionAsync(valor);
            return rotulo;
        }

        return await Ajuda.EscolherAsync(janela, id);
    }

    /// <summary>A posição da coluna pelo texto do cabeçalho (a ordem das colunas é da tela, não do robô).</summary>
    private static async Task<int> IndiceDaColunaAsync(ILocator cabecalho, string nome)
    {
        var textos = await cabecalho.AllInnerTextsAsync();
        for (var i = 0; i < textos.Count; i++)
        {
            if (string.Equals(textos[i].Trim(), nome, StringComparison.Ordinal)) return i;
        }

        throw new InvalidOperationException($"a tabela não tem a coluna \"{nome}\" (cabeçalho: {string.Join(" | ", textos)})");
    }
}
