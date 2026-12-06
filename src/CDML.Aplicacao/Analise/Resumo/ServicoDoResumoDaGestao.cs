using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Portas;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// O resumo do dia da gestão (v115, "Resumo do dia" no Início). Não calcula nada que outra tela já calcula: junta, em sequência (nunca
/// em paralelo no mesmo contexto), a agenda e a receita prevista (<see cref="CentralDeRelatorios"/>, a mesma regra do relatório Receita
/// prevista) e o Recebido do Radar de hoje (o do RDO). O vencido, o a pagar e o que pede ação não estão aqui: o painel do Início e
/// "Precisa de você" já respondem a essas perguntas. Pede Financeiro.Ver (a agenda o exige primeiro).
/// </summary>
public sealed class ServicoDoResumoDaGestao(CentralDeRelatorios central, IRelogio relogio) : IResumoDaGestao
{
    public async Task<ResumoDaGestao> DeHojeAsync(CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        var agenda = await central.AgendaDaGestaoAsync(ct).ConfigureAwait(false);
        var radarDeHoje = await central.DoDiaAsync(hoje, ct).ConfigureAwait(false);
        return new ResumoDaGestao(hoje, agenda.Consultas, agenda.Ultimos30Dias, agenda.UltimoDia, agenda.FaltasDoMes,
            new ReceitaDoDia(agenda.ReceitaPrevistaHoje, agenda.SemPrecoHoje, radarDeHoje.DoDia.Recebido), agenda.Profissionais);
    }
}
