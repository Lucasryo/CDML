using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Analise.Resumo;

/// <summary>
/// O resumo do dia da gestão (v115, "Resumo do dia" no Início). Não calcula nada que outra tela já calcula: junta, em sequência (nunca
/// em paralelo no mesmo contexto), a agenda e o RDO (<see cref="CentralDeRelatorios"/>), o Radar de hoje e do último dia de atendimento,
/// o painel do Início (<see cref="IConsultasDoFinanceiro.ObterPainelAsync"/>), a fila de Glosas e o resumo dos Repasses. Assim o
/// "Vencido" daqui é o "Vencido" do painel, o "Recebido" é o do RDO, e a receita prevista é a do relatório.
/// Pede Financeiro.Ver (a agenda o exige primeiro); as glosas só entram para quem tem Faturamento.Ver.
/// </summary>
public sealed class ServicoDoResumoDaGestao(
    CentralDeRelatorios central,
    IConsultasDoFinanceiro financeiro,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IConsultasDoFaturamento? faturamento = null,
    IServicoDeRepasses? repasses = null,
    IServicoDeRecursos? recursos = null) : IResumoDaGestao
{
    public async Task<ResumoDaGestao> DeHojeAsync(CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        var agenda = await central.AgendaDaGestaoAsync(ct).ConfigureAwait(false);
        var radarDeHoje = await central.DoDiaAsync(hoje, ct).ConfigureAwait(false);
        var radares = new List<RadarDoDia> { radarDeHoje };
        if (agenda.UltimoDia is { } ultimo) radares.Add(await central.DoDiaAsync(ultimo.Dia, ct).ConfigureAwait(false));

        var painel = await financeiro.ObterPainelAsync(ct).ConfigureAwait(false);
        var glosas = faturamento is not null && usuario.Pode(PermissoesDoFaturamento.Ver) ? await faturamento.ListarGlosasAsync(ct).ConfigureAwait(false) : null;
        var anterior = hoje.AddMonths(-1);
        var deRepasse = repasses is null ? null : await repasses.ResumirAsync(anterior.Year, anterior.Month, ct).ConfigureAwait(false);
        var radarLigado = await RecursoNoMotor.LigadoAsync(recursos, RecursosDoFinanceiro.RadarDoDia, ct).ConfigureAwait(false);

        var (atencao, deFora) = RegrasDoResumo.Atencao(hoje, glosas, radares, radarLigado);
        return new ResumoDaGestao(hoje, agenda.Consultas, agenda.Ultimos30Dias, agenda.UltimoDia, agenda.FaltasDoMes,
            new ReceitaDoDia(agenda.ReceitaPrevistaHoje, agenda.SemPrecoHoje, radarDeHoje.DoDia.Recebido),
            new ContasDoDia(painel.AReceberHoje.Valor, painel.AReceberHoje.Quantidade, painel.AReceberVencido.Valor, painel.AReceberVencido.Quantidade,
                painel.AReceberVencido.MaisAntigo, painel.APagarHoje.Valor, painel.APagarHoje.Quantidade),
            glosas is null ? null : RegrasDoResumo.GlosasComPrazo(glosas.Itens),
            deRepasse is null ? null : new RepassesAFechar(deRepasse.Ano, deRepasse.Mes, deRepasse.AFechar, deRepasse.ProfissionaisAFechar),
            agenda.Profissionais, atencao, deFora);
    }
}
