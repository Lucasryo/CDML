using CDML.Aplicacao.Analise.Radar;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v111 (dono, 03/12/2026: dois dias conferindo o RDO à mão, "a conta não bate"): o Radar do dia junta, numa leitura, o que o RDO e
/// as Entradas e saídas já sabem e aponta o que não fecha. Mora aqui para usar as MESMAS leituras do RDO (uma regra, um lugar):
/// o faturado é o de <see cref="PrevisaoDosHorariosAsync"/> e o recebido é o de <see cref="LeituraDasEntradasESaidas"/> mais as
/// entradas de fora do balcão. As regras, sem banco, moram em <see cref="RegrasDoRadar"/>. Só leitura; pede Financeiro.Ver.
/// </summary>
public sealed partial class CentralDeRelatorios : IRadarDoDia
{
    public async Task<RadarDoDia> DoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFinanceiro.Ver);
        if (dia > Hoje) dia = Hoje;
        var fechado = dia < Hoje;
        var inicioDoMes = new DateOnly(dia.Year, dia.Month, 1);
        var semanas = Enumerable.Range(1, LimiaresDoRadar.Semanas).Select(n => dia.AddDays(-7 * n)).ToList();
        var desde = semanas[^1] < inicioDoMes ? semanas[^1] : inicioDoMes;

        // 1. O que o RDO lê, uma vez, para o mês e as semanas de comparação (leituras em sequência).
        var previsoes = await PrevisaoDosHorariosAsync(new PedidoDeRelatorio(TipoDeRelatorio.Rdo, inicioDoMes, dia), ct).ConfigureAwait(false);
        var linhas = await LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, desde, dia, ct).ConfigureAwait(false);
        linhas.AddRange(await EntradasForaDoBalcaoAsync(desde, dia, ct).ConfigureAwait(false));
        var situacoes = await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), desde, dia).Select(a => new { a.Id, a.Data, a.Situacao }), ct).ConfigureAwait(false);
        var realizados = situacoes.Where(a => RegraDosAtendimentos.Atendido(a.Situacao)).Select(a => a.Id).ToHashSet();

        decimal RecebidoEm(DateOnly de, DateOnly ate) => LeituraDasEntradasESaidas.Totais(linhas.Where(l => l.Data >= de && l.Data <= ate).Select(l => l.Lancamento)).Entrou;
        NumerosDoRadar Numeros(DateOnly de, DateOnly ate) => new(
            situacoes.Count(a => a.Data >= de && a.Data <= ate && RegraDosAtendimentos.Atendido(a.Situacao)),
            previsoes.Where(x => x.Data >= de && x.Data <= ate && realizados.Contains(x.AgendamentoId)).Sum(x => x.Valor ?? 0m),
            RecebidoEm(de, ate));
        var doDia = Numeros(dia, dia);
        var doMes = Numeros(inicioDoMes, dia);

        // 2. O dia: os horários, as contas (do atendimento e do extra) e o que entrou por cada um.
        var agenda = await Dados.ListarAsync(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), dia, dia), ct).ConfigureAwait(false);
        var ids = agenda.Select(a => a.Id).ToList();
        var chaves = ids.SelectMany(id => new[] { ServicoDoBalcao.ChaveDoAtendimento(id), ServicoDoBalcao.ChaveDoExtra(id) }).ToList();
        var contas = chaves.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chaves.Contains(t.ChaveDeOrigem))
            .Select(t => new { Chave = t.ChaveDeOrigem!, Valor = t.Parcelas.Sum(x => x.Valor), Pago = t.Parcelas.Sum(x => x.ValorBaixado) }), ct).ConfigureAwait(false))
            .ToDictionary(t => t.Chave, t => Math.Max(0m, t.Valor - t.Pago), StringComparer.Ordinal);
        var recebimentos = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.EstornadoEm == null && (r.Data == dia || ids.Contains(r.AgendamentoId))), ct).ConfigureAwait(false);
        var recIds = recebimentos.Select(r => r.Id).ToList();
        var devolvido = recIds.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(d => recIds.Contains(d.RecebimentoId))
            .Select(d => new { d.RecebimentoId, d.Valor }), ct).ConfigureAwait(false)).GroupBy(d => d.RecebimentoId).ToDictionary(g => g.Key, g => g.Sum(d => d.Valor));
        decimal Liquido(RecebimentoNoBalcao r) => Math.Max(0m, r.Total - devolvido.GetValueOrDefault(r.Id));
        var nomes = await NomesDosPacientesAsync(agenda.Select(a => a.PacienteId).Concat(recebimentos.Select(r => r.PacienteId)), ct).ConfigureAwait(false);
        string Nome(Guid paciente) => nomes.GetValueOrDefault(paciente) ?? "Paciente";
        var pacotes = previsoes.Where(x => x.Modalidade == ModalidadePacote).Select(x => x.AgendamentoId).ToHashSet();

        // Não gera conta de propósito: a sessão de pacote e o retorno sem preço na tabela (o retorno gratuito da clínica).
        bool SemCobranca(Agendamento a) => pacotes.Contains(a.Id)
            || (a.Tipo == TipoDeAgendamento.Retorno && !contas.ContainsKey(ServicoDoBalcao.ChaveDoAtendimento(a.Id)) && !previsoes.Any(x => x.AgendamentoId == a.Id && x.Valor is > 0m));
        var horarios = agenda.Select(a => new HorarioNoRadar(a.Id, Nome(a.PacienteId), a.Situacao, a.ConvenioId is not null, SemCobranca(a),
            a.Guia == GuiaDoAtendimento.Pendente, contas.ContainsKey(ServicoDoBalcao.ChaveDoAtendimento(a.Id)),
            contas.GetValueOrDefault(ServicoDoBalcao.ChaveDoAtendimento(a.Id)), contas.GetValueOrDefault(ServicoDoBalcao.ChaveDoExtra(a.Id)),
            recebimentos.Where(r => r.AgendamentoId == a.Id).Sum(Liquido))).ToList();
        var doBalcao = recebimentos.Where(r => r.Data == dia).Select(r => new RecebimentoNoRadar(r.Id, r.PacienteId, r.AgendamentoId, Nome(r.PacienteId), Liquido(r), r.NumeroFormatado)).ToList();
        var doDiaLinhas = linhas.Where(l => l.Data == dia).Select(l => l.Lancamento).ToList();
        var estornos = doDiaLinhas.Where(l => l.Tipo == TipoDoLancamentoDoDia.Estorno && l.Valor > 0 && !l.DevolucaoDesfeita) // v118: desfeita não é achado
            .Select(l => new EstornoNoRadar(l.Descricao, l.Paciente, l.Valor, l.Motivo, l.LancadoPor)).ToList();
        var antes = semanas.Select(s => new DiaComparado(s, situacoes.Count(a => a.Data == s && RegraDosAtendimentos.Atendido(a.Situacao)),
            situacoes.Count(a => a.Data == s && RegraDosAtendimentos.Falta(a.Situacao)), RecebidoEm(s, s))).ToList();

        // 3. As regras, o resumo e a prova.
        var fatos = new FatosDoDia(dia, fechado, horarios, doBalcao, estornos, antes);
        var achados = RegrasDoRadar.Achar(fatos);
        var media = RegrasDoRadar.Media(antes);
        var quePagam = horarios.Where(h => RegraDosAtendimentos.Atendido(h.Situacao) && !h.Convenio && !h.SemCobranca).ToList();
        var entradas = doDiaLinhas.Where(l => l.Tipo == TipoDoLancamentoDoDia.Entrada).Sum(l => l.Valor);
        var estornado = doDiaLinhas.Where(l => l.Tipo == TipoDoLancamentoDoDia.Estorno).Sum(l => l.Valor);
        var porForma = doDiaLinhas.Where(l => l.Tipo != TipoDoLancamentoDoDia.Saida).GroupBy(l => l.Forma)
            .Sum(g => LeituraDasEntradasESaidas.Totais(g).Entrou);
        var prova = new ProvaDoRadar(quePagam.Count, quePagam.Count(h => h.TemConta || h.Recebido > 0m), entradas, estornado, doDia.Recebido, porForma);
        return new RadarDoDia(dia, fechado, doDia, doMes, media, ResumoDoRadar.Frases(dia, fechado, doDia, doMes, media, achados.Count), achados, prova);
    }
}
