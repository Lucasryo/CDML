using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// 8. RDO, o relatório diário de operações (dono, 26/11/2026: "ocupação, dinheiro por especialidade, médico, ticket médio,
/// recebimentos/faturados… retirado diariamente quanto mensalmente"). Definições do Chefe (CONTRATO.md do caixa simples):
/// <list type="bullet">
/// <item>Agendados = marcados no período menos os cancelados (falta e encaixe contam); os cancelados à parte. Ocupados = agendados.
/// Realizados = atendidos.</item>
/// <item>Ocupação = ocupados ÷ horários ofertados na grade (sem bloqueio nem feriado); o encaixe não soma na oferta e pode passar de 100%.</item>
/// <item>% falta = faltas ÷ agendados; % cancelamento = cancelados ÷ (agendados + cancelados).</item>
/// <item>Recebido = as entradas do balcão do período (atendimentos e pacotes, todas as formas) menos os estornos do período; saídas
/// não entram (<see cref="LeituraDasEntradasESaidas"/>, a mesma conta da tela "Entradas e saídas").</item>
/// <item>Faturado = o valor dos atendimentos realizados (<see cref="PrevisaoDosHorariosAsync"/>, a mesma regra da receita prevista).</item>
/// <item>Ticket médio = recebido ÷ realizados com valor maior que zero (sessão de pacote e convênio sem valor ficam fora); sem
/// divisor, "sem dado".</item>
/// </list>
/// </summary>
public sealed partial class CentralDeRelatorios
{
    public const string TituloDoRdo = "RDO · Relatório diário de operações";

    private sealed record HorarioDoRdo(Agendamento A, PrevisaoDoHorario? Previsao, string Modalidade)
    {
        public bool Cancelado => A.Situacao == SituacaoDoAgendamento.Cancelado;
        public bool Realizado => RegraDosAtendimentos.Atendido(A.Situacao);
        public decimal? Faturado => Realizado ? Previsao?.Valor : null;
        public bool NoDivisor => Realizado && Modalidade != ModalidadeSessaoDePacote && Previsao?.Valor is > 0m;
    }

    private const string ModalidadeSessaoDePacote = "Sessão de pacote";
    private static readonly string[] Modalidades = ["Consulta", "Retorno", "Exame", "Procedimento", ModalidadeSessaoDePacote];

