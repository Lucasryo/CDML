using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

/// <summary>
/// v114 (dono, 05/12/2026), num lugar só (a troca do atendimento e a correção): leva a conta ao valor novo. A parcelada também se
/// acerta: o que sobe entra na última parcela em aberto; o que desce sai das parcelas em aberto, nunca abaixo do já recebido.
/// </summary>
public static class AcertoDoValorDaConta
{
    public static void LevarSemSalvar(IDadosDoFinanceiro dados, Titulo titulo, decimal novo, DateOnly competencia, string origem, Guid agendamentoId, string motivo,
        DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(titulo);
        var total = titulo.ValorTotal;
        if (novo == total) return;
        var pago = titulo.Parcelas.Sum(p => p.ValorBaixado);
        var parcelada = titulo.Parcelas.Count != 1;
        if (novo > total)
        {
            dados.Adicionar(parcelada ? titulo.SomarNaUltimaParcela(novo - total, hoje, competencia, origem, agendamentoId, motivo, autor, agora)
                : titulo.DevolverAoValor(novo - total, hoje, competencia, origem, agendamentoId, motivo, autor, agora));
        }
        else if (parcelada)
        {
            foreach (var ajuste in titulo.ReduzirParaOValor(Math.Max(novo, pago), hoje, competencia, origem, agendamentoId, motivo, autor, agora)) dados.Adicionar(ajuste);
        }
        else if (Math.Min(total - novo, total - pago) is var corte && corte > 0)
        {
            dados.Adicionar(titulo.AbaterDoValor(corte, hoje, competencia, origem, agendamentoId, motivo, autor, agora));
        }
    }
}
