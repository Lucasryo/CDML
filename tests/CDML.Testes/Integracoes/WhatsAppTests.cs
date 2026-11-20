using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.WhatsApp;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes;

/// <summary>
/// O adaptador da Cloud API (com um HttpMessageHandler falso: nenhuma chamada à Meta), o modo arquivo e o webhook (assinatura
/// X-Hub-Signature-256, verificação do GET e a leitura do corpo). Credenciais e números de mentira.
/// </summary>
public class WhatsAppTests
{
    private const string Segredo = "segredo-de-app-de-mentira";
    private static readonly HorarioNaMensagem Horario = new("Maria", "Clínica Exemplo", "Dra. Exemplo", new DateOnly(2026, 11, 13), new TimeOnly(9, 0));
    private static readonly PedidoDeWhatsApp Pedido = new("5511987654321", Horario, "conf-teste-1");

    private static OpcoesDoWhatsApp Opcoes(ModoDoEnvioDeWhatsApp modo = ModoDoEnvioDeWhatsApp.CloudApi, string? pasta = null) => new()
    {
        Modo = modo, Token = "token-de-mentira", NumeroId = "100000000000001", SegredoDoApp = Segredo, TokenDeVerificacao = "verifica-de-mentira",
        Arquivo = new OpcoesDoArquivoDoWhatsApp { Pasta = pasta },
    };

    private static (WhatsAppPelaCloudApi Envio, ManipuladorFalso Http) CloudApi(ManipuladorFalso http, OpcoesDoWhatsApp? opcoes = null) =>
        (new WhatsAppPelaCloudApi(new FabricaFalsa(http, "https://graph.exemplo.invalid/"), Options.Create(opcoes ?? Opcoes()), NullLogger<WhatsAppPelaCloudApi>.Instance), http);

    [Fact]
    public async Task Aceito_pela_Meta_devolve_o_id_e_o_pedido_e_o_da_documentacao()
    {
        var (envio, http) = CloudApi(ManipuladorFalso.Responde(HttpStatusCode.OK,
            """{"messaging_product":"whatsapp","contacts":[{"input":"+5511987654321","wa_id":"5511987654321"}],"messages":[{"id":"wamid.ABC","message_status":"accepted"}]}"""));

        var r = await envio.EnviarConfirmacaoAsync(Pedido);

        (r.Desfecho, r.IdNaMeta).Should().Be((DesfechoExterno.Sucesso, "wamid.ABC"));
        var (pedido, corpo) = http.Pedidos.Single();
        pedido.RequestUri!.ToString().Should().Be("https://graph.exemplo.invalid/v27.0/100000000000001/messages");
        pedido.Headers.Authorization!.ToString().Should().Be("Bearer token-de-mentira");
        var json = JsonNode.Parse(corpo!)!;
        json["messaging_product"]!.GetValue<string>().Should().Be("whatsapp");
        json["to"]!.GetValue<string>().Should().Be("+5511987654321");
        json["type"]!.GetValue<string>().Should().Be("template");
        json["biz_opaque_callback_data"]!.GetValue<string>().Should().Be("conf-teste-1");
        json["template"]!["name"]!.GetValue<string>().Should().Be("cdml_confirmacao_de_horario");
        json["template"]!["language"]!["code"]!.GetValue<string>().Should().Be("pt_BR");
        var parametros = json["template"]!["components"]![0]!["parameters"]!.AsArray();
        parametros.Select(p => p!["parameter_name"]!.GetValue<string>()).Should().Equal("primeiro_nome", "clinica", "profissional", "data", "hora");
        parametros.Select(p => p!["text"]!.GetValue<string>()).Should().Equal("Maria", "Clínica Exemplo", "Dra. Exemplo", "sexta-feira, 13/11", "09:00");
        corpo.Should().NotContainAny("Cardiologia", "convênio", "procedimento");
    }

