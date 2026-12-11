using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Uma correção de forma no comprovante: o que mudou, quem, quando e por quê (da trilha).</summary>
public sealed record CorrecaoNoComprovante(DateTimeOffset Quando, string Quem, string Frase, string? Motivo);

/// <summary>
/// v118 (defeito D3): depois de "Trocar a forma" ou "Corrigir a divisão", quem reabre o comprovante vê o que mudou. A fonte é a
/// própria trilha, gravada no mesmo salvamento do ato; vale também para as correções feitas antes desta versão.
/// </summary>
public sealed partial class ServicoDoBalcao
{
    private const string AcaoDaTroca = "balcao.forma-trocada", AcaoDaDivisao = "balcao.divisao-corrigida";

    private async Task<ComprovanteDoBalcao> ComCorrecoesAsync(ComprovanteDoBalcao c, CancellationToken ct)
    {
        var trilha = await Dados.ListarAsync(
            Dados.Ler<RegistroDeAuditoria>()
                .Where(x => x.EntidadeId == c.RecebimentoId && x.Entidade == nameof(RecebimentoNoBalcao) && (x.Acao == AcaoDaTroca || x.Acao == AcaoDaDivisao))
                .OrderBy(x => x.Momento).ThenBy(x => x.Id),
            ct).ConfigureAwait(false);
        if (trilha.Count == 0) return c;
        var prefixo = $"Comprovante {c.NumeroFormatado}: ";
        return c with
        {
            Correcoes = trilha.Select(x =>
            {
                var frase = x.Resumo.StartsWith(prefixo, StringComparison.Ordinal) ? x.Resumo[prefixo.Length..] : x.Resumo;
                return new CorrecaoNoComprovante(x.Momento, x.UsuarioNome, string.Concat(frase[..1].ToUpperInvariant(), frase.AsSpan(1)).TrimEnd('.'), x.Motivo?.TrimEnd('.'));
            }).ToList(),
        };
    }
}
