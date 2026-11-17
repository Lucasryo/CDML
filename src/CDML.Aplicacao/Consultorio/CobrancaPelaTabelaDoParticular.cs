using System.Globalization;
using CDML.Aplicacao.Consultorio.Portas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// A porta <see cref="ICobrancaDoParticular"/> pela tabela do particular da recepção (a mesma regra do balcão:
/// <see cref="TabelaDoParticular.PrecoPara"/>). Só lê; quem recebe é o balcão.
/// </summary>
public sealed class CobrancaPelaTabelaDoParticular : ICobrancaDoParticular
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<CobrancaDoAtendimento?> CobrancaAsync(IDadosDoFinanceiro dados, Agendamento atendido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(atendido);
        if (atendido.ConvenioId is not null)
        {
            return null;
        }

        var precos = await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == atendido.Tipo), ct).ConfigureAwait(false);
        var preco = TabelaDoParticular.PrecoPara(precos, atendido.Tipo, atendido.CodigoDoProcedimento, atendido.ProfissionalId, atendido.Data);
        return preco is null
            ? new CobrancaDoAtendimento(true, null, null, "A receber no balcão. A tabela do particular não tem preço para este atendimento: o balcão informa o valor.")
            : new CobrancaDoAtendimento(true, preco.Valor, preco.Descricao, $"A receber no balcão: {preco.Valor.ToString("C", PtBr)} ({preco.Descricao}).");
    }
}
