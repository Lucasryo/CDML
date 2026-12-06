using System.Net;
using CDML.Testes.Acesso.Apoio;
using CDML.Web.Entrada;
using CDML.Web.Ligacoes;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Dicom;

/// <summary>
/// DX 12, montado como na produção: abrir o anexo, a miniatura do anexo e o PDF do exame de imagem grava a leitura na trilha
/// ("Quem leu o prontuário"). Um site de fora não dispara isso pelo navegador de quem está logado: 403 com a frase, antes do serviço.
/// O mesmo pedido vindo do próprio sistema passa do filtro (404: o id é inventado). Dados fictícios.
/// Prova negativa: sem o <c>SoDoProprioSistema</c> em um dos três endereços, o pedido de outro site volta 404 e este teste cai.
/// </summary>
public class ArquivosDaFichaSoPeloSistemaTests
{
    private const string Gestor = "gestora.origem@clinica.exemplo";

    private const string Senha = "Fict-2026-senha-longa";

    private static async Task<(HttpStatusCode Situacao, string Corpo)> PedirAsync(NavegadorDeTeste n, string endereco, string secFetchSite)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Get, endereco);
        pedido.Headers.Add(OrigemDoPedido.Cabecalho, secFetchSite);
        using var resposta = await n.PedirAsync(pedido);
        return (resposta.StatusCode, await resposta.Content.ReadAsStringAsync());
    }

    [FatoComPostgres]
    public async Task Anexo_miniatura_e_pdf_do_exame_pedidos_por_outro_site_recebem_403_e_pelo_sistema_passam_do_filtro()
    {
        await using var h = await HospedeiroDeTeste.CriarAsync(configuracao: new Dictionary<string, string?>
        {
            [HospedeiroDeTeste.ChaveComoNaProducao] = "true",
            ["Acesso:SegundoFator"] = "false",
        });
        var provisoria = await h.CriarGestorPeloComandoAsync(Gestor);
        using var n = h.NovoNavegador();
        await n.AbrirAsync("/entrar");
        (await n.EnviarAsync("/entrar", ("Dados.Email", Gestor), ("Dados.Senha", provisoria))).Destino.Should().Be("/entrar/nova-senha");
        await n.AbrirAsync("/entrar/nova-senha");
        (await n.EnviarAsync("/entrar/nova-senha", ("Dados.Nova", Senha), ("Dados.Confirmacao", Senha))).Destino.Should().Be("/");

        var id = Guid.NewGuid();
        string[] enderecos =
        [
            DicomNaWeb.EnderecoDoAnexo + id,
            DicomNaWeb.EnderecoDoAnexo + id + "/miniatura",
            $"/consultorio/dicom/exame/{id}.pdf",
        ];
        foreach (var endereco in enderecos)
        {
            var deFora = await PedirAsync(n, endereco, "cross-site");
            deFora.Should().Be((HttpStatusCode.Forbidden, DicomNaWeb.FraseDoAnexoDeOutroSite), endereco);
            var doSistema = await PedirAsync(n, endereco, "same-origin");
            doSistema.Situacao.Should().Be(HttpStatusCode.NotFound, endereco);
        }
    }
}
