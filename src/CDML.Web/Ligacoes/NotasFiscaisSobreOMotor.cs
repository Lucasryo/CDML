using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Notas;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>As notas fiscais sobre IServicoDeNotasFiscais e IServicoDeAnexos (o download): só tradução.</summary>
public sealed class NotasFiscaisSobreOMotor(IServicoDeNotasFiscais servico, IServicoDeAnexos anexos) : INotasFiscaisNaTela
{
    private static readonly IReadOnlyDictionary<string, string> Campos = new Dictionary<string, string>
    {
        ["arquivos"] = "Arquivos", ["categoria"] = "Categoria", ["ate"] = "Ate", ["emissao"] = "Arquivos",
    };

    public async Task<PreviaDasNotasNaTela> PreverAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct = default)
    {
        var r = await servico.PreverAsync(arquivos, ct);
        var feito = r.Valor is { } p ? $"{Quantas(p.Novas, "nota nova", "notas novas")}; {Quantas(p.Ignoradas, "fica de fora", "ficam de fora")}." : "Prévia pronta.";
        return new PreviaDasNotasNaTela(Traducao.Acao(r, feito, Campos), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ImportarAsync(IReadOnlyList<ArquivoEnviado> arquivos, IReadOnlyList<EscolhaDaNota>? escolhas, CancellationToken ct = default)
    {
        var r = await servico.ImportarAsync(arquivos, escolhas, ct);
        if (!r.Sucesso) return Traducao.Acao(r, string.Empty, Campos);
        var x = r.Valor!;
        var frase = $"{Quantas(x.Importadas.Count, "nota importada", "notas importadas")}" + (x.Ignoradas > 0 ? $"; {Quantas(x.Ignoradas, "ficou de fora", "ficaram de fora")}" : string.Empty)
            + (x.Recusadas.Count > 0 ? $"; {Quantas(x.Recusadas.Count, "recusada", "recusadas")}: {string.Join(" ", x.Recusadas.Select(n => n.Motivo).Distinct())}" : string.Empty) + ".";
        return x.Importadas.Count == 0 && x.Recusadas.Count > 0 ? ResultadoDaAcao.Recusado(frase) : ResultadoDaAcao.Feito(frase);
    }

    public Task<IReadOnlyList<NotaDaConta>> DaContaAsync(Guid tituloId, CancellationToken ct = default) => servico.DaContaAsync(tituloId, ct);

    public async Task<ExportacaoNaTela> ExportarAsync(ExportacaoDeNotas pedido, CancellationToken ct = default)
    {
        var r = await servico.ExportarAsync(pedido, ct);
        return new ExportacaoNaTela(Traducao.Acao(r, "Arquivo para o contador pronto.", Campos),
            r.Valor is { } a ? new Contratos.ArquivoGerado(a.NomeDoArquivo, a.TipoDeConteudo, a.Conteudo) : null);
    }

    public async Task<Contratos.ArquivoGerado?> BaixarAsync(Guid anexoId, CancellationToken ct = default)
    {
        var aberto = await anexos.AbrirAsync(anexoId, ct);
        if (aberto is null) return null;
        await using var conteudo = aberto.Conteudo;
        using var memoria = new MemoryStream();
        await conteudo.CopyToAsync(memoria, ct);
        return new Contratos.ArquivoGerado(aberto.NomeOriginal, aberto.TipoDeConteudo, memoria.ToArray());
    }

    private static string Quantas(int n, string um, string varios) => $"{n} {(n == 1 ? um : varios)}";
}
