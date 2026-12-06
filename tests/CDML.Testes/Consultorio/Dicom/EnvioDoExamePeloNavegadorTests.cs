using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using CDML.Aplicacao.Situacao;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Entrada;
using CDML.Web.Ligacoes;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CDML.Testes.Consultorio.Dicom;

/// <summary>
/// v114 (uso real, detalhe do Servidor de 06/12): o envio do exame DICOM e as etapas da entrada, montados como na produção
/// (página de erro e reexecução da "não encontrada"). Dados fictícios.
/// <list type="bullet">
/// <item>LGPD: o nome do arquivo (o do paciente) ia no endereço e ficava no registro do Nginx; agora vai no cabeçalho.</item>
/// <item>O 400 de 0 bytes: toda resposta de erro SEM corpo do envio era reexecutada numa página como POST sem token e o
/// antiforgery dela devolvia 400 vazio. Agora a resposta é sempre a frase, em JSON, e entra nas Recusas.</item>
/// <item>A nova senha enviada depois que a entrada pela metade acabou saía 400 vazio (tela em branco); agora volta à entrada.</item>
/// <item>As imagens do exame: no máximo 4 por pessoa ao mesmo tempo, o resto espera (203 de uma vez davam 500).</item>
/// </list>
/// Prova negativa (feita): sem <c>ComRespostaParaATela</c> e com o vínculo do id pelo endereço, o id torto e o recurso desligado
/// voltam 400 com 0 bytes e o primeiro teste cai; sem o desvio das etapas em <c>UseEntradaVencida</c>, a nova senha sem a etapa
/// volta 400 e o segundo cai; sem a fila, as imagens rodam juntas e cai o teste de FilaDasImagensDoExameTests.
/// </summary>
public class EnvioDoExamePeloNavegadorTests
{
    private const string Gestor = "gestora.ficticia@clinica.exemplo";

    private const string Senha = "Fict-2026-senha-longa";

