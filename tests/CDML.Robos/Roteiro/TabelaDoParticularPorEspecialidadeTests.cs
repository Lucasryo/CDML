using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Preço do particular por especialidade e por tipo de atendimento (dono, 24/11/2026; contrato em
/// Shared/CDML/preco-especialidade/CONTRATO.md). Pelo caminho real: perfil Master fixado na prévia, menu Cadastros › Tabela do
/// particular, "Novo preço" com a especialidade (#np-especialidade) e o tipo de atendimento (#np-tipo-atendimento), descrição,
/// preço e data; incluído, a linha aparece na tabela com as colunas Especialidade e Tipo de atendimento preenchidas.
/// </summary>
public sealed class TabelaDoParticularPorEspecialidadeTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    [FatoDoRoteiro]
    public Task Preco_por_especialidade_e_tipo_de_atendimento_entra_na_tabela() => RodarAsync("Roteiro · preço por especialidade", async s =>
    {
        var p = s.Pagina;
        var descricao = $"Consulta fictícia por especialidade {Ajuda.Sufixo()}";

        // O "ver como" da prévia fica no servidor, por usuário, e o robô anterior pode ter deixado outro perfil: fixa o Master.
        // O endereço redireciona ao Início, com o menu (a página do robô nasce em branco).
        s.Passo("prévia: ver como Master");
        await s.IrParaAsync("/previa/ver-como?perfil=master");
        await Menu.IrAsync(s, "Cadastros", "Tabela do particular");
        await Expect(p).ToHaveURLAsync(new Regex("/configuracao/particular"), new() { Timeout = 15_000 });

        s.Passo("Novo preço");
        await p.Locator("[data-acao=novo-preco]").First.ClickAsync();
        var janela = Ajuda.Janela(p, "Novo preço do particular");
        await Expect(janela).ToBeVisibleAsync(new() { Timeout = 10_000 });

        s.Passo("especialidade e tipo de atendimento");
        var especialidade = await EscolherAsync(janela, "np-especialidade");
        var tipoDeAtendimento = await EscolherAsync(janela, "np-tipo-atendimento");
        s.Passo($"escolhidos: {especialidade} · {tipoDeAtendimento}");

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

        s.Passo("a tabela tem as colunas Especialidade e Tipo de atendimento");
        var cabecalho = p.Locator("main thead th");
        await Expect(cabecalho.Filter(new() { HasTextRegex = new Regex(@"^\s*Especialidade\s*$") })).ToHaveCountAsync(1);
        await Expect(cabecalho.Filter(new() { HasTextRegex = new Regex(@"^\s*Tipo de atendimento\s*$") })).ToHaveCountAsync(1);

        s.Passo("a linha nova traz a especialidade e o tipo de atendimento, nas colunas certas");
        var linha = p.Locator("main tbody tr").Filter(new() { HasText = descricao });
        await Expect(linha).ToHaveCountAsync(1, new() { Timeout = 10_000 });
        await Expect(linha).ToContainTextAsync("230,00");
        await Expect(linha.Locator("td").Nth(await IndiceDaColunaAsync(cabecalho, "Especialidade"))).ToContainTextAsync(especialidade);
        await Expect(linha.Locator("td").Nth(await IndiceDaColunaAsync(cabecalho, "Tipo de atendimento"))).ToContainTextAsync(tipoDeAtendimento);
    });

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
