using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v118 (A1): a parte do dinheiro da correção ENQUANTO a do Financeiro não chega. Não mexe em dinheiro nenhum: o horário sem conta no
/// caixa (nem a do atendimento nem a do extra do balcão) corrige; com conta, recusa com a frase (nada fica errado pela metade). O Financeiro troca este registro pelo dele (ContaNaCorrecaoDoAtendimento) quando avisar.
/// </summary>
public sealed class ContaNaCorrecaoProvisoria(IDadosDoFinanceiro dados) : IContaNaCorrecaoDoAtendimento
{
    public const string FraseDaConta = "Este horário já tem conta no caixa. Peça a correção ao financeiro.";

    private static readonly EfeitoNaConta SemDinheiro = new(0m, null, null, 0m, 0m, null, null, null);

    public Task<EfeitoNaConta> PreverAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => EfeitoAsync(c, ct);

    public Task<EfeitoNaConta> AplicarAsync(CorrecaoDoAtendimento c, CancellationToken ct = default) => EfeitoAsync(c, ct);

    private async Task<EfeitoNaConta> EfeitoAsync(CorrecaoDoAtendimento correcao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(correcao);
        // Revisão da Qualidade (v118): a conta do extra (procedimento lançado no balcão) também é do paciente de antes.
        var (chave, doExtra) = (ServicoDoBalcao.ChaveDoAtendimento(correcao.AgendamentoId), ServicoDoBalcao.ChaveDoExtra(correcao.AgendamentoId));
        return await dados.ExisteAsync(dados.Ler<Titulo>().Where(t => (t.ChaveDeOrigem == chave || t.ChaveDeOrigem == doExtra) && t.CanceladoEm == null), ct).ConfigureAwait(false)
            ? SemDinheiro with { Bloqueio = FraseDaConta }
            : SemDinheiro;
    }
}