    private static Task<HospedeiroDeTeste> HospedeiroAsync() => HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?>
    {
        [HospedeiroDeTeste.ChaveComoNaProducao] = "true",
        ["Acesso:SegundoFator"] = "false",
    });

    private static async Task<(NavegadorDeTeste Navegador, string PaginaDaNovaSenha, CookieContainer CookiesDaEtapa)> NaNovaSenhaAsync(HospedeiroDeTeste h)
    {
        var provisoria = await h.CriarGestorPeloComandoAsync(Gestor);
        var n = h.NovoNavegador();
        await n.AbrirAsync("/entrar");
        (await n.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", provisoria))).Destino.Should().Be("/entrar/nova-senha");
        await n.AbrirAsync("/entrar/nova-senha");
        var copia = new CookieContainer();
        foreach (Cookie k in n.Cookies.GetAllCookies()) copia.Add(new Cookie(k.Name, k.Value, k.Path, k.Domain) { Secure = k.Secure, HttpOnly = k.HttpOnly });
        return (n, n.UltimaPagina, copia);
    }

    private static async Task<(HttpStatusCode Situacao, string Corpo)> EnviarZipAsync(NavegadorDeTeste n, string endereco, string? nome, string tipo = "application/zip")
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, endereco) { Content = new ByteArrayContent(new byte[2048]) };
        pedido.Content.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        if (nome is not null) pedido.Headers.Add(DicomNaWeb.CabecalhoDoNome, Uri.EscapeDataString(nome));
        using var resposta = await n.PedirAsync(pedido);
        return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
    }

    private static string Frase(string json) => JsonDocument.Parse(json).RootElement.GetProperty("mensagem").GetString()!;

    [FatoComPostgres]
    public async Task O_envio_do_exame_responde_sempre_com_a_frase_e_o_nome_vai_no_cabecalho()
    {
        await using var h = await HospedeiroAsync();
        var (n, _, _) = await NaNovaSenhaAsync(h);
        using var _n = n;
        (await n.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", Senha), ("Dados.Confirmacao", Senha))).Destino.Should().Be("/");

        // O nome do arquivo no cabeçalho vale (o serviço confere a extensão por ele).
        var aceito = await EnviarZipAsync(n, DicomNaWeb.EnderecoDeImportar, "Exame Fictício da Silva.zip");
        aceito.Situacao.Should().Be(HttpStatusCode.Accepted, aceito.Corpo);
        var pdf = await EnviarZipAsync(n, DicomNaWeb.EnderecoDeImportar, "laudo-ficticio.pdf");
        (pdf.Situacao, Frase(pdf.Corpo)).Should().Be((HttpStatusCode.BadRequest, "Envie o arquivo .zip que sai da máquina (com as imagens DICOM)."));

        // Um "nome" no endereço não vale mais: o que conta é o cabeçalho.
        var noEndereco = await EnviarZipAsync(n, DicomNaWeb.EnderecoDeImportar + "?nome=laudo-ficticio.pdf", "exame-ficticio.zip");
        noEndereco.Situacao.Should().Be(HttpStatusCode.Accepted, "o nome do endereço é ignorado");

        // O 400 de 0 bytes do uso real: o id torto parava no vínculo do endereço, sem frase.
        var torto = await EnviarZipAsync(n, DicomNaWeb.EnderecoDeImportar + "?pacienteId=nao-e-um-id", "exame-ficticio.zip");
        torto.Situacao.Should().Be(HttpStatusCode.BadRequest);
        Frase(torto.Corpo).Should().Be("A tela está desatualizada: recarregue a página e envie o exame de novo.");
        var texto = await EnviarZipAsync(n, DicomNaWeb.EnderecoDeImportar, "exame-ficticio.zip", "text/plain");
        (texto.Situacao, Frase(texto.Corpo)).Should().Be((HttpStatusCode.UnsupportedMediaType, "Envie o arquivo .zip do exame."));

        // A armadilha, num endereço de script sem o filtro: o erro sem corpo vira 400 vazio na reexecução.
        var armadilha = await EnviarZipAsync(n, "/teste/sem-corpo/404", null);
        (armadilha.Situacao, armadilha.Corpo.Length).Should().Be((HttpStatusCode.BadRequest, 0), "é o que o envio do exame fazia antes da v114");
    }

    [FatoComPostgres]
    public async Task A_nova_senha_enviada_depois_da_entrada_acabar_volta_a_entrada_com_a_frase()
    {
        await using var h = await HospedeiroAsync();
        var (n, pagina, cookiesDaEtapa) = await NaNovaSenhaAsync(h);
        using var _n = n;

        // 05/12: a sessão venceu e a etapa sumiu; o formulário antigo (o token ainda vale) é enviado de novo.
        var soAntiforgery = new CookieContainer();
        foreach (Cookie k in cookiesDaEtapa.GetAllCookies())
        {
            if (k.Name.Contains("Antiforgery", StringComparison.OrdinalIgnoreCase)) soAntiforgery.Add(k);
        }

        using var semEtapa = h.NovoNavegador(soAntiforgery);
        semEtapa.UsarPagina(pagina);
        var r = await semEtapa.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", Senha), ("Dados.Confirmacao", Senha));
        (r.Situacao, r.Destino).Should().Be((HttpStatusCode.Redirect, "/entrar?venceu=1"), "antes: 400 sem corpo, tela em branco");
        (await semEtapa.AbrirAsync("/entrar?venceu=1")).Html.Should().Contain(CDML.Aplicacao.Acesso.ServicoDeEntrada.FraseDeEntradaVencida, "a entrada abre com a frase");

        // 23/11: a troca aceita e o segundo toque, com os cookies de antes da troca.
        (await n.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", Senha), ("Dados.Confirmacao", Senha))).Destino.Should().Be("/");
        using var segundoToque = h.NovoNavegador(cookiesDaEtapa);
        segundoToque.UsarPagina(pagina);
        var s = await segundoToque.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", Senha), ("Dados.Confirmacao", Senha));
        s.Situacao.Should().Be(HttpStatusCode.Redirect);
        s.Destino.Should().StartWith("/entrar?");
    }

    [Fact]
    public void O_navegador_manda_o_nome_no_cabecalho_e_nunca_no_endereco()
    {
        var raiz = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var js = File.ReadAllText(Path.Combine(raiz, "src", "CDML.Web", "wwwroot", "js", "cdml.js"));
        var envio = js[js.IndexOf("window.cdml.dicom = {", StringComparison.Ordinal)..];
        envio = envio[..envio.IndexOf("cancelar:", StringComparison.Ordinal)];
        envio.Should().Contain($"setRequestHeader('{DicomNaWeb.CabecalhoDoNome}', encodeURIComponent(f.name))");
        envio.Should().NotContain("nome=").And.Contain("x.open('POST', url);");
        var tela = File.ReadAllText(Path.Combine(raiz, "src", "CDML.Web", "Telas", "Consultorio", "Dicom", "ImportarExameDicom.razor"));
        tela.Should().Contain("\"consultorio/dicom/importar?\"").And.NotContain("nome=", "a tela monta o endereço só com os ids");
    }

    [Fact]
    public async Task A_recusa_do_endereco_entra_nas_recusas_e_o_erro_sem_corpo_vira_frase()
    {
        var construtor = WebApplication.CreateBuilder();
        construtor.WebHost.UseTestServer();
        var registro = new Registro();
        construtor.Logging.ClearProviders();
        construtor.Logging.AddProvider(registro);
        await using var app = construtor.Build();
        app.UseStatusCodePagesWithReExecute("/nao-encontrada");
        app.MapPost("/desligado", () => Results.NotFound()).ComRespostaParaATela();
        app.MapPost("/estoura", IResult () => throw new IOException("disco fictício cheio")).ComRespostaParaATela();
        await app.StartAsync();
        using var cliente = app.GetTestClient();

        using var r404 = await cliente.PostAsync(new Uri("/desligado", UriKind.Relative), new ByteArrayContent([1]));
        r404.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Frase(await r404.Content.ReadAsStringAsync()).Should().StartWith("A importação de exames de imagem está desligada");
        using var r500 = await cliente.PostAsync(new Uri("/estoura", UriKind.Relative), new ByteArrayContent([1]));
        r500.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var corpo500 = await r500.Content.ReadAsStringAsync();
        var codigo = JsonDocument.Parse(corpo500).RootElement.GetProperty("codigo").GetString()!;
        codigo.Should().MatchRegex("^[0-9A-F]{10}$");
        Frase(corpo500).Should().Be($"{DicomNaWeb.FraseDaFalhaDoEnvio} Código: {codigo}.").And.NotContain("disco");
        // Qualidade (nota a): o código liga a frase à linha do registro, que tem o tipo e a pilha, mas não a mensagem.
        registro.Linhas.Should().ContainSingle(l => l.Contains($"Código {codigo}", StringComparison.Ordinal))
            .Which.Should().Contain("IOException").And.Contain("Pilha:").And.NotContain("disco fictício");

        var ouvidas = new Ouvidas();
        using var _ = RecusasDoSistema.OuvirNesteFluxo(ouvidas);
        var servicos = new ServiceCollection()
            .AddSingleton<CDML.Aplicacao.Portas.IUsuarioAtual>(new CDML.Testes.Financeiro.Apoio.UsuarioFalso("Médica Fictícia", []) { Perfil = "Profissional" })
            .AddSingleton<CDML.Aplicacao.Portas.IRelogio>(new RelogioFalso())
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = servicos };
        DicomNaWeb.Recusar(http, StatusCodes.Status400BadRequest, "A tela está desatualizada: recarregue a página e envie o exame de novo.", "paciente");
        ouvidas.Itens.Should().ContainSingle().Which.Should().Match<RecusaOuvida>(o =>
            o.Operacao == "DicomNaWeb.ImportarAsync" && o.Campo == "paciente" && o.Perfil == "Profissional" && o.Motivo == "Regra");
    }

    private sealed class Registro : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Linhas { get; } = new();

        public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Linhas.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }

    private sealed class Ouvidas : IOuvidoDasRecusas
    {
        public List<RecusaOuvida> Itens { get; } = [];

        public void Ouvir(RecusaOuvida recusa) => Itens.Add(recusa);
    }
}

