using System.Text;
using CDML.Robos.Apoio;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// A implantação pelo menu: Cadastros › Importar planilhas, com um CSV de pacientes e um da tabela do particular escolhidos
/// no campo de arquivo, como a pessoa faz. Confere a prévia (o que entra, o que já existe, o erro com o motivo) e a gravação.
/// Em 1366 e em 1024. Com CDML_CAPTURAS=pasta, guarda a captura de cada estado (escolher, prévia, resultado).
/// </summary>
public sealed class RoteiroDaImportacaoTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Robo = "Roteiro · importar planilhas";

    [FatoDoRoteiro]
    public Task Importa_pacientes_e_precos_com_previa_em_1366() => ImportarAsync(1366);

    [FatoDoRoteiro]
    public Task Importa_pacientes_e_precos_com_previa_em_1024() => ImportarAsync(1024);

    private Task ImportarAsync(int largura) => RodarAsync($"{Robo} · {largura}", async s =>
    {
        var p = s.Pagina;
        var sufixo = Ajuda.Sufixo();
        await p.GotoAsync("/");
        await s.EsperarAsync();
        await Menu.IrAsync(s, "Configuração", "Importar planilhas");
        await Expect(p.Locator("[data-importacao='pacientes']")).ToBeVisibleAsync();
        await CapturarAsync(p, largura, "1-escolher");

        s.Passo("escolhe a planilha de pacientes");
        var pacientes = string.Join("\r\n",
            "Nome;Nascimento;CPF;Telefone;Sexo",
            $"Olívia Fictícia Prado {sufixo};12/04/1988;;(11) 90000-0101;F",
            $"Caio Fictício Rezende {sufixo};03/09/1975;;;M",
            $"Olívia Fictícia Prado {sufixo};12/04/1988;;;",
            "Sem Data Certa;31/02/1990;;;",
            ";01/01/2000;;;");
        await p.SetInputFilesAsync("#imp-arquivo", Arquivo("pacientes.csv", pacientes));
        await Expect(p.Locator("[data-contagem-da-previa]")).ToBeVisibleAsync();
        await Expect(p.Locator("[data-prontas]")).ToHaveTextAsync("2");
        await Expect(p.Locator("[data-linha-previa='5']")).ToContainTextAsync("dd/mm/aaaa");
        await CapturarAsync(p, largura, "2-previa-pacientes");

        s.Passo("importa as prontas");
        await p.ClickAsync("[data-acao='importar']");
        await Expect(p.Locator("[data-resultado]")).ToContainTextAsync("2 pacientes importados");
        await CapturarAsync(p, largura, "3-resultado-pacientes");

        s.Passo("a mesma planilha de novo: nada entra repetido");
        // Depois de importar, o campo do arquivo é outro (CI do #302, 1024: a escolha caiu no campo sem ouvinte e a tela ficou no
        // resultado, sem "Lendo…"). Escolhe até a tela reagir, como no passo do arquivo que não é CSV.
        await EscolherAteATelaLerAsync(s, Arquivo("pacientes.csv", pacientes), p.Locator("[data-prontas]"));
        await Expect(p.Locator("[data-prontas]")).ToHaveTextAsync("0");
        await Expect(p.Locator("[data-acao='importar']")).ToBeDisabledAsync();
        await p.ClickAsync("[data-acao='trocar-arquivo']");

        s.Passo("aba Tabela do particular");
        await p.GetByRole(AriaRole.Tab, new() { Name = "Tabelas de preço" }).ClickAsync();
        await Expect(p.Locator("[data-importacao='precos']")).ToBeVisibleAsync();
        var precos = string.Join("\r\n",
            "Tipo;Descrição;Valor;Código;Desde",
            $"exame;Exame fictício {sufixo};180,00;4010{sufixo};",
            "cirurgia;Fora da lista;900,00;;");
        await EscolherAteATelaLerAsync(s, Arquivo("precos.csv", precos), p.Locator("[data-prontas]"));
        await Expect(p.Locator("[data-prontas]")).ToHaveTextAsync("1");
        await Expect(p.Locator("[data-linha-previa='3']")).ToContainTextAsync("consulta, retorno, exame, sessão ou pacote");
        await CapturarAsync(p, largura, "4-previa-precos");
        await p.ClickAsync("[data-acao='importar']");
        await Expect(p.Locator("[data-resultado]")).ToContainTextAsync("1 preço importado");

        s.Passo("arquivo que não é CSV: a frase diz o que fazer");
        // Depois de importar, a tela troca o campo do arquivo por um novo (InputFile), que só ouve a escolha depois de o Blazor ligá-lo.
        // Escolher logo em seguida às vezes caía no campo ainda sem ouvinte e nada acontecia (CI v79, 1024): espera o campo novo
        // e, se a frase não vier, escolhe de novo (como a pessoa que escolhe outra vez).
        await Expect(p.Locator("#imp-arquivo")).ToBeAttachedAsync();
        await s.EsperarAsync();
        var falha = p.Locator("[data-falha]");
        for (var tentativa = 0; tentativa < 3 && await falha.CountAsync() == 0; tentativa++)
        {
            await p.SetInputFilesAsync("#imp-arquivo", new FilePayload { Name = "tabela.xlsx", MimeType = "application/octet-stream", Buffer = [1, 2, 3] });
            try { await falha.WaitForAsync(new() { Timeout = 5_000 }); }
            catch (TimeoutException) { }
        }

        await Expect(falha).ToContainTextAsync("Salvar como");
        await CapturarAsync(p, largura, "5-erro");
    }, largura);

    /// <summary>
    /// Escolhe o arquivo no campo novo (o que a tela recria depois de importar) até a tela reagir: o campo só ouve a escolha depois
    /// que o Blazor o liga; escolher antes não faz nada (lição do CI v79). Reagir = "Lendo…" ou o sinal esperado.
    /// </summary>
    private static async Task EscolherAteATelaLerAsync(Sessao s, FilePayload arquivo, ILocator sinal)
    {
        var p = s.Pagina;
        await Expect(p.Locator("#imp-arquivo")).ToBeAttachedAsync();
        await s.EsperarAsync();
        var reagiu = sinal.Or(p.Locator("[data-importacao] [data-estado=carregando]"));
        for (var tentativa = 0; tentativa < 3 && await reagiu.CountAsync() == 0; tentativa++)
        {
            await p.SetInputFilesAsync("#imp-arquivo", arquivo);
            try { await reagiu.First.WaitForAsync(new() { Timeout = 5_000 }); }
            catch (TimeoutException) { }
        }
    }

    private static FilePayload Arquivo(string nome, string conteudo) =>
        new() { Name = nome, MimeType = "text/csv", Buffer = Encoding.UTF8.GetBytes(conteudo) };

    private static async Task CapturarAsync(IPage p, int largura, string estado)
    {
        if (Environment.GetEnvironmentVariable("CDML_CAPTURAS") is not { Length: > 0 } pasta)
        {
            return;
        }

        Directory.CreateDirectory(Path.Combine(pasta, largura.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await p.ScreenshotAsync(new() { Path = Path.Combine(pasta, largura.ToString(System.Globalization.CultureInfo.InvariantCulture), $"importar-{estado}.png"), FullPage = true });
    }
}
