using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Os campos errados da triagem, todos de uma vez, com o nome do campo da tela (B16).</summary>
public static class ErrosDaTriagem
{
    public static ResultadoDaAcao NaTela(IReadOnlyList<CDML.Dominio.Financeiro.ErroDeCampo> erros)
    {
        ArgumentNullException.ThrowIfNull(erros);
        var campos = new Dictionary<string, string>();
        foreach (var e in erros)
        {
            var campo = e.Campo.Length > 0 ? char.ToUpperInvariant(e.Campo[0]) + e.Campo[1..] : "Queixa";
            campos.TryAdd(campo, e.Frase);
        }

        return ResultadoDaAcao.Recusado(campos.Count == 1 ? "Nada foi gravado. Corrija o campo marcado." : "Nada foi gravado. Corrija os campos marcados.", campos);
    }
}

/// <summary>A triagem sobre o motor (IServicoDaTriagem). Só traduz.</summary>
public sealed class TriagemSobreOMotor(IServicoDaTriagem servico) : ITriagemNaTela
{
    public Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default) => servico.FilaAsync(ct);

    public Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default) => servico.TriagemAsync(agendamentoId, ct);

    public async Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default)
    {
        var r = await servico.TriarAsync(agendamentoId, triagem, ct);
        return r.Sucesso
            ? new TriagemGravada(ResultadoDaAcao.Feito($"Triagem gravada: {RegrasDaTriagem.Rotulo(r.Valor!.Classificacao)}.", r.Valor.Id), r.Valor)
            : new TriagemGravada(r.Erros.Count > 1 ? ErrosDaTriagem.NaTela(r.Erros) : Traducao.Acao(r, string.Empty), null);
    }

    public ClassificacaoDeRisco Sugerir(TriagemInformada triagem) => servico.Sugerir(triagem);
}