/// <summary>
/// v114 (uso real, 28/11): a fila das imagens do exame, 4 por pessoa, sem recusar. Mede concorrência: roda sozinha
/// (<see cref="CDML.Testes.Telas.Apoio.SemParalelo"/>), porque com os testes de tela em paralelo o pool de threads fica sem folga.
/// Prova negativa (feita): com o limite em 1000, o máximo junto passa de 4 e o teste cai.
/// </summary>
[Collection(CDML.Testes.Telas.Apoio.SemParalelo.Nome)]
public class FilaDasImagensDoExameTests
{
    [Fact]
    public async Task As_imagens_do_exame_esperam_a_vez_e_nenhuma_e_recusada()
    {
        var construtor = WebApplication.CreateBuilder();
        construtor.WebHost.UseTestServer();
        construtor.Services.AdicionarLimiteDasImagens();
        await using var app = construtor.Build();
        app.UseRateLimiter();
        int agora = 0, maximo = 0, semLimite = 0;
        var cincoJuntas = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        app.MapGet("/imagem/{n:int}", async (int n) =>
        {
            var v = Interlocked.Increment(ref agora);
            InterlockedMax(ref maximo, v);
            await Task.Delay(40);
            Interlocked.Decrement(ref agora);
            return Results.Ok(n);
        }).RequireRateLimiting(DicomNaWeb.LimiteDasImagens);
        // O contraste, sem a fila: cinco pedidos chegam a rodar juntos (o pico do uso real). Cada um espera os cinco, com teto.
        app.MapGet("/sem-limite/{n:int}", async (int n) =>
        {
            if (Interlocked.Increment(ref semLimite) >= DicomNaWeb.ImagensAoMesmoTempo + 1) cincoJuntas.TrySetResult();
            await Task.WhenAny(cincoJuntas.Task, Task.Delay(TimeSpan.FromSeconds(20)));
            return Results.Ok(n);
        });
        await app.StartAsync();
        using var cliente = app.GetTestClient();
        cliente.Timeout = TimeSpan.FromSeconds(60);

        var respostas = await Task.WhenAll(Enumerable.Range(1, 20).Select(i => cliente.GetAsync(new Uri($"/imagem/{i}", UriKind.Relative))));
        respostas.Select(r => r.StatusCode).Should().AllBeEquivalentTo(HttpStatusCode.OK, "esperam a vez, nenhuma é recusada");
        maximo.Should().BeInRange(1, DicomNaWeb.ImagensAoMesmoTempo);
        await Task.WhenAll(Enumerable.Range(1, DicomNaWeb.ImagensAoMesmoTempo + 1).Select(i => cliente.GetAsync(new Uri($"/sem-limite/{i}", UriKind.Relative))));
        cincoJuntas.Task.IsCompleted.Should().BeTrue("sem a fila, mais de quatro rodam juntas");
    }

    private static void InterlockedMax(ref int alvo, int valor)
    {
        int atual;
        while ((atual = Volatile.Read(ref alvo)) < valor && Interlocked.CompareExchange(ref alvo, valor, atual) != atual)
        {
        }
    }

}
