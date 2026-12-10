using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v118 (A1): a parte do dinheiro da correção ENQUANTO a do Financeiro não chega. Não mexe em dinheiro nenhum: o horário sem conta no
/// caixa corrige; com conta, recusa com a frase (nada fica errado pela metade). O Financeiro troca este registro pelo dele (ContaNaCorrecaoDoAtendimento) quando avisar.
/// </summary>
public sealed class ContaNaCorrecaoProvisoria(IDadosDoFinanceiro dados) : IContaNaCorrecaoDoAtendimento
{
    public const string FraseDaConta = "Este horário tem conta no caixa: a correção com a conta ainda não está pronta. Fale com o financeiro.";

    private static readonly EfeitoNaConta SemDinheiro = new(0m, null, null, 0m, 0m, null, null, null);

    public Task<EfeitoNaConta> PreverAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => EfeitoAsync(c, ct);

    public Task<EfeitoNaConta> AplicarAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => EfeitoAsync(c, ct);

    private async Task<EfeitoNaConta> EfeitoAsync(CorrecaoDoAtendimento correcao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(correcao);
        var chave = ServicoDoBalcao.ChaveDoAtendimento(correcao.AgendamentoId);
        return await dados.ExisteAsync(dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct).ConfigureAwait(false)
            ? SemDinheiro with { Bloqueio = FraseDaConta }
            : SemDinheiro;
    }
}
