using CDML.Aplicacao.Analise.Relatorios;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// v123 (R3-14): o atendimento de convênio do mês que ainda não tem guia faturada (sem guia, guia em rascunho ou pronta, ou baixada
/// depois do fim do mês) não entrava em conta nenhuma de Repasses › Mês: o cartão "Fica para o próximo" dizia "0 guias" com o RDO
/// mostrando o mesmo atendimento em "A receber do período". Aqui ele é lido uma vez por mês, com o valor do RDO.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    /// <summary>Por profissional: quantos atendimentos de convênio do mês esperam a guia e quanto o RDO diz que falta receber deles.</summary>
    private async Task<Dictionary<Guid, (int Quantos, decimal Valor)>> ConvenioSemGuiaFaturadaAsync(DateOnly inicio, DateOnly fim, CancellationToken ct)
    {
        // A guia faturada até o fim do mês já está nas guias do repasse (paga, esperando o convênio ou já repassada): não conta de novo.
        // A que foi faturada depois e já teve desfecho (paga ou perda) entra ou entrou em outro mês: não há mais o que esperar dela.
        var agenda = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ConvenioId != null && a.Data >= inicio && a.Data <= fim
            && a.Situacao == SituacaoDoAgendamento.Atendido
            && !Dados.Ler<Guia>().Any(g => g.Id == a.GuiaId && Faturadas.Contains(g.Situacao)
                && (g.BaixadaEm <= fim || g.Situacao == SituacaoDaGuia.Paga || g.Situacao == SituacaoDaGuia.Perda))), ct).ConfigureAwait(false);
        var previsao = await PrevisaoDosHorarios.DaAgendaAsync(Dados, Hoje, agenda, ct).ConfigureAwait(false);
        return previsao.GroupBy(h => h.ProfissionalId).ToDictionary(g => g.Key, g => (g.Count(), g.Sum(h => h.AReceber)));
    }
}
