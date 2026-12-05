using System.Globalization;
using CDML.Aplicacao.Consultorio.Portas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// A porta <see cref="ICobrancaDoParticular"/> da v8: a consulta pela tabela do particular mais os procedimentos marcados no
/// atendimento, pela mesma conta do balcão (<see cref="Dominio.Consultorio.RegrasDosProcedimentos.ValorNoBalcao"/>). Só lê;
/// quem recebe é o balcão, que propõe o mesmo total.
/// </summary>
public sealed class CobrancaComProcedimentos : ICobrancaDoParticular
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

        var conta = await ServicoDoAtendimentoV8.ContaDoAgendamentoAsync(dados, atendido, true, ct).ConfigureAwait(false);
        if (conta.Total is not { } total)
        {
            return new CobrancaDoAtendimento(true, null, null, $"A receber no balcão. {await Recepcao.ContaDoAgendamento.TabelaDoAtendimentoAsync(dados, atendido, ct).ConfigureAwait(false)} não tem preço para este atendimento: o balcão informa o valor.");
        }

        var partes = new List<string>();
        if (conta.DescricaoDaConsulta is { } d) partes.Add(d);
        partes.AddRange(conta.Procedimentos.Select(p => p.Quantidade == 1 ? p.Descricao : $"{p.Descricao} × {p.Quantidade}"));
        var descricao = string.Join(" + ", partes);
        var semConsulta = conta.Consulta is null ? " A consulta não tem preço na tabela: o balcão informa." : string.Empty;
        return new CobrancaDoAtendimento(true, total, descricao, $"A receber no balcão: {total.ToString("C", PtBr)} ({descricao}).{semConsulta}");
    }
}
