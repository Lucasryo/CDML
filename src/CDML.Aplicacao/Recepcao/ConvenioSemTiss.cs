using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v92 (dono): o convênio que não é operadora ANS (cartão ou assistência) não gera guia. Na marcação e na troca da chegada, a
/// escolha dele vira um atendimento PARTICULAR (<see cref="Agendamento.ConvenioId"/> nulo: paga no balcão, "Pago" ou "A receber no
/// dia") com a etiqueta e a tabela de preço do convênio (<see cref="Agendamento.TabelaDoConvenioId"/>). A regra mora aqui, num lugar só.
/// </summary>
public static class ConvenioSemTiss
{
    /// <summary>O convênio escolhido separado em (o que gera guia, o da tabela do particular). Sem escolha: os dois nulos.</summary>
    public static async Task<(Guid? ConvenioId, Guid? TabelaDoConvenioId)> SepararAsync(IDadosDoFinanceiro dados, Guid? convenioId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (convenioId is not { } id) return (null, null);
        var operadora = await dados.PrimeiroAsync(dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == id).Select(c => (bool?)c.EhOperadoraAns), ct).ConfigureAwait(false);
        return operadora == false ? (null, id) : (id, null);
    }

    /// <summary>A etiqueta do atendimento particular pela tabela de um cartão: "Particular · nome".</summary>
    public static string Etiqueta(string nomeDoConvenio) => $"Particular · {nomeDoConvenio}";
}
