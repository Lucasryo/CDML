using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A trava do pagamento do particular (rodada v13, decisão do dono: paga ao marcar ou na chegada, nunca depois), num lugar só para
/// as quatro portas: Chamar e Iniciar da recepção e do consultório. Sem a porta do balcão (<see cref="IPagamentoDoAtendimento"/>),
/// não trava (padrão do projeto: o que não se sabe não vira palpite).
/// </summary>
public static class TravaDoPagamento
{
    private static readonly System.Globalization.CultureInfo PtBr = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A frase da recusa, junto do campo "pagamento": "Falta receber R$ 180,00 na recepção."</summary>
    public static string Frase(decimal falta) => $"Falta receber R$ {falta.ToString("N2", PtBr)} na recepção.";

    public static async Task ExigirPagoAsync(IDadosDoFinanceiro dados, IPagamentoDoAtendimento? pagamento, Agendamento a, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(a);
        if (pagamento is null || a.ConvenioId is not null)
        {
            return;
        }

        if (await dados.ExisteAsync(dados.Ler<LiberacaoDoPagamento>().Where(l => l.AgendamentoId == a.Id), ct).ConfigureAwait(false))
        {
            return;
        }

        if (await pagamento.FaltaReceberParaEntrarAsync(a.Id, ct).ConfigureAwait(false) is > 0m and var falta)
        {
            throw new RegraVioladaException(Frase(falta), "pagamento");
        }
    }
}
