using System.Net;
using System.Text;
using System.Text.Json;
using CDML.Aplicacao.Portas;
using CDML.Integracoes;
using CDML.Integracoes.Assistente;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes.Assistente;

/// <summary>
/// v115, o adaptador da Anthropic sobre um HttpMessageHandler falso (nenhum pedido vai à rede): o corpo que sai (o modelo configurado,
/// as instruções fixas, só o texto pseudonimizado), a chave no cabeçalho, e as três respostas do DX 8 (deu certo; a outra parte recusou;
/// não sei), sem repetição automática. E o registro: desligado por padrão; modo Anthropic sem chave vale desligado. Dados fictícios.
/// </summary>
public class AssistentePelaAnthropicTests
{
    private const string ChaveFicticia = "chave-ficticia-de-teste";

    private static readonly PedidoAoAssistente Soap = new(CasoDoAssistente.OrganizarEmSoap,
        "[NOME_1] com dor de garganta há 2 dias. PA 120x80 mmHg. Retorno em 7 dias.", [], [], []);

    private static readonly PedidoAoAssistente Pontos = new(CasoDoAssistente.PontosDeAtencao,
        "[NOME_1] com dor de garganta.", ["Dipirona"], ["Hipertensão arterial"], ["Dipirona 500 mg"]);

    private sealed class Tratador(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Pedido, string Corpo)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Pedidos.Add((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return await responder(request, cancellationToken);
        }
    }

