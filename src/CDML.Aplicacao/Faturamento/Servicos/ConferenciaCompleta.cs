using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// A conferência inteira de uma guia, num lugar só (serviço de guias e leitura do detalhe usam esta):
/// aplica os preços da tabela vigente na data do atendimento, lista as pendências (que bloqueiam) e os
/// avisos (que não bloqueiam): preço que mudou desde a última conferência e guia possivelmente repetida.
/// </summary>
internal static class ConferenciaCompleta
{
    /// <summary>Aplica à guia (rascunho ou pronta) os preços da tabela vigente na data do atendimento.</summary>
    public static async Task PrecificarAsync(IDadosDoFinanceiro dados, Guia guia, CancellationToken ct)
    {
        var codigos = guia.Itens.Select(i => i.CodigoTuss).Distinct().ToList();
        var data = guia.DataDoAtendimento;
        var precos = await dados.ListarAsync(dados.Ler<PrecoDeProcedimento>().Where(p => p.ConvenioId == guia.ConvenioId && codigos.Contains(p.CodigoTuss)
            && p.VigenteDe <= data && (p.VigenteAte == null || p.VigenteAte >= data)), ct).ConfigureAwait(false);
        guia.AplicarPrecos(codigo => precos.Where(p => p.CodigoTuss == codigo).OrderByDescending(p => p.VigenteDe)
            .Select(p => ((decimal Valor, string Descricao, string CodigoTabela)?)(p.Valor, p.Descricao, p.CodigoTabela)).FirstOrDefault());
    }

    public static async Task<ConferenciaDaGuia> ConferirAsync(IDadosDoFinanceiro dados, Guia guia, ConvenioDeFaturamento convenio, DateOnly hoje, CancellationToken ct)
    {
        var codigos = guia.Itens.Select(i => i.CodigoTuss).Distinct().ToList();
        var antes = guia.Itens.Select(i => (i.CodigoTuss, i.ValorUnitario)).ToList();
        await PrecificarAsync(dados, guia, ct).ConfigureAwait(false);

        var avisos = new List<AvisoDaGuia>();
        if (guia.AvisoDePreco is { } aviso)
        {
            avisos.Add(new AvisoDaGuia(CodigosDeAviso.PrecoAlterado, aviso));
        }
        else
        {
            for (var i = 0; i < guia.Itens.Count && i < antes.Count; i++)
            {
                var (codigo, valorAntes) = antes[i];
                var agora = guia.Itens[i].ValorUnitario;
                if (valorAntes is { } va && agora is { } vn && va != vn)
                {
                    avisos.Add(new AvisoDaGuia(CodigosDeAviso.PrecoAlterado,
                        $"o preço de {codigo} mudou na tabela de {Dinheiro.Formatar(va)} para {Dinheiro.Formatar(vn)}: confira o valor e marque como pronta de novo"));
                }
            }
        }

        avisos.AddRange(await PossiveisRepeticoesAsync(dados, guia, codigos, ct).ConfigureAwait(false));
        var detalhes = Conferencia.Detalhadas(guia, convenio, hoje);
        return new ConferenciaDaGuia(guia.Id, guia.Valor, detalhes.Select(d => d.Texto).ToList(), detalhes, avisos);
    }

    /// <summary>Outra guia (não cancelada) com o mesmo paciente, convênio, data e algum procedimento igual.</summary>
    private static async Task<IReadOnlyList<AvisoDaGuia>> PossiveisRepeticoesAsync(IDadosDoFinanceiro dados, Guia guia, List<string> codigos, CancellationToken ct)
    {
        var outras = await dados.ListarAsync(
            dados.Ler<Guia>().Where(g => g.Id != guia.Id && g.Situacao != SituacaoDaGuia.Cancelada && g.PacienteId == guia.PacienteId && g.ConvenioId == guia.ConvenioId
                && g.DataDoAtendimento == guia.DataDoAtendimento && g.Itens.Any(i => codigos.Contains(i.CodigoTuss)))
            .OrderBy(g => g.Numero).Select(g => new { g.Id, g.Numero }), ct).ConfigureAwait(false);
        return outras.Select(o => new AvisoDaGuia(CodigosDeAviso.PossivelRepeticao,
            $"possível guia repetida: a guia {o.Numero} tem o mesmo paciente, convênio, procedimento e data", o.Id)).ToList();
    }
}
