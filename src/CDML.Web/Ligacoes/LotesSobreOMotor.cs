using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Ligacoes;

/// <summary>Os lotes de guias sobre IServicoDeLotes: só tradução.</summary>
public sealed class LotesSobreOMotor(IServicoDeLotes servico) : ILotesNaTela
{
    public Task<PainelDosLotes> LerAsync(CancellationToken ct = default) => servico.LerAsync(ct);

    public Task<DetalheDoLote?> DetalharAsync(Guid loteId, CancellationToken ct = default) => servico.DetalharAsync(loteId, ct);

    public async Task<Contratos.ArquivoGerado?> ArquivoAsync(Guid loteId, CancellationToken ct = default) =>
        await servico.ArquivoAsync(loteId, ct) is { } a ? new Contratos.ArquivoGerado(a.NomeDoArquivo, a.TipoDeConteudo, a.Conteudo) : null;

    public async Task<ResultadoDaGeracaoDeLotes> GerarAsync(IReadOnlyList<PedidoDeLote> pedidos, CancellationToken ct = default) =>
        Geracao(await servico.GerarAsync(pedidos, ct));

    public async Task<ResultadoDaAcao> RegistrarEntregaAsync(Guid loteId, DateOnly? data, string? protocolo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarEntregaAsync(loteId, data, protocolo, ct), FraseDaEntrega);

    public async Task<ResultadoDaAcao> CancelarAsync(Guid loteId, string? motivo, CancellationToken ct = default) =>
        Traducao.Acao(await servico.CancelarAsync(loteId, motivo, ct), FraseDoCancelamento);

    public const string FraseDaEntrega = "Entrega registrada. O lote fica como entregue, com o protocolo.";

    public const string FraseDoCancelamento = "Lote cancelado. As guias voltam para as registradas sem lote.";

    /// <summary>O resultado do motor na tela: a primeira linha da recusa é o resumo; as outras, uma falha por guia.</summary>
    public static ResultadoDaGeracaoDeLotes Geracao(Resultado<LotesGerados> r)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Sucesso && r.Valor is { } v)
        {
            var frase = v.Lotes.Count == 1
                ? $"Lote {v.Lotes[0].Numero} de {v.Lotes[0].Convenio} gerado com {Formato.Quantos(v.Guias, "guia", "guias")}. Baixe o arquivo e entregue no portal do convênio."
                : $"{v.Lotes.Count} lotes gerados com {Formato.Quantos(v.Guias, "guia", "guias")}. Baixe cada arquivo e entregue no portal do convênio.";
            return new(true, frase, [], v);
        }

        var linhas = (r.Mensagem ?? "Nenhum lote foi gerado.").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(false, linhas[0], linhas.Skip(1).ToList());
    }
}