    [Fact]
    public async Task A_Meta_recusou_vem_com_o_codigo_e_a_frase()
    {
        var (envio, _) = CloudApi(ManipuladorFalso.Responde(HttpStatusCode.BadRequest,
            """{"error":{"message":"(#132001) Template name does not exist in the translation","type":"OAuthException","code":132001,"error_data":{"messaging_product":"whatsapp","details":"template name does not exist"},"fbtrace_id":"X"}}"""));

        var r = await envio.EnviarConfirmacaoAsync(Pedido);

        r.Desfecho.Should().Be(DesfechoExterno.Recusado);
        r.Motivo.Should().Contain("132001").And.Contain("modelo");
        r.Motivo.Should().NotContain("token-de-mentira");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":{"message":"x","code":1}}""")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"Message failed to send because of an unknown error.","code":131000}}""")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":{"message":"Service temporarily unavailable","code":131016}}""")]
    [InlineData(HttpStatusCode.BadGateway, "<html>proxy</html>")]
    [InlineData(HttpStatusCode.OK, """{"messaging_product":"whatsapp"}""")]
    public async Task Resposta_que_nao_diz_se_saiu_e_nao_sei_nunca_recusado(HttpStatusCode codigo, string corpo)
    {
        var (envio, http) = CloudApi(ManipuladorFalso.Responde(codigo, corpo));

        var r = await envio.EnviarConfirmacaoAsync(Pedido);

        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        http.Pedidos.Should().HaveCount(1, "sem chave de idempotência na Cloud API, não se repete sozinho");
    }

    [Fact]
    public async Task Falha_de_rede_e_nao_sei_e_nao_se_repete()
    {
        var (envio, http) = CloudApi(ManipuladorFalso.Lanca(new HttpRequestException("conexão recusada")));

        var r = await envio.EnviarConfirmacaoAsync(Pedido);

        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        http.Pedidos.Should().HaveCount(1);
    }

    [Fact]
    public async Task Tempo_esgotado_e_nao_sei()
    {
        var opcoes = Opcoes();
        opcoes.TempoLimiteEmSegundos = 1;
        var (envio, _) = CloudApi(new ManipuladorFalso(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }), opcoes);

        (await envio.EnviarConfirmacaoAsync(Pedido)).Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Sem_token_nada_e_tentado()
    {
        var opcoes = Opcoes();
        opcoes.Token = null;
        var (envio, http) = CloudApi(ManipuladorFalso.Responde(HttpStatusCode.OK), opcoes);

        (await envio.EnviarConfirmacaoAsync(Pedido)).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        envio.Configurado.Should().BeFalse();
        envio.Pendencias.Should().ContainSingle(p => p.Contains("token de acesso da Meta")).And.NotContain(p => p.Contains("__"), "nada de nome cru de configuração na tela");
        http.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Numero_que_nao_e_celular_e_recusado_sem_chamar_a_Meta()
    {
        var (envio, http) = CloudApi(ManipuladorFalso.Responde(HttpStatusCode.OK));

        (await envio.EnviarConfirmacaoAsync(Pedido with { Para = "551134567890" })).Desfecho.Should().Be(DesfechoExterno.Recusado);
        http.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Desligado_nao_tenta_nada()
    {
        var envio = new WhatsAppDesligado(Options.Create(new OpcoesDoWhatsApp()));
        (await envio.EnviarConfirmacaoAsync(Pedido)).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        envio.Pendencias.Should().ContainSingle(p => p.Contains("WhatsApp está desligado neste servidor")).And.NotContain(p => p.Contains("__"));
    }

    [Fact]
    public async Task Modo_arquivo_grava_o_pedido_sem_token_e_com_numero_mascarado_uma_vez_so()
    {
        var pasta = Directory.CreateTempSubdirectory("cdml-whatsapp-").FullName;
        try
        {
            var envio = new WhatsAppEmArquivo(Options.Create(Opcoes(ModoDoEnvioDeWhatsApp.Arquivo, pasta)), new RelogioFalso());
            var r1 = await envio.EnviarConfirmacaoAsync(Pedido);
            var r2 = await envio.EnviarConfirmacaoAsync(Pedido);

            (r1.Desfecho, r1.SoEmArquivo).Should().Be((DesfechoExterno.Sucesso, true));
            r2.Motivo.Should().Contain("não foi gravada de novo");
            var arquivo = Directory.GetFiles(pasta).Should().ContainSingle().Subject;
            var texto = await File.ReadAllTextAsync(arquivo);
            texto.Should().Contain("NADA foi enviado").And.Contain("Olá, Maria!").And.Contain("+55 (11) 9****-4321");
            texto.Should().NotContain("5511987654321").And.NotContain("token-de-mentira");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    // ───────────── Webhook ─────────────

    [Fact]
    public void Assinatura_valida_e_aceita()
    {
        var corpo = Encoding.UTF8.GetBytes("""{"object":"whatsapp_business_account","entry":[]}""");
        WebhookDoWhatsApp.AssinaturaValida(Segredo, WebhookDoWhatsApp.Assinar(Segredo, corpo), corpo).Should().BeTrue();
        WebhookDoWhatsApp.AssinaturaValida(Segredo, WebhookDoWhatsApp.Assinar(Segredo, corpo).ToUpperInvariant().Replace("SHA256=", "sha256="), corpo).Should().BeTrue();
    }

    [Fact]
    public void Assinatura_de_outro_segredo_ou_de_outro_corpo_e_recusada()
    {
        var corpo = Encoding.UTF8.GetBytes("""{"object":"whatsapp_business_account","entry":[]}""");
        WebhookDoWhatsApp.AssinaturaValida(Segredo, WebhookDoWhatsApp.Assinar("outro-segredo", corpo), corpo).Should().BeFalse();
        WebhookDoWhatsApp.AssinaturaValida(Segredo, WebhookDoWhatsApp.Assinar(Segredo, corpo), Encoding.UTF8.GetBytes("""{"object":"x"}""")).Should().BeFalse();
        WebhookDoWhatsApp.AssinaturaValida(Segredo, "sha256=zz-nao-hex", corpo).Should().BeFalse();
        WebhookDoWhatsApp.AssinaturaValida(Segredo, "sha1=" + new string('a', 40), corpo).Should().BeFalse();
    }

    [Fact]
    public void Sem_assinatura_ou_sem_segredo_nada_e_lido()
    {
        var corpo = Encoding.UTF8.GetBytes("{}");
        WebhookDoWhatsApp.AssinaturaValida(Segredo, null, corpo).Should().BeFalse();
        WebhookDoWhatsApp.AssinaturaValida(Segredo, "", corpo).Should().BeFalse();
        WebhookDoWhatsApp.AssinaturaValida(null, WebhookDoWhatsApp.Assinar(Segredo, corpo), corpo).Should().BeFalse();
    }

    [Theory]
    [InlineData("subscribe", "verifica-de-mentira", true)]
    [InlineData("subscribe", "outro", false)]
    [InlineData("unsubscribe", "verifica-de-mentira", false)]
    [InlineData("subscribe", "", false)]
    public void Verificacao_do_GET_confere_o_token(string modo, string token, bool valida) =>
        WebhookDoWhatsApp.VerificacaoValida("verifica-de-mentira", modo, token).Should().Be(valida);

    [Fact]
    public void Sem_token_configurado_nenhuma_verificacao_passa() =>
        WebhookDoWhatsApp.VerificacaoValida(null, "subscribe", "qualquer").Should().BeFalse();

    [Fact]
    public void Le_status_botao_texto_e_ignora_o_que_nao_e_da_Cloud_API()
    {
        const string corpo = """
        {"object":"whatsapp_business_account","entry":[{"id":"1","changes":[{"field":"messages","value":{
          "messaging_product":"whatsapp","metadata":{"display_phone_number":"5599400000000","phone_number_id":"100000000000001"},
          "statuses":[
            {"id":"wamid.A","status":"delivered","timestamp":"1763038800","recipient_id":"5511987654321","biz_opaque_callback_data":"conf-teste-1"},
            {"id":"wamid.B","status":"failed","timestamp":"1763038801","recipient_id":"5511987654321","errors":[{"code":131026,"title":"Message undeliverable","message":"Message undeliverable","error_data":{"details":"Message Undeliverable."}}]}],
          "messages":[
            {"context":{"from":"5599400000000","id":"wamid.A"},"from":"5511987654321","id":"wamid.R1","timestamp":"1763039000","type":"button","button":{"payload":"Confirmo","text":"Confirmo"}},
            {"from":"5511987654321","id":"wamid.R2","timestamp":"1763039100","type":"text","text":{"body":"Posso chegar mais tarde?"}},
            {"from":"5511987654321","id":"wamid.R3","timestamp":"1763039200","type":"image","image":{"id":"x"}}]}}]}]}
        """;

        var lote = WebhookDoWhatsApp.Ler(corpo);

        lote.Status.Should().HaveCount(2);
        lote.Status[0].Should().Match<StatusDoWhatsApp>(s => s.IdNaMeta == "wamid.A" && s.Status == "delivered" && s.ChaveDoNegocio == "conf-teste-1");
        lote.Status[1].Motivo.Should().Contain("131026");
        lote.Recebidas.Should().HaveCount(3);
        lote.Recebidas[0].Should().Match<RecebidaDoWhatsApp>(r => r.Tipo == CDML.Dominio.Recepcao.TipoDaMensagemRecebida.Botao && r.Texto == "Confirmo" && r.EmRespostaA == "wamid.A");
        lote.Recebidas[1].Should().Match<RecebidaDoWhatsApp>(r => r.Tipo == CDML.Dominio.Recepcao.TipoDaMensagemRecebida.Texto && r.Texto == "Posso chegar mais tarde?" && r.EmRespostaA == null);
        lote.Recebidas[2].Tipo.Should().Be(CDML.Dominio.Recepcao.TipoDaMensagemRecebida.Outro);

        WebhookDoWhatsApp.Ler("""{"object":"page","entry":[]}""").Should().Be(LoteDoWebhookDoWhatsApp.Vazio);
        WebhookDoWhatsApp.Ler("não é json").Should().Be(LoteDoWebhookDoWhatsApp.Vazio);
    }
}
