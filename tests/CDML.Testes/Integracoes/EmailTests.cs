using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Aplicacao.Portas;
using CDML.Integracoes;
using CDML.Integracoes.Email;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes;

public sealed class EmailTests : IDisposable
{
    // Chave de mentira, com formato que o conferir-segredos não toma por real.
    private const string ChaveFalsa = "chave-de-teste-nao-real";

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "cdml-email-" + Guid.NewGuid().ToString("N"));

    private static MensagemDeEmail Mensagem(string chave = "cobranca-2026-000123-lembrete-1") => new(
        "paciente.ficticio@exemplo.com.br",
        "Lembrete: cobrança com vencimento próximo",
        "<p>Olá, segue o PIX.</p>",
        "Olá, segue o PIX.",
        chave,
        "financeiro@clinica-ficticia.exemplo",
        [new AnexoDeEmail("recibo-ficticio.pdf", "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4 ficticio"))]);

    private static OpcoesDeEmail OpcoesResend() => new()
    {
        Modo = ModoDeEmail.Resend,
        Remetente = "Clínica Fictícia <financeiro@clinica-ficticia.exemplo>",
        Resend = new OpcoesDoResend { ChaveApi = ChaveFalsa, Tentativas = 3, EsperaEntreTentativasEmMilissegundos = 0 },
    };

    private static EmailPeloResend Resend(ManipuladorFalso manipulador, OpcoesDeEmail? opcoes = null) =>
        new(new FabricaFalsa(manipulador, "https://resend.exemplo/"), Options.Create(opcoes ?? OpcoesResend()), NullLogger<EmailPeloResend>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Desligado_e_o_padrao_e_nao_tenta_nada()
    {
        using var provedor = new ServiceCollection().AddLogging().AddIntegracoes(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var email = provedor.GetRequiredService<IEnvioDeEmail>();

        email.Configurado.Should().BeFalse();
        (await email.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
    }

    [Fact]
    public void Modo_e_escolhido_pela_configuracao()
    {
        IEnvioDeEmail Montar(string modo) => new ServiceCollection().AddLogging().AddSingleton<IRelogio>(new RelogioFalso())
            .AddIntegracoes(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Modo"] = modo }).Build())
            .BuildServiceProvider().GetRequiredService<IEnvioDeEmail>();

        Montar("Arquivo").Should().BeOfType<EmailEmArquivo>();
        Montar("Resend").Should().BeOfType<EmailPeloResend>();
        Montar("Desligado").Should().BeOfType<EmailDesligado>();
    }

    [Fact]
    public void Modo_desconhecido_impede_a_partida_com_frase_clara()
    {
        var acao = () => new ServiceCollection().AddIntegracoes(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Modo"] = "Pombo" }).Build());

        acao.Should().Throw<InvalidOperationException>().WithMessage("*Desligado, Arquivo, Resend ou Smtp*");
    }

    [Fact]
    public async Task Arquivo_grava_um_eml_legivel_com_anexo_e_nao_envia()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo, Arquivo = new OpcoesDoArquivo { Pasta = _pasta } }), new RelogioFalso());

        var resposta = await email.EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        resposta.Mensagem.Should().Contain("não foi enviado");
        var arquivo = Directory.GetFiles(_pasta, "*.eml").Should().ContainSingle().Subject;
        var eml = await File.ReadAllTextAsync(arquivo);
        eml.Should().Contain("To: paciente.ficticio@exemplo.com.br")
            .And.Contain("Reply-To: financeiro@clinica-ficticia.exemplo")
            .And.Contain("Subject: =?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Lembrete: cobrança com vencimento próximo")) + "?=")
            .And.Contain("Date: Thu, 12 Nov 2026 10:30:00 -0300")
            .And.Contain("filename=\"recibo-ficticio.pdf\"")
            .And.Contain(Convert.ToBase64String(Encoding.UTF8.GetBytes("<p>Olá, segue o PIX.</p>")))
            .And.Contain("X-CDML-Modo: arquivo");
        eml.Should().NotContain("\n.\n");
    }

    [Fact]
    public async Task Arquivo_com_a_mesma_chave_nao_grava_duas_vezes()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo, Arquivo = new OpcoesDoArquivo { Pasta = _pasta } }), new RelogioFalso());

        var primeira = await email.EnviarAsync(Mensagem());
        var segunda = await email.EnviarAsync(Mensagem());

        segunda.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        segunda.IdentificadorNoProvedor.Should().Be(primeira.IdentificadorNoProvedor);
        Directory.GetFiles(_pasta).Should().ContainSingle();
    }

    [Fact]
    public async Task Arquivo_sem_pasta_nao_esta_configurado()
    {
        var email = new EmailEmArquivo(Options.Create(new OpcoesDeEmail { Modo = ModoDeEmail.Arquivo }), new RelogioFalso());

        email.Configurado.Should().BeFalse();
        (await email.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
    }

    [Fact]
    public async Task Resend_sucesso_devolve_o_id_e_manda_chave_idempotencia_remetente_e_anexo_em_base64()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, """{"id":"49a3999c-0ce1-4ea6-ab68-afcd6dc2e794"}""");

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem());

        resposta.Should().Be(new RespostaDeEmail(DesfechoExterno.Sucesso, "49a3999c-0ce1-4ea6-ab68-afcd6dc2e794", null));
        var (pedido, corpo) = manipulador.Pedidos.Single();
        pedido.Method.Should().Be(HttpMethod.Post);
        pedido.RequestUri!.ToString().Should().Be("https://resend.exemplo/emails");
        pedido.Headers.Authorization!.ToString().Should().Be("Bearer " + ChaveFalsa);
        pedido.Headers.GetValues("Idempotency-Key").Should().Equal("cobranca-2026-000123-lembrete-1");

        using var json = JsonDocument.Parse(corpo!);
        var raiz = json.RootElement;
        raiz.GetProperty("from").GetString().Should().Be("Clínica Fictícia <financeiro@clinica-ficticia.exemplo>");
        raiz.GetProperty("to")[0].GetString().Should().Be("paciente.ficticio@exemplo.com.br");
        raiz.GetProperty("subject").GetString().Should().Be("Lembrete: cobrança com vencimento próximo");
        raiz.GetProperty("html").GetString().Should().Be("<p>Olá, segue o PIX.</p>");
        raiz.GetProperty("text").GetString().Should().Be("Olá, segue o PIX.");
        raiz.GetProperty("reply_to").GetString().Should().Be("financeiro@clinica-ficticia.exemplo");
        var anexo = raiz.GetProperty("attachments")[0];
        anexo.GetProperty("filename").GetString().Should().Be("recibo-ficticio.pdf");
        anexo.GetProperty("content").GetString().Should().Be(Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-1.4 ficticio")));
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, """{"statusCode":422,"name":"validation_error","message":"Invalid `to` field."}""", "Invalid `to` field.")]
    [InlineData(HttpStatusCode.Forbidden, """{"statusCode":403,"name":"validation_error","message":"The domain is not verified."}""", "domain is not verified")]
    [InlineData(HttpStatusCode.Unauthorized, """{"statusCode":401,"name":"missing_api_key","message":"Missing API key"}""", "recusou a chave")]
    [InlineData(HttpStatusCode.Conflict, """{"statusCode":409,"name":"invalid_idempotent_request","message":"Same key, different payload."}""", "different payload")]
    public async Task Resend_4xx_e_recusado_com_a_mensagem_do_provedor_e_sem_repetir(HttpStatusCode codigo, string corpo, string trecho)
    {
        var manipulador = ManipuladorFalso.Responde(codigo, corpo);

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        resposta.Mensagem.Should().Contain(trecho);
        manipulador.Pedidos.Should().ContainSingle();
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"name":"rate_limit_exceeded"}""")]
    [InlineData(HttpStatusCode.Conflict, """{"name":"concurrent_idempotent_requests","message":"in progress"}""")]
    public async Task Resend_5xx_limite_e_concorrencia_sao_nao_sei_repetidos_com_a_mesma_chave(HttpStatusCode codigo, string corpo)
    {
        var manipulador = ManipuladorFalso.Responde(codigo, corpo);

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        manipulador.Pedidos.Should().HaveCount(3);
        manipulador.Pedidos.Select(p => p.Pedido.Headers.GetValues("Idempotency-Key").Single()).Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task Resend_429_com_retry_after_longo_nao_fica_esperando()
    {
        var manipulador = new ManipuladorFalso((_, _, _) =>
        {
            var resposta = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("""{"name":"rate_limit_exceeded"}""") };
            resposta.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(60));
            return Task.FromResult(resposta);
        });

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        manipulador.Pedidos.Should().ContainSingle("o provedor pediu um minuto: melhor devolver NaoSeSabe do que segurar a tela");
    }

    [Fact]
    public async Task Resend_anexos_acima_de_40_mb_em_base64_sao_recusados_sem_chamar()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");
        var grande = new AnexoDeEmail("grande.pdf", "application/pdf", new byte[31 * 1024 * 1024]);

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem() with { Anexos = [grande] });

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        resposta.Mensagem.Should().Contain("40 MB");
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Resend_rede_caida_e_nao_sei_e_volta_quando_a_rede_volta()
    {
        var manipulador = new ManipuladorFalso((_, n, _) => n < 3
            ? Task.FromException<HttpResponseMessage>(new HttpRequestException("sem rota"))
            : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"abc"}""") }));

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem());

        resposta.Should().Be(new RespostaDeEmail(DesfechoExterno.Sucesso, "abc", null));
        manipulador.Pedidos.Should().HaveCount(3);
    }

    [Fact]
    public async Task Resend_sem_resposta_nenhuma_e_nao_sei()
    {
        var resposta = await Resend(ManipuladorFalso.Lanca(new HttpRequestException("sem rota"))).EnviarAsync(Mensagem());

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Resend_tempo_esgotado_e_nao_sei()
    {
        var opcoes = OpcoesResend();
        opcoes.Resend.TempoLimiteEmSegundos = 0;
        opcoes.Resend.Tentativas = 1;
        var lento = new ManipuladorFalso(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        (await Resend(lento, opcoes).EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Theory]
    [InlineData(null, "Fulano <a@exemplo.com.br>")]
    [InlineData(ChaveFalsa, null)]
    public async Task Resend_sem_chave_ou_sem_remetente_nao_esta_configurado_e_nao_chama(string? chave, string? remetente)
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");
        var opcoes = new OpcoesDeEmail { Modo = ModoDeEmail.Resend, Remetente = remetente, Resend = new OpcoesDoResend { ChaveApi = chave } };

        var email = Resend(manipulador, opcoes);

        email.Configurado.Should().BeFalse();
        (await email.EnviarAsync(Mensagem())).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Theory]
    [InlineData("sem-arroba")]
    [InlineData("")]
    [InlineData("nome@semponto")]
    public async Task Destinatario_invalido_e_recusado_antes_de_enviar(string para)
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, "{}");

        var resposta = await Resend(manipulador).EnviarAsync(Mensagem() with { Para = para });

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task A_chave_da_api_e_o_destinatario_nunca_vao_para_o_log()
    {
        var log = new LogEmLista();
        foreach (var codigo in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.InternalServerError, HttpStatusCode.OK })
        {
            var email = new EmailPeloResend(new FabricaFalsa(ManipuladorFalso.Responde(codigo, "{}"), "https://resend.exemplo/"), Options.Create(OpcoesResend()), log);
            await email.EnviarAsync(Mensagem());
        }

        var email2 = new EmailPeloResend(new FabricaFalsa(ManipuladorFalso.Lanca(new HttpRequestException("sem rota")), "https://resend.exemplo/"), Options.Create(OpcoesResend()), log);
        await email2.EnviarAsync(Mensagem());

        log.Linhas.Should().NotBeEmpty();
        log.Linhas.Should().NotContain(l => l.Contains(ChaveFalsa, StringComparison.Ordinal) || l.Contains("paciente.ficticio", StringComparison.Ordinal));
    }

    private sealed class LogEmLista : Microsoft.Extensions.Logging.ILogger<EmailPeloResend>
    {
        public List<string> Linhas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Linhas.Add(formatter(state, exception));
    }

    [Fact]
    public void Webhook_assinatura_no_padrao_Svix_e_conferida()
    {
        var segredoBruto = Encoding.ASCII.GetBytes("segredo-ficticio-do-webhook-123");
        var segredo = "whsec_" + Convert.ToBase64String(segredoBruto);
        var agora = new DateTimeOffset(2026, 11, 12, 13, 0, 0, TimeSpan.Zero);
        var instante = agora.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        const string corpo = """{"type":"email.delivered","created_at":"2026-11-12T13:00:00.000Z","data":{"email_id":"abc"}}""";
        var assinatura = "v1," + Convert.ToBase64String(HMACSHA256.HashData(segredoBruto, Encoding.UTF8.GetBytes($"msg_1.{instante}.{corpo}")));

        WebhookDoResend.AssinaturaValida(segredo, "msg_1", instante, "v1,outra " + assinatura, corpo, agora).Should().BeTrue();
        WebhookDoResend.AssinaturaValida(segredo, "msg_1", instante, assinatura, corpo + " ", agora).Should().BeFalse("corpo alterado");
        WebhookDoResend.AssinaturaValida(segredo, "msg_2", instante, assinatura, corpo, agora).Should().BeFalse("outro id");
        WebhookDoResend.AssinaturaValida(segredo, "msg_1", instante, assinatura, corpo, agora.AddMinutes(6)).Should().BeFalse("evento velho");
        WebhookDoResend.AssinaturaValida("whsec_" + Convert.ToBase64String(Encoding.ASCII.GetBytes("outro")), "msg_1", instante, assinatura, corpo, agora).Should().BeFalse();

        WebhookDoResend.LerEvento(corpo).Should().Be(new EventoDeEntregaDeEmail("email.delivered", "abc", agora));
        WebhookDoResend.LerEvento("não é json").Should().BeNull();
    }
}
