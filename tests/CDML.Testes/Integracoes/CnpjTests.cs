using System.Net;
using CDML.Aplicacao.Portas;
using CDML.Integracoes.Cnpj;
using FluentAssertions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CDML.Testes.Integracoes;

public class CnpjTests
{
    // Resposta no formato da BrasilAPI, com dados inventados.
    private const string RespostaFicticia = """
        {"cnpj":"11222333000181","razao_social":"FORNECEDORA FICTICIA DE MATERIAIS LTDA","nome_fantasia":"FICTICIA MATERIAIS",
         "descricao_situacao_cadastral":"ATIVA","descricao_tipo_de_logradouro":"RUA","logradouro":"DAS FLORES INVENTADAS",
         "numero":"100","complemento":"SALA 2","bairro":"CENTRO","municipio":"CIDADE EXEMPLO","uf":"RJ","cep":"20000-000",
         "ddd_telefone_1":"2130000000","email":"CONTATO@FICTICIA.EXEMPLO","capital_social":1000.0,"qsa":[]}
        """;

    private static ConsultaDeCnpjBrasilApi Consulta(ManipuladorFalso manipulador, OpcoesDeCnpj? opcoes = null, IMemoryCache? cache = null) =>
        new(new FabricaFalsa(manipulador, "https://brasilapi.exemplo/"), cache ?? new MemoryCache(new MemoryCacheOptions()),
            Options.Create(opcoes ?? new OpcoesDeCnpj()), NullLogger<ConsultaDeCnpjBrasilApi>.Instance);

    [Theory]
    [InlineData("11.222.333/0001-81")]
    [InlineData("11222333000181")]
    [InlineData("12.ABC.345/01DE-35")]
    [InlineData("12abc34501de35")]
    public void Cnpj_numerico_e_alfanumerico_validos(string cnpj)
    {
        ValidadorDeCnpj.Validar(cnpj).Should().BeNull();
    }

    [Theory]
    [InlineData("11.222.333/0001-82", "dígitos verificadores")]
    [InlineData("12.ABC.345/01DE-36", "dígitos verificadores")]
    [InlineData("11.111.111/1111-11", "não existe")]
    [InlineData("1122233300018", "14 caracteres")]
    [InlineData("12.ABC.345/01DE-3A", "últimos")]
    [InlineData("12.ABÇ.345/01DE-35", "letras de A a Z")]
    [InlineData("", "Informe")]
    public void Cnpj_invalido_diz_o_motivo(string cnpj, string trecho)
    {
        ValidadorDeCnpj.Validar(cnpj).Should().Contain(trecho);
    }

    [Fact]
    public void Digito_do_alfanumerico_segue_o_exemplo_da_Receita()
    {
        ValidadorDeCnpj.DigitosVerificadores("12ABC34501DE").Should().Be("35");
        ValidadorDeCnpj.Formatar("12abc34501de35").Should().Be("12.ABC.345/01DE-35");
    }

    [Fact]
    public async Task Sucesso_preenche_a_empresa_e_consulta_o_endereco_certo()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, RespostaFicticia);

        var resposta = await Consulta(manipulador).ConsultarAsync("11.222.333/0001-81");

        resposta.Desfecho.Should().Be(DesfechoExterno.Sucesso);
        resposta.Empresa.Should().BeEquivalentTo(new EmpresaConsultada(
            "11222333000181", "FORNECEDORA FICTICIA DE MATERIAIS LTDA", "FICTICIA MATERIAIS", "ATIVA", "RUA DAS FLORES INVENTADAS",
            "100", "SALA 2", "CENTRO", "CIDADE EXEMPLO", "RJ", "20000000", "2130000000", "contato@ficticia.exemplo"));
        manipulador.Pedidos.Single().Pedido.RequestUri!.ToString().Should().Be("https://brasilapi.exemplo/api/cnpj/v1/11222333000181");
    }

    [Fact]
    public async Task Nao_encontrado_404_e_recusado()
    {
        var resposta = await Consulta(ManipuladorFalso.Responde(HttpStatusCode.NotFound, """{"message":"CNPJ 11222333000181 não encontrado."}"""))
            .ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        resposta.Mensagem.Should().Contain("CNPJ não encontrado");
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Limite_de_uso_e_erro_do_servidor_sao_nao_sei(HttpStatusCode codigo)
    {
        var resposta = await Consulta(ManipuladorFalso.Responde(codigo)).ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        resposta.Mensagem.Should().Contain("preencha à mão");
    }

    [Fact]
    public async Task Falha_de_rede_nunca_vira_recusado()
    {
        var resposta = await Consulta(ManipuladorFalso.Lanca(new HttpRequestException("sem rota"))).ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Tempo_esgotado_e_nao_sei()
    {
        var lento = new ManipuladorFalso(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var resposta = await Consulta(lento, new OpcoesDeCnpj { TempoLimiteEmSegundos = 0 }).ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        resposta.Mensagem.Should().Contain("demorou");
    }

    [Theory]
    [InlineData("isto não é json")]
    [InlineData("{}")]
    public async Task Resposta_ilegivel_e_nao_sei(string corpo)
    {
        var resposta = await Consulta(ManipuladorFalso.Responde(HttpStatusCode.OK, corpo)).ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
    }

    [Fact]
    public async Task Desligada_nao_tenta_nada()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, RespostaFicticia);

        var resposta = await Consulta(manipulador, new OpcoesDeCnpj { Ligado = false }).ConsultarAsync("11222333000181");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoConfigurado);
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Cpf_nunca_e_consultado()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, RespostaFicticia);

        var resposta = await Consulta(manipulador).ConsultarAsync("529.982.247-25");

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        resposta.Mensagem.Should().Contain("CPF");
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Cnpj_invalido_e_recusado_sem_ir_a_rede()
    {
        var manipulador = ManipuladorFalso.Responde(HttpStatusCode.OK, RespostaFicticia);

        var resposta = await Consulta(manipulador).ConsultarAsync("11.222.333/0001-82");

        resposta.Desfecho.Should().Be(DesfechoExterno.Recusado);
        manipulador.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public async Task Alfanumerico_que_o_servico_ainda_nao_aceita_e_nao_sei_e_nao_recusado()
    {
        var resposta = await Consulta(ManipuladorFalso.Responde(HttpStatusCode.BadRequest, """{"message":"CNPJ inválido"}"""))
            .ConsultarAsync("12.ABC.345/01DE-35");

        resposta.Desfecho.Should().Be(DesfechoExterno.NaoSeSabe);
        resposta.Mensagem.Should().Contain("letras");
    }

    [Fact]
    public async Task Sucesso_fica_em_cache_e_nao_sei_nao()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var ok = ManipuladorFalso.Responde(HttpStatusCode.OK, RespostaFicticia);
        await Consulta(ok, cache: cache).ConsultarAsync("11222333000181");
        await Consulta(ok, cache: cache).ConsultarAsync("11.222.333/0001-81");
        ok.Pedidos.Should().HaveCount(1);

        var foraDoAr = ManipuladorFalso.Responde(HttpStatusCode.ServiceUnavailable);
        await Consulta(foraDoAr, cache: cache).ConsultarAsync("12ABC34501DE35");
        await Consulta(foraDoAr, cache: cache).ConsultarAsync("12ABC34501DE35");
        foraDoAr.Pedidos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Cancelamento_de_quem_chamou_e_respeitado()
    {
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();
        var lento = new ManipuladorFalso(async (_, _, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var acao = () => Consulta(lento).ConsultarAsync("11222333000181", cancelado.Token);

        await acao.Should().ThrowAsync<OperationCanceledException>();
    }
}
