using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>Como um horário marcado entra na receita prevista: o valor (nulo = sem preço), o já pago e se é sessão de pacote.</summary>
/// <param name="Modalidade">"Particular", "Pacote" ou o nome do convênio.</param>
/// <param name="Atendimento">v95: o tipo de atendimento do horário ("Consulta de cardiologia", "USG mama"); sem tipo, o rótulo da natureza.</param>
public sealed record PrevisaoDoHorario(Guid AgendamentoId, DateOnly Data, Guid ProfissionalId, string Atendimento, string Modalidade, decimal? Valor, decimal Pago)
{
    /// <summary>v114: o nome da assistência ou do cartão, no particular pela tabela de um convênio sem ANS; nulo nos outros.</summary>
    public string? Assistencia { get; init; }

    public decimal AReceber => Math.Max(0m, (Valor ?? 0m) - Pago);
}

/// <summary>
/// 7. Receita prevista da agenda (dono, 25/11/2026; leitura do Chefe): os horários marcados no período (não cancelados nem faltas)
/// × o preço. A regra, num lugar só (<see cref="PrevisaoDosHorariosAsync"/>):
/// <list type="bullet">
/// <item>Particular coberto por pacote: a sessão vale o preço do pacote ÷ sessões e conta como já paga (a venda é do pacote).</item>
/// <item>Particular com a conta do atendimento (lançada na marcação): o valor e o já pago são os dela (pago ao marcar, desconto).</item>
/// <item>Particular sem conta: o preço da tabela do particular, o mais específico (<see cref="ContaDoAgendamento.PrecoDoAgendamentoAsync"/>).</item>
/// <item>Convênio: o valor da guia, se já existe; senão o preço do convênio vigente no dia para o procedimento (o do agendamento ou o
/// da consulta da agenda do profissional, o mesmo que a guia usaria).</item>
/// </list>
/// Sem preço: o horário conta, mas o valor fica de fora, com aviso (nunca um número inventado).
/// </summary>
public sealed partial class CentralDeRelatorios
{
    private static readonly SituacaoDoAgendamento[] SituacoesPrevistas =
        [SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.EmAtendimento, SituacaoDoAgendamento.Atendido];

    private async Task<Montado> ReceitaPrevistaAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var horarios = await PrevisaoDosHorariosAsync(p, ct).ConfigureAwait(false);
        var nomes = await NomesDosProfissionaisAsync(horarios.Select(h => h.ProfissionalId), ct).ConfigureAwait(false);
        var semPreco = horarios.Count(h => h.Valor is null);
        var previsto = horarios.Sum(h => h.Valor ?? 0m);
        var pago = horarios.Sum(h => h.Pago);
        var numeros = new List<NumeroDoRelatorio>
        {
            new("Receita prevista", previsto, TipoDaColuna.Dinheiro, $"{Plural(horarios.Count, "horário marcado", "horários marcados")}" + (semPreco > 0 ? $"; {semPreco} sem preço" : string.Empty)),
            new("Já pago", pago, TipoDaColuna.Dinheiro, "pago ao marcar e sessões de pacote"),
            new("A receber", previsto - pago, TipoDaColuna.Dinheiro, "no balcão e dos convênios"),
            new("Do particular", horarios.Where(h => h.Modalidade is ModalidadeParticular or ModalidadePacote).Sum(h => h.Valor ?? 0m), TipoDaColuna.Dinheiro, "com os pacotes"),
        };