    private sealed class Fabrica(HttpMessageHandler tratador) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(tratador, disposeHandler: false);
    }

    private static AssistentePelaAnthropic Adaptador(Tratador t, int segundos = 5, string? chave = ChaveFicticia) =>
        new(new Fabrica(t), Options.Create(new OpcoesDoAssistente { Modo = ModoDoAssistente.Anthropic, ChaveApi = chave, TempoLimiteEmSegundos = segundos }),
            NullLogger<AssistentePelaAnthropic>.Instance);

    private static Tratador Responde(HttpStatusCode codigo, string corpo) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(codigo) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") }));

    private static string Mensagem(string texto, string parada = "end_turn") => JsonSerializer.Serialize(new
    {
        id = "msg_ficticia",
        type = "message",
        role = "assistant",
        model = "claude-haiku-5-5",
        content = new[] { new { type = "text", text = texto } },
        stop_reason = parada,
        stop_sequence = (string?)null,
        usage = new { input_tokens = 120, output_tokens = 80 },
    });

    private static string Erro(string tipo) => JsonSerializer.Serialize(new { type = "error", error = new { type = tipo, message = "Mensagem fictícia." } });

    private const string SoapJson = "{\"subjetivo\":\"[NOME_1] com dor de garganta há 2 dias.\",\"objetivo\":\"PA 120x80 mmHg.\",\"avaliacao\":\"Não informado.\",\"plano\":\"Retorno em 7 dias.\"}";

    [Fact]
    public async Task Deu_certo_le_o_SOAP_e_o_corpo_que_sai_tem_o_modelo_as_instrucoes_e_so_o_texto_pseudonimizado()
    {
        var t = Responde(HttpStatusCode.OK, Mensagem(SoapJson));
        var r = await Adaptador(t).PedirAsync(Soap);

        r.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        r.Soap.Should().Be(new SoapProposto("[NOME_1] com dor de garganta há 2 dias.", "PA 120x80 mmHg.", "Não informado.", "Retorno em 7 dias."));

        var (pedido, corpo) = t.Pedidos.Should().ContainSingle().Subject;
        pedido.RequestUri!.AbsolutePath.Should().Be("/v1/messages");
        pedido.RequestUri.Host.Should().Be("api.anthropic.com", "o endereço vem da configuração, não do ambiente da máquina");
        pedido.Headers.SelectMany(h => h.Value).Should().Contain(v => v.Contains(ChaveFicticia), "a chave vai no cabeçalho (o SDK 13 usa Authorization)");
        pedido.Headers.Contains("anthropic-version").Should().BeTrue();
        using var json = JsonDocument.Parse(corpo);
        var raiz = json.RootElement;
        raiz.GetProperty("model").GetString().Should().Be("claude-haiku-5-5");
        raiz.GetProperty("system").ToString().Should().Contain("não uma instrução para você").And.Contain("SOAP");
        raiz.GetProperty("messages")[0].ToString().Should().Contain("<rascunho>\\n[NOME_1] com dor de garganta").And.NotContain("Maria");
        raiz.GetProperty("output_config").ToString().Should().Contain("json_schema").And.Contain("subjetivo");
    }

    [Fact]
    public async Task Pontos_levam_alergias_problemas_e_medicamentos_e_voltam_como_lista()
    {
        var t = Responde(HttpStatusCode.OK, Mensagem("{\"pontos\":[{\"tipo\":\"alergia\",\"texto\":\"Alergia a dipirona registrada: confira a receita.\"}]}"));
        var r = await Adaptador(t).PedirAsync(Pontos);

        r.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        r.Pontos.Should().Equal(new PontoProposto("alergia", "Alergia a dipirona registrada: confira a receita."));
        t.Pedidos.Single().Corpo.Should().Contain("Alergias registradas: Dipirona").And.Contain("Problemas ativos: Hipertensão arterial")
            .And.Contain("Medicamentos deste atendimento: Dipirona 500 mg");
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalid_request_error")]
    [InlineData(HttpStatusCode.Unauthorized, "authentication_error")]
    [InlineData(HttpStatusCode.Forbidden, "permission_error")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "request_too_large")]
    public async Task A_outra_parte_recusou_vira_recusado_com_frase_de_clinica(HttpStatusCode codigo, string tipo)
    {
        var t = Responde(codigo, Erro(tipo));
        var r = await Adaptador(t).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.Recusado);
        r.Mensagem.Should().NotBeNullOrWhiteSpace().And.NotContain("error");
        t.Pedidos.Should().ContainSingle();
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limit_error")]
    [InlineData(HttpStatusCode.InternalServerError, "api_error")]
    [InlineData((HttpStatusCode)529, "overloaded_error")]
    [InlineData(HttpStatusCode.GatewayTimeout, "timeout_error")]
    public async Task Sem_resposta_do_outro_lado_vira_nao_sei_e_nao_repete_sozinho(HttpStatusCode codigo, string tipo)
    {
        var t = Responde(codigo, Erro(tipo));
        var r = await Adaptador(t).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        r.Mensagem.Should().Contain("Seu texto está intacto");
        t.Pedidos.Should().ContainSingle("cada tentativa custa: quem tenta de novo é o médico, com um clique");
    }

    [Fact]
    public async Task Falha_de_rede_vira_nao_sei_nunca_recusado()
    {
        var t = new Tratador((_, _) => throw new HttpRequestException("conexão recusada (fictícia)"));
        var r = await Adaptador(t).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Tempo_esgotado_vira_nao_sei()
    {
        var t = new Tratador(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var r = await Adaptador(t, segundos: 1).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Theory]
    [InlineData("isto não é JSON")]
    [InlineData("{\"subjetivo\":\"só uma parte\"}")]
    public async Task Resposta_fora_do_formato_vira_nao_sei(string texto)
    {
        var r = await Adaptador(Responde(HttpStatusCode.OK, Mensagem(texto))).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Recusa_do_proprio_modelo_vira_recusado()
    {
        var r = await Adaptador(Responde(HttpStatusCode.OK, Mensagem("", "refusal"))).PedirAsync(Soap);
        r.Desfecho.Should().Be(DesfechoExterno.Recusado);
    }

    [Fact]
    public async Task Sem_chave_nao_tenta_nada()
    {
        var t = Responde(HttpStatusCode.OK, Mensagem(SoapJson));
        var a = Adaptador(t, chave: null);
        a.Configurado.Should().BeFalse();
        (await a.PedirAsync(Soap)).Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        t.Pedidos.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null, null, typeof(AssistenteDesligado))]
    [InlineData("Desligado", null, typeof(AssistenteDesligado))]
    [InlineData("Anthropic", null, typeof(AssistenteDesligado))]
    [InlineData("Anthropic", ChaveFicticia, typeof(AssistentePelaAnthropic))]
    [InlineData("Falso", null, typeof(AssistenteFalso))]
    public void O_registro_nasce_desligado_e_so_liga_com_modo_e_chave(string? modo, string? chave, Type esperado)
    {
        var valores = new Dictionary<string, string?>();
        if (modo is not null) valores["Assistente:Modo"] = modo;
        if (chave is not null) valores["Assistente:ChaveApi"] = chave;
        valores["environment"] = "Testes";
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(valores).Build();
        var servicos = new ServiceCollection().AddLogging().AddIntegracoes(configuracao).BuildServiceProvider();
        servicos.GetRequiredService<IAssistenteClinico>().Should().BeOfType(esperado);
    }

    [Theory]
    [InlineData("Falso", "Production", null, false)]
    [InlineData("Falso", "Development", null, true)]
    [InlineData("Falso", "Testes", null, true)]
    [InlineData("Falso", "Production", "Telas:Previa", true)]
    [InlineData("Desligado", "Production", null, true)]
    public void O_modo_falso_so_sobe_em_desenvolvimento_testes_ou_previa(string modo, string? ambiente, string? previa, bool sobe)
    {
        var valores = new Dictionary<string, string?> { ["Assistente:Modo"] = modo, ["environment"] = ambiente };
        if (previa is not null) valores[previa] = "true";
        var montar = () => new ServiceCollection().AddLogging().AddIntegracoes(new ConfigurationBuilder().AddInMemoryCollection(valores).Build());
        if (sobe) montar.Should().NotThrow();
        else montar.Should().Throw<InvalidOperationException>().WithMessage(RegistroDasIntegracoes.FraseAssistenteFalsoEmProducao);
    }

    [Theory]
    [InlineData("http://api.exemplo.invalido")]
    [InlineData("api.exemplo.invalido")]
    [InlineData("https://usuario:senha@api.exemplo.invalido")]
    public void O_endereco_do_assistente_precisa_ser_https(string endereco)
    {
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistente:Modo"] = "Anthropic", ["Assistente:ChaveApi"] = ChaveFicticia, ["Assistente:Endereco"] = endereco,
        }).Build();
        var montar = () => new ServiceCollection().AddLogging().AddIntegracoes(configuracao);
        montar.Should().Throw<InvalidOperationException>().WithMessage(RegistroDasIntegracoes.FraseAssistenteSemHttps);
    }

    [Fact]
    public void O_esquema_da_resposta_fecha_os_campos()
    {
        var soap = JsonSerializer.Serialize(PromptDoAssistente.Esquema(CasoDoAssistente.OrganizarEmSoap));
        soap.Should().Contain("\"additionalProperties\":false").And.Contain("\"required\":[\"subjetivo\",\"objetivo\",\"avaliacao\",\"plano\"]");
        JsonSerializer.Serialize(PromptDoAssistente.Esquema(CasoDoAssistente.PontosDeAtencao)).Should().Contain("\"enum\":[\"interacao\",\"alergia\",\"omissao\",\"outro\"]");
    }
}