    private async Task<Montado> RdoAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        // 1. A agenda do período (com os filtros), a previsão de valor dos horários e a oferta da grade.
        var q = RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), p.Inicio, p.Fim);
        if (p.ProfissionalId is { } prof) q = q.Where(a => a.ProfissionalId == prof);
        if (p.TipoDeAtendimentoId is { } tipo) q = q.Where(a => a.TipoDeAtendimentoId == tipo);
        q = p.Pagamento switch
        {
            PagamentoDoRelatorio.Particular => RegraDosAtendimentos.SoParticular(q),
            PagamentoDoRelatorio.Convenio => RegraDosAtendimentos.SoConvenio(q),
            _ => q,
        };
        var agenda = await Dados.ListarAsync(q, ct).ConfigureAwait(false);
        var previsoes = (await PrevisaoDosHorariosAsync(p, ct).ConfigureAwait(false)).ToDictionary(x => x.AgendamentoId);
        var horarios = agenda.Select(a =>
        {
            var prev = previsoes.GetValueOrDefault(a.Id);
            var modalidade = prev?.Modalidade == ModalidadePacote ? ModalidadeSessaoDePacote
                : a.Tipo switch { TipoDeAgendamento.Retorno => "Retorno", TipoDeAgendamento.Exame => "Exame", _ => "Consulta" };
            return new HorarioDoRdo(a, prev, modalidade);
        }).ToList();
        var ofertados = await OfertaDaGradeAsync(p, ct).ConfigureAwait(false);

        var profIds = horarios.Select(h => h.A.ProfissionalId).Concat(ofertados.Keys.Select(k => k.Profissional)).Distinct().ToList();
        var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => profIds.Contains(x.Id)).Select(x => new { x.Id, x.Nome, x.Especialidade }), ct)
            .ConfigureAwait(false)).ToDictionary(x => x.Id);
        string NomeDo(Guid id) => profs.TryGetValue(id, out var x) ? x.Nome : "Profissional";
        string EspecialidadeDo(Guid id) => profs.TryGetValue(id, out var x) && !string.IsNullOrWhiteSpace(x.Especialidade) ? x.Especialidade! : "Sem especialidade";

        // 2. O dinheiro: as entradas e saídas do balcão no período (a mesma leitura da tela "Entradas e saídas").
        var linhas = await LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, p.Inicio, p.Fim, ct).ConfigureAwait(false);
        var atendimentoIds = linhas.Where(l => l.AgendamentoId is not null).Select(l => l.AgendamentoId!.Value).Distinct().ToList();
        var dosAtendimentos = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => atendimentoIds.Contains(a.Id))
            .Select(a => new { a.Id, a.ProfissionalId, a.Data, a.Tipo, a.ConvenioId }), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        foreach (var id in dosAtendimentos.Values.Select(a => a.ProfissionalId).Where(i => !profs.ContainsKey(i)).Distinct().ToList())
        {
            if (await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == id).Select(x => new { x.Id, x.Nome, x.Especialidade }), ct).ConfigureAwait(false) is { } x)
            {
                profs[id] = x;
            }
        }

        static decimal Sinal(EntradaOuSaida l) => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno ? -l.Lancamento.Valor : l.Lancamento.Valor;
        var entradas = linhas.Where(l => l.Lancamento.Tipo is TipoDoLancamentoDoDia.Entrada or TipoDoLancamentoDoDia.Estorno).ToList();
        var (recebido, saiu) = LeituraDasEntradasESaidas.Totais(linhas.Select(l => l.Lancamento));
        decimal RecebidoDe(Func<EntradaOuSaida, bool> filtro) => entradas.Where(filtro).Sum(Sinal);
        bool DoProfissional(EntradaOuSaida l, Guid prof) => l.AgendamentoId is { } a && dosAtendimentos.TryGetValue(a, out var x) && x.ProfissionalId == prof;

        // 3. As contas do resumo.
        var naoCancelados = horarios.Where(h => !h.Cancelado).ToList();
        var agendados = naoCancelados.Count;
        var cancelados = horarios.Count(h => h.Cancelado);
        var faltas = naoCancelados.Count(h => RegraDosAtendimentos.Falta(h.A.Situacao));
        var realizados = horarios.Where(h => h.Realizado).ToList();
        var encaixes = naoCancelados.Count(h => h.A.Encaixe);
        var oferta = ofertados.Values.Sum();
        var faturado = realizados.Sum(h => h.Faturado ?? 0m);
        var aReceber = realizados.Sum(h => h.Previsao?.AReceber ?? 0m);
        var divisor = realizados.Count(h => h.NoDivisor);
        var espera = ContagemDaAgenda.De(agenda.Select(a => (a.Situacao, Espera(a.ChegouEm, a.AtendimentoIniciadoEm, a.ChamadoEm)))).EsperaMedia;
        var semValor = realizados.Count(h => h.Faturado is null);

        var numeros = new List<NumeroDoRelatorio>
        {
            new("Atendimentos realizados", realizados.Count, TipoDaColuna.Inteiro),
            new("Agendados", agendados, TipoDaColuna.Inteiro, "marcados menos cancelados"),
            new("Faltas", faltas, TipoDaColuna.Inteiro, Pct(faltas, agendados) is { } pf ? $"{pf.ToString("0.0", PtBr)}% dos agendados" : "sem agendado"),
            new("Cancelamentos", cancelados, TipoDaColuna.Inteiro, Pct(cancelados, agendados + cancelados) is { } pc ? $"{pc.ToString("0.0", PtBr)}% dos marcados" : null),
            new("Encaixes", encaixes, TipoDaColuna.Inteiro),
            new("Ocupação", Pct(agendados, oferta), TipoDaColuna.Percentual, oferta == 0 ? "sem horário ofertado na grade" : $"{agendados} de {Quantos(oferta, "horário ofertado", "horários ofertados")}"),
            new("Faturado", faturado, TipoDaColuna.Dinheiro, semValor > 0 ? $"{Quantos(semValor, "atendimento sem valor", "atendimentos sem valor")}" : "dos atendimentos realizados"),
            new("Recebido", recebido, TipoDaColuna.Dinheiro, "entradas do balcão menos estornos"),
            new("A receber", aReceber, TipoDaColuna.Dinheiro, "dos atendimentos realizados, inclui quem saiu sem pagar"),
            new("Ticket médio", divisor == 0 ? null : Math.Round(recebido / divisor, 2, MidpointRounding.AwayFromZero), TipoDaColuna.Dinheiro,
                divisor == 0 ? "sem atendimento com valor" : $"recebido ÷ {Quantos(divisor, "atendimento com valor", "atendimentos com valor")}"),
            new("Espera média", espera, TipoDaColuna.Minutos, "da chegada ao início do atendimento"),
        };

        var tabelas = new List<TabelaDoRelatorio>();

        // Tabela 1. Ocupação por profissional.
        var ocupacao = profIds.Select(id =>
        {
            var doProf = horarios.Where(h => h.A.ProfissionalId == id).ToList();
            var ag = doProf.Count(h => !h.Cancelado);
            var of = ofertados.Where(k => k.Key.Profissional == id).Sum(k => k.Value);
            var fa = doProf.Count(h => !h.Cancelado && RegraDosAtendimentos.Falta(h.A.Situacao));
            var ca = doProf.Count(h => h.Cancelado);
            return (Nome: NomeDo(id), Of: of, Ag: ag, Re: doProf.Count(h => h.Realizado), Fa: fa, Ca: ca);
        }).Where(x => x.Of + x.Ag + x.Ca > 0).OrderByDescending(x => x.Ag).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();
        tabelas.Add(new TabelaDoRelatorio("Ocupação por profissional",
            Colunas(("Profissional", TipoDaColuna.Texto), ("Ofertados", TipoDaColuna.Inteiro), ("Ocupados", TipoDaColuna.Inteiro), ("Realizados", TipoDaColuna.Inteiro),
                ("Ocupação", TipoDaColuna.Percentual), ("Faltas", TipoDaColuna.Inteiro), ("% falta", TipoDaColuna.Percentual), ("Cancelamentos", TipoDaColuna.Inteiro),
                ("% cancelamento", TipoDaColuna.Percentual)),
            ocupacao.Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.Of, x.Ag, x.Re, Pct(x.Ag, x.Of), x.Fa, Pct(x.Fa, x.Ag), x.Ca, Pct(x.Ca, x.Ag + x.Ca))).ToList(),
            Linha("Total", oferta, agendados, realizados.Count, Pct(agendados, oferta), faltas, Pct(faltas, agendados), cancelados, Pct(cancelados, agendados + cancelados)),
            "Nenhum horário ofertado nem marcado no período."));

        // Tabela 2. Produção por profissional.
        var producao = profIds.Select(id =>
        {
            var re = realizados.Where(h => h.A.ProfissionalId == id).ToList();
            var rec = RecebidoDe(l => DoProfissional(l, id));
            var div = re.Count(h => h.NoDivisor);
            return (Nome: NomeDo(id), At: re.Count, Fat: re.Sum(h => h.Faturado ?? 0m), Rec: rec, Ticket: div == 0 ? (decimal?)null : Math.Round(rec / div, 2, MidpointRounding.AwayFromZero));
        }).Where(x => x.At > 0 || x.Rec != 0).OrderByDescending(x => x.Fat).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();
        var semProfissional = RecebidoDe(l => l.AgendamentoId is null);
        var linhasProducao = producao.Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.At, x.Fat, x.Rec, x.Ticket, Pct(x.Fat, faturado))).ToList();
        if (semProfissional != 0) linhasProducao.Add(Linha("Venda de pacote (sem profissional)", null, null, semProfissional, null, null));
        tabelas.Add(new TabelaDoRelatorio("Produção por profissional",
            Colunas(("Profissional", TipoDaColuna.Texto), ("Atendimentos", TipoDaColuna.Inteiro), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro),
                ("Ticket médio", TipoDaColuna.Dinheiro), ("% do faturado", TipoDaColuna.Percentual)),
            linhasProducao, Linha("Total", realizados.Count, faturado, recebido, divisor == 0 ? null : Math.Round(recebido / divisor, 2, MidpointRounding.AwayFromZero), faturado == 0 ? null : 100m),
            "Nenhum atendimento realizado nem recebimento no período."));

        // Tabela 3. Por especialidade.
        var especialidades = realizados.Select(h => EspecialidadeDo(h.A.ProfissionalId))
            .Concat(entradas.Where(l => l.AgendamentoId is { } a && dosAtendimentos.ContainsKey(a)).Select(l => EspecialidadeDo(dosAtendimentos[l.AgendamentoId!.Value].ProfissionalId)))
            .Distinct().ToList();
        var porEspecialidade = especialidades.Select(e =>
        {
            var re = realizados.Where(h => EspecialidadeDo(h.A.ProfissionalId) == e).ToList();
            var rec = RecebidoDe(l => l.AgendamentoId is { } a && dosAtendimentos.TryGetValue(a, out var x) && EspecialidadeDo(x.ProfissionalId) == e);
            var div = re.Count(h => h.NoDivisor);
            return (Nome: e, At: re.Count, Fat: re.Sum(h => h.Faturado ?? 0m), Rec: rec, Ticket: div == 0 ? (decimal?)null : Math.Round(rec / div, 2, MidpointRounding.AwayFromZero));
        }).OrderByDescending(x => x.Fat).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();
        tabelas.Add(new TabelaDoRelatorio("Por especialidade",
            Colunas(("Especialidade", TipoDaColuna.Texto), ("Atendimentos", TipoDaColuna.Inteiro), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro), ("Ticket médio", TipoDaColuna.Dinheiro)),
            porEspecialidade.Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.At, x.Fat, x.Rec, x.Ticket)).ToList(),
            Linha("Total", porEspecialidade.Sum(x => x.At), porEspecialidade.Sum(x => x.Fat), porEspecialidade.Sum(x => x.Rec), null), "Nenhum atendimento realizado no período."));

        // Tabela 4. Por modalidade. Procedimento: a agenda não separa procedimento de exame (sem dado).
        string ModalidadeDoRecebimento(EntradaOuSaida l)
        {
            if (l.AgendamentoId is not { } a || !dosAtendimentos.TryGetValue(a, out var x)) return "Venda de pacote";
            return x.Tipo switch { TipoDeAgendamento.Retorno => "Retorno", TipoDeAgendamento.Exame => "Exame", _ => "Consulta" };
        }

        var porModalidade = Modalidades.Select(m => m == "Procedimento"
                ? Linha(m, null, null, null)
                : Linha(m, realizados.Count(h => h.Modalidade == m), realizados.Where(h => h.Modalidade == m).Sum(h => h.Faturado ?? 0m),
                    m == ModalidadeSessaoDePacote ? null : RecebidoDe(l => ModalidadeDoRecebimento(l) == m)))
            .Select(l => (IReadOnlyList<object?>)l).ToList();
        if (RecebidoDe(l => l.AgendamentoId is null) is var venda && venda != 0) porModalidade.Add(Linha("Venda de pacote", null, null, venda));
        tabelas.Add(new TabelaDoRelatorio("Por modalidade",
            Colunas(("Modalidade", TipoDaColuna.Texto), ("Atendimentos", TipoDaColuna.Inteiro), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro)),
            porModalidade, Linha("Total", realizados.Count, faturado, recebido)));

        // Tabelas 5 e 6. Recebimentos por forma e por quem lançou (o estorno abate de quem tinha lançado a entrada).
        tabelas.Add(new TabelaDoRelatorio("Recebimentos por forma", Colunas(("Forma", TipoDaColuna.Texto), ("Recebido", TipoDaColuna.Dinheiro)),
            new[] { FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito }
                .Select(f => (IReadOnlyList<object?>)Linha(NomeDaForma(f), RecebidoDe(l => l.Lancamento.Forma == f))).ToList(),
            Linha("Total", recebido)));
        var porQuem = entradas.GroupBy(l => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno ? l.LancadaOriginalmentePor ?? l.Lancamento.LancadoPor : l.Lancamento.LancadoPor)
            .Select(g => (Nome: g.Key, Qt: g.Where(l => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Entrada).Select(l => l.Lancamento.Id).Distinct().Count(), Rec: g.Sum(Sinal)))
            .OrderByDescending(x => x.Rec).ThenBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList();
        tabelas.Add(new TabelaDoRelatorio("Recebimentos por quem lançou", Colunas(("Quem lançou", TipoDaColuna.Texto), ("Quantidade", TipoDaColuna.Inteiro), ("Recebido", TipoDaColuna.Dinheiro)),
            porQuem.Select(x => (IReadOnlyList<object?>)Linha(x.Nome, x.Qt, x.Rec)).ToList(), Linha("Total", porQuem.Sum(x => x.Qt), recebido), "Nenhum recebimento no período."));

        // Tabela 7. Faturado × recebido.
        var pagoDosRealizados = realizados.Sum(h => h.Previsao?.Pago ?? 0m);
        var deDiasAnteriores = RecebidoDe(l => l.AgendamentoId is { } a && dosAtendimentos.TryGetValue(a, out var x) && x.Data < p.Inicio);
        tabelas.Add(new TabelaDoRelatorio("Faturado × recebido", Colunas(("Item", TipoDaColuna.Texto), ("Valor", TipoDaColuna.Dinheiro)),
        [
            Linha("Faturado no período", faturado),
            Linha("Recebido dos atendimentos do período", pagoDosRealizados),
            Linha("A receber (inclui saiu sem pagar)", aReceber),
            Linha("Recebido de atendimentos de dias anteriores", deDiasAnteriores),
            Linha("Entrou no período (total)", recebido),
        ]));

        // Tabela 8. Particular × convênio. O convênio recebe pelo retorno da guia (fora do balcão).
        var guiasPagas = await Dados.SomarAsync(Dados.Ler<Guia>().Where(g => g.Situacao != SituacaoDaGuia.Cancelada && g.RetornoEm != null && g.RetornoEm >= p.Inicio && g.RetornoEm <= p.Fim
            && g.ValorPago != null && (p.ProfissionalId == null || g.ProfissionalId == p.ProfissionalId)).Select(g => g.ValorPago!.Value), ct).ConfigureAwait(false);
        var part = realizados.Where(h => h.A.ConvenioId is null).ToList();
        var conv = realizados.Where(h => h.A.ConvenioId is not null).ToList();
        var recebidoParticular = RecebidoDe(l => l.AgendamentoId is not { } a || !dosAtendimentos.TryGetValue(a, out var x) || x.ConvenioId is null);
        tabelas.Add(new TabelaDoRelatorio("Particular × convênio",
            Colunas(("Pagamento", TipoDaColuna.Texto), ("Atendimentos", TipoDaColuna.Inteiro), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro)),
            [
                Linha("Particular", part.Count, part.Sum(h => h.Faturado ?? 0m), recebidoParticular),
                Linha("Convênio", conv.Count, conv.Sum(h => h.Faturado ?? 0m), guiasPagas + (recebido - recebidoParticular)),
            ],
            Linha("Total", realizados.Count, faturado, recebido + guiasPagas)));

        // Tabela 9. Pacientes e pacotes.
        var atendidos = realizados.Select(h => h.A.PacienteId).Distinct().ToList();
        var jaVieram = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Atendido && a.Data < p.Inicio && atendidos.Contains(a.PacienteId))
            .Select(a => a.PacienteId).Distinct(), ct).ConfigureAwait(false)).Count;
        var vendidos = await Dados.ContarAsync(Dados.Ler<PacoteDoPaciente>().Where(x => x.CanceladoEm == null && x.VendidoNoDia >= p.Inicio && x.VendidoNoDia <= p.Fim), ct).ConfigureAwait(false);
        var usadas = await Dados.ContarAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.DevolvidoEm == null && c.Dia >= p.Inicio && c.Dia <= p.Fim), ct).ConfigureAwait(false);
        var sessoesVendidas = await Dados.SomarAsync(Dados.Ler<PacoteDoPaciente>().Where(x => x.CanceladoEm == null && x.VendidoNoDia <= p.Fim).Select(x => (decimal)x.Sessoes), ct)
            .ConfigureAwait(false);
        var sessoesUsadas = await Dados.ContarAsync(
            from c in Dados.Ler<ConsumoDePacote>()
            join x in Dados.Ler<PacoteDoPaciente>() on c.PacoteId equals x.Id
            where c.DevolvidoEm == null && c.Dia <= p.Fim && x.CanceladoEm == null && x.VendidoNoDia <= p.Fim
            select c.Id, ct).ConfigureAwait(false);
        tabelas.Add(new TabelaDoRelatorio("Pacientes e pacotes", Colunas(("Item", TipoDaColuna.Texto), ("Quantidade", TipoDaColuna.Inteiro)),
        [
            Linha("Pacientes novos", atendidos.Count - jaVieram),
            Linha("Pacientes de retorno", jaVieram),
            Linha("Pacotes vendidos", vendidos),
            Linha("Sessões de pacote usadas", usadas),
            Linha("Saldo de sessões (fim do período)", (int)sessoesVendidas - sessoesUsadas),
        ]));

        // Tabela 10. Saídas e estornos.
        var umDia = p.Inicio == p.Fim;
        var saidas = linhas.Where(l => l.Lancamento.Tipo is TipoDoLancamentoDoDia.Saida or TipoDoLancamentoDoDia.Estorno && l.Lancamento.Situacao != SituacaoDoLancamento.Estornado)
            .OrderBy(l => l.Lancamento.Em).ToList();
        tabelas.Add(new TabelaDoRelatorio("Saídas e estornos",
            Colunas(("Hora", TipoDaColuna.Texto), ("Tipo", TipoDaColuna.Texto), ("Descrição", TipoDaColuna.Texto), ("Motivo", TipoDaColuna.Texto), ("Quem lançou", TipoDaColuna.Texto),
                ("Valor", TipoDaColuna.Dinheiro)),
            saidas.Select(l => (IReadOnlyList<object?>)Linha(Hora(l.Lancamento.Em, umDia), l.Lancamento.Tipo == TipoDoLancamentoDoDia.Saida ? "Saída" : "Estorno",
                l.Lancamento.Descricao, l.Lancamento.Motivo, l.Lancamento.LancadoPor, l.Lancamento.Valor)).ToList(),
            Linha("Total", null, null, null, null, saidas.Sum(l => l.Lancamento.Valor)), "Nenhuma saída nem estorno no período."));

        // Tabela 11. Por dia (só no período de mais de um dia).
        if (!umDia)
        {
            var porDia = Dias(p.Inicio, p.Fim).Select(d =>
            {
                var doDia = horarios.Where(h => h.A.Data == d).ToList();
                var ag = doDia.Count(h => !h.Cancelado);
                var of = ofertados.Where(k => k.Key.Dia == d).Sum(k => k.Value);
                var (e, _) = LeituraDasEntradasESaidas.Totais(linhas.Where(l => l.Data == d).Select(l => l.Lancamento));
                return (IReadOnlyList<object?>)Linha(d, doDia.Count(h => h.Realizado), Pct(ag, of), doDia.Where(h => h.Realizado).Sum(h => h.Faturado ?? 0m), e);
            }).ToList();
            tabelas.Add(new TabelaDoRelatorio("Por dia",
                Colunas(("Dia", TipoDaColuna.Data), ("Atendimentos", TipoDaColuna.Inteiro), ("Ocupação", TipoDaColuna.Percentual), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro)),
                porDia, Linha("Total", realizados.Count, Pct(agendados, oferta), faturado, recebido)));
        }

        var avisos = new List<string>
        {
            "Ticket médio: recebido ÷ atendimentos realizados com valor (sessão de pacote e convênio sem valor ficam fora).",
            "Faturado: o valor dos atendimentos realizados. No particular, a conta do atendimento (tabela ou ajuste); sessão de pacote, o preço do pacote ÷ sessões; no convênio, o valor da guia ou, sem guia, o preço do convênio.",
            "Ocupação: horários ocupados ÷ horários ofertados na grade (sem bloqueio nem feriado). O encaixe conta como ocupado e não aumenta a oferta; pode passar de 100%.",
            "Recebido: as entradas do balcão (atendimentos e pacotes, todas as formas) pela data do recebimento, menos os estornos do período; as saídas não entram.",
            "Procedimento: a agenda não separa procedimento de exame; os dois estão em Exame.",
        };
        if (guiasPagas > 0) avisos.Add("Convênio: o recebido da tabela Particular × convênio inclui o retorno das guias no período, que não passa pelo balcão (fora do Recebido do resumo).");
        if (p.ProfissionalId is not null) avisos.Add("O profissional filtra a agenda; o dinheiro do balcão (recebido, formas, quem lançou, saídas) é o da clínica inteira.");
        if (saiu > 0) avisos.Add($"Saídas do balcão no período: {Dinheiro(saiu)} (não abatem o recebido).");

        return new Montado(numeros, tabelas, avisos);
    }

    /// <summary>Os horários ofertados na grade, por profissional e dia: a grade do dia sem os bloqueados; feriado não oferta.</summary>
    private async Task<Dictionary<(Guid Profissional, DateOnly Dia), int>> OfertaDaGradeAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var agendas = await Dados.ListarAsync(p.ProfissionalId is { } prof ? Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == prof) : Dados.Ler<AgendaDoProfissional>(), ct)
            .ConfigureAwait(false);
        var bloqueios = await Dados.ListarAsync(Dados.Ler<BloqueioDaAgenda>().Where(b => b.Ativo && b.De <= p.Fim && b.Ate >= p.Inicio), ct).ConfigureAwait(false);
        var feriados = calendario is null
            ? []
            : Enumerable.Range(p.Inicio.Year, p.Fim.Year - p.Inicio.Year + 1).SelectMany(calendario.FeriadosDoAno).Select(f => f.Data).ToHashSet();
        var oferta = new Dictionary<(Guid, DateOnly), int>();
        foreach (var d in Dias(p.Inicio, p.Fim).Where(d => !feriados.Contains(d)))
        {
            foreach (var ag in agendas)
            {
                var n = ag.Horarios(d).Count(h => !bloqueios.Any(b => b.Cobre(ag.Id, d, h.Inicio, h.Fim)));
                if (n > 0) oferta[(ag.Id, d)] = n;
            }
        }

        return oferta;
    }

    private static decimal? Pct(decimal parte, decimal todo) => todo == 0 ? null : Math.Round(parte * 100m / todo, 1, MidpointRounding.AwayFromZero);

    private static string Hora(DateTimeOffset em, bool umDia)
    {
        var local = TimeZoneInfo.ConvertTime(em, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        return umDia ? local.ToString("HH:mm", PtBr) : local.ToString("dd/MM HH:mm", PtBr);
    }

    private static int? Espera(DateTimeOffset? chegou, DateTimeOffset? iniciado, DateTimeOffset? chamado) =>
        chegou is { } c && (iniciado ?? chamado) is { } i && i >= c ? (int)Math.Floor((i - c).TotalMinutes) : null;
}