        var colunas = new[] { ("Horários", TipoDaColuna.Inteiro), ("Previsto", TipoDaColuna.Dinheiro), ("Já pago", TipoDaColuna.Dinheiro), ("A receber", TipoDaColuna.Dinheiro),
            ("Sem preço", TipoDaColuna.Inteiro) };
        List<IReadOnlyList<object?>> Agrupar(Func<PrevisaoDoHorario, string> chave) => horarios.GroupBy(chave)
            .Select(g => (Nome: g.Key, Previsto: g.Sum(h => h.Valor ?? 0m), Itens: g.ToList()))
            .OrderByDescending(x => x.Previsto).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true))
            .Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.Itens.Count, x.Previsto, x.Itens.Sum(h => h.Pago), x.Itens.Sum(h => h.AReceber), x.Itens.Count(h => h.Valor is null)))
            .ToList();
        var total = Linha("Total", horarios.Count, previsto, pago, previsto - pago, semPreco);
        const string Vazio = "Nenhum horário marcado no período.";
        var tabelas = new List<TabelaDoRelatorio>
        {
            new("Por profissional", Colunas([("Profissional", TipoDaColuna.Texto), .. colunas]), Agrupar(h => nomes.GetValueOrDefault(h.ProfissionalId, "Profissional")), total, Vazio),
            new("Por tipo de atendimento", Colunas([("Tipo de atendimento", TipoDaColuna.Texto), .. colunas]), Agrupar(h => h.Atendimento), total, Vazio),
            new("Por quem paga", Colunas([("Quem paga", TipoDaColuna.Texto), .. colunas]), Agrupar(h => h.Modalidade == ModalidadeParticular ? h.Assistencia ?? h.Modalidade : h.Modalidade), total, Vazio),
        };

        var dias = Dias(p.Inicio, p.Fim);
        var grafico = dias.Count is > 1 and <= 31
            ? new GraficoDoRelatorio("Já pago e a receber por dia; os números por profissional estão na tabela.", dias.Select(d => d.Day.ToString(PtBr)).ToList(), ["Já pago", "A receber"],
                dias.Select(d => (IReadOnlyList<decimal?>)[horarios.Where(h => h.Data == d).Sum(h => h.Pago), horarios.Where(h => h.Data == d).Sum(h => h.AReceber)]).ToList())
            : null;

        var avisos = new List<string>();
        if (semPreco > 0)
        {
            avisos.Add($"{Plural(semPreco, "horário sem preço", "horários sem preço")} na tabela do particular ou do convênio: entram na contagem de horários, mas não no valor. Cadastre o preço para entrarem no valor.");
        }

        if (horarios.Any(h => h.Modalidade == ModalidadePacote))
        {
            avisos.Add("Sessão de pacote: vale o preço do pacote dividido pelas sessões e conta como já paga (o dinheiro entra na venda do pacote).");
        }

        if (horarios.Any(h => h.Modalidade is not (ModalidadeParticular or ModalidadePacote)))
        {
            avisos.Add("Convênio: o valor da tabela do convênio (ou da guia já criada); glosa e atraso do pagamento não estão previstos.");
        }

        return new Montado(numeros, tabelas, avisos, grafico);
    }

    public const string ModalidadeParticular = "Particular";
    public const string ModalidadePacote = "Pacote";

    /// <summary>A previsão de cada horário marcado no período, com os filtros do pedido (profissional, procedimento, pagamento).</summary>
    /// <param name="situacoes">
    /// v115: as situações lidas; sem elas, as da receita prevista (<see cref="SituacoesPrevistas"/>). O resumo da gestão pede só as
    /// faltas, numa leitura à parte, para o preço da falta ser o mesmo de quando o horário estava marcado sem mudar a receita prevista.
    /// </param>
    internal async Task<IReadOnlyList<PrevisaoDoHorario>> PrevisaoDosHorariosAsync(PedidoDeRelatorio p, CancellationToken ct, IReadOnlyCollection<SituacaoDoAgendamento>? situacoes = null)
    {
        var lidas = (situacoes ?? SituacoesPrevistas).ToArray();
        var q = RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim).Where(a => lidas.Contains(a.Situacao));
        if (p.ProfissionalId is { } prof) q = q.Where(a => a.ProfissionalId == prof);
        if (p.TipoDeAtendimentoId is { } tipo) q = q.Where(a => a.TipoDeAtendimentoId == tipo);
        q = p.Pagamento switch
        {
            PagamentoDoRelatorio.Particular => RegraDosAtendimentos.SoParticular(q),
            PagamentoDoRelatorio.Convenio => RegraDosAtendimentos.SoConvenio(q),
            PagamentoDoRelatorio.Assistencia => RegraDosAtendimentos.SoAssistencia(q),
            _ => q,
        };
        var agenda = await Dados.ListarAsync(q.OrderBy(a => a.Data).ThenBy(a => a.Inicio), ct).ConfigureAwait(false);
        return await PrevisaoDosHorarios.DaAgendaAsync(Dados, Hoje, agenda, ct).ConfigureAwait(false);
    }

    private static string Plural(int n, string um, string varios) => $"{n.ToString(PtBr)} {(n == 1 ? um : varios)}";
}
