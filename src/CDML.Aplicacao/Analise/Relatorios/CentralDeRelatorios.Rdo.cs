using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// 8. RDO, o relatório diário de operações (dono, 26/11/2026). Os DADOS seguem o modelo que o dono usa no hotel, traduzido para a
/// clínica: cada número em duas colunas, <b>Dia</b> (o dia escolhido; num período, hoje se cai nele, senão o último dia) e
/// <b>Acumulado</b> (do dia 1º do mês, ou do início do período, até o Dia), com o % quando é valor; 11 blocos (CONTRATO.md do caixa simples). Definições do Chefe:
/// <list type="bullet">
/// <item>Agendados = marcados menos cancelados (falta e encaixe contam). Ocupados = agendados. Realizados = atendidos.</item>
/// <item>Ocupação = ocupados ÷ horários ofertados na grade (sem bloqueio nem feriado); o encaixe não soma na oferta; pode passar de 100%.
/// Sem filtro, a oferta é o horário da clínica de todo profissional ativo; com um profissional, só nos dias em que há alguém marcado
/// com o profissional (<see cref="OfertaDaGradeAsync"/>).</item>
/// <item>Com filtro (profissional, tipo ou pagamento), o dinheiro é só o ligado aos atendimentos do filtro; o que não tem
/// atendimento (venda de pacote, outras entradas e saídas) fica à parte, na tabela "Fora do filtro".</item>
/// <item>% falta = faltas ÷ agendados; % cancelamento = cancelados ÷ (agendados + cancelados).</item>
/// <item>Recebido = TODA entrada do período (decisão do Chefe, 26/11/2026): as do balcão (<see cref="LeituraDasEntradasESaidas"/>, a
/// conta da tela Entradas e saídas e do Início) mais as que entram por Contas a receber, convênio ou outra receita
/// (<see cref="BaseDeLeitura.EntrouNoPeriodo"/>), menos os estornos do período; saídas e transferências não entram.</item>
/// <item>Faturado = o valor dos atendimentos realizados (<see cref="PrevisaoDosHorariosAsync"/>, a regra da receita prevista).</item>
/// <item>Ticket médio = faturado ÷ realizados com valor maior que zero (a "diária média" do hotel; Chefe, 26/11/2026): o faturado é o
/// desses mesmos atendimentos; sessão de pacote e convênio sem valor ficam fora.</item>
/// <item>Receita por horário ofertado = faturado ÷ horários ofertados (o "RevPAR" do hotel).</item>
/// </list>
/// Os números de topo são os do período pedido (Inicio a Fim); as tabelas trazem Dia e Acumulado.
/// </summary>
public sealed partial class CentralDeRelatorios
{
    public const string TituloDoRdo = "RDO · Relatório diário de operações";

    private const string ModalidadeSessaoDePacote = "Sessão de pacote";
    private static readonly string[] Modalidades = ["Consulta", "Retorno", "Exame", "Procedimento", ModalidadeSessaoDePacote];
    private static readonly FormaNoBalcao[] FormasDoRdo = [FormaNoBalcao.Dinheiro, FormaNoBalcao.Pix, FormaNoBalcao.CartaoDeDebito, FormaNoBalcao.CartaoDeCredito];

    private sealed record HorarioDoRdo(Agendamento A, PrevisaoDoHorario? Previsao, string Modalidade, string Segmento, bool PrimeiraVez, string Origem)
    {
        public bool Cancelado => A.Situacao == SituacaoDoAgendamento.Cancelado;
        public bool Realizado => RegraDosAtendimentos.Atendido(A.Situacao);
        public decimal? Faturado => Realizado ? Previsao?.Valor : null;
        public bool NoDivisor => Realizado && Modalidade != ModalidadeSessaoDePacote && Previsao?.Valor is > 0m;
    }

    private sealed record AtendimentoDoRecebimento(Guid ProfissionalId, DateOnly Data, TipoDeAgendamento Tipo, Guid? ConvenioId);

    /// <summary>Um recorte do período (o dia ou o acumulado): os horários, as linhas do balcão e a oferta da grade.</summary>
    private sealed class Corte(DateOnly de, DateOnly ate, List<HorarioDoRdo> horarios, List<EntradaOuSaida> linhas, int ofertados, int bloqueados,
        int ocupadosNaGrade, IReadOnlyDictionary<Guid, AtendimentoDoRecebimento> atendimentos, decimal? entrouNoCaixa = null)
    {
        public DateOnly De => de;
        public DateOnly Ate => ate;
        public List<HorarioDoRdo> Horarios => horarios;
        public List<EntradaOuSaida> Linhas => linhas;
        public int Ofertados => ofertados;
        public int Bloqueados => bloqueados;

        /// <summary>Os horários da grade ofertada que têm um marcado (falta ocupa); por profissional e dia, nunca mais que a oferta.</summary>
        public int OcupadosNaGrade => ocupadosNaGrade;

        /// <summary>Ofertados = ocupados na grade + vagos (regra do Chefe, 26/11/2026): a conta da frequência fecha.</summary>
        public int Vagos => Ofertados - OcupadosNaGrade;

        /// <summary>Os marcados que não cabem num horário ofertado da grade: encaixes, sem horário e o que passa da oferta do dia.</summary>
        public int ForaDaGrade => Agendados - OcupadosNaGrade;
        public List<HorarioDoRdo> NaoCancelados { get; } = horarios.Where(h => !h.Cancelado).ToList();
        public List<HorarioDoRdo> Realizados { get; } = horarios.Where(h => h.Realizado).ToList();
        public List<EntradaOuSaida> Entradas { get; } = linhas.Where(l => l.Lancamento.Tipo is TipoDoLancamentoDoDia.Entrada or TipoDoLancamentoDoDia.Estorno).ToList();
        public int Agendados => NaoCancelados.Count;
        public int Cancelados => Horarios.Count(h => h.Cancelado);
        public int Faltas => NaoCancelados.Count(h => RegraDosAtendimentos.Falta(h.A.Situacao));
        public decimal Faturado => Realizados.Sum(h => h.Faturado ?? 0m);
        public decimal AReceber => Realizados.Sum(h => h.Previsao?.AReceber ?? 0m);
        /// <summary>
        /// v122 (A3/A30): sem filtro, o Recebido é a regra única do "Entrou" (<see cref="BaseDeLeitura.EntrouNoPeriodo"/>), a mesma dos
        /// Indicadores, do Início e da Gestão; as Metas leem este número. Com filtro, é o dinheiro dos atendimentos do filtro (as linhas).
        /// </summary>
        public decimal Recebido => entrouNoCaixa ?? RecebidoNasLinhas;

        /// <summary>O balcão mais o fora do balcão, linha a linha (a soma das formas na tabela "Recebimentos por forma").</summary>
        public decimal RecebidoNasLinhas => LeituraDasEntradasESaidas.Totais(Linhas.Select(l => l.Lancamento)).Entrou;

        /// <summary>O que o caixa registrou e as linhas não explicam (ajuste de forma, devolução, lançamento sem par): fica à vista, nunca some.</summary>
        public decimal DiferencaDoCaixa => Recebido - RecebidoNasLinhas;
        public decimal Saiu => LeituraDasEntradasESaidas.Totais(Linhas.Select(l => l.Lancamento)).Saiu;
        public int Divisor => Realizados.Count(h => h.NoDivisor);

        /// <summary>O faturado que entra no ticket (sem a sessão de pacote nem o atendimento sem valor): o numerador que a tela mostra.</summary>
        public decimal FaturadoDoTicket => Realizados.Where(h => h.NoDivisor).Sum(h => h.Faturado ?? 0m);
        public decimal? Ticket => TicketDe(Realizados);
        public decimal? Ocupacao => Pct(Agendados, Ofertados);
        public decimal? ReceitaPorHorario => Ofertados == 0 ? null : Math.Round(Faturado / Ofertados, 2, MidpointRounding.AwayFromZero);

        public decimal RecebidoDe(Func<EntradaOuSaida, bool> filtro) => Entradas.Where(filtro).Sum(Sinal);

        public AtendimentoDoRecebimento? Atendimento(EntradaOuSaida l) => l.AgendamentoId is { } a && atendimentos.TryGetValue(a, out var x) ? x : null;
    }

    /// <summary>
    /// F1 (teste de uso do Master, 01/12/2026): "Ticket médio R$ 120 = faturado ÷ 1" não fechava com o faturado de R$ 216 (a sessão de
    /// pacote entra no faturado e fica fora do ticket). O texto mostra o numerador de verdade e diz o que ficou fora.
    /// </summary>
    private static string TextoDoTicket(Corte c)
    {
        var divisor = Quantos(c.Divisor, "atendimento com valor", "atendimentos com valor");
        if (c.FaturadoDoTicket == c.Faturado) return $"faturado ÷ {divisor}";
        return $"{Dinheiro(c.FaturadoDoTicket)} ÷ {divisor} (sessão de pacote e atendimento sem valor ficam fora)";
    }

    /// <summary>Ticket médio (Chefe, 26/11/2026): o faturado dos realizados com valor maior que zero ÷ quantos são; sem nenhum, sem dado.</summary>
    private static decimal? TicketDe(IEnumerable<HorarioDoRdo> realizados)
    {
        // v122: a regra mora em RegrasDaGestao.Ticket (o ranking da gestão usa a mesma).
        return CDML.Aplicacao.Analise.Gestao.RegrasDaGestao.Ticket(realizados.Where(h => h.Realizado).Select(h => (h.Faturado, h.Modalidade == ModalidadeSessaoDePacote)));
    }

    /// <summary>A linha que fecha a tabela de formas com o Recebido quando o caixa e as linhas do balcão não batem (v122, A3/A30).</summary>
    private const string RotuloDaDiferenca = "Ajustes do caixa (registrados no caixa sem linha no balcão)";

    /// <summary>Q15 (07/12): o Recebido se divide em "no balcão" e "fora do balcão"; v122: a diferença do caixa, se houver, é a terceira parte.</summary>
    private static string TextoDoRecebido(Corte c)
    {
        var texto = $"{Dinheiro(c.RecebidoDe(l => !l.ForaDoBalcao))} no balcão + {Dinheiro(c.RecebidoDe(l => l.ForaDoBalcao))} fora do balcão";
        if (c.DiferencaDoCaixa == 0m) return texto;
        return $"{texto} {(c.DiferencaDoCaixa > 0 ? "+" : "−")} {Dinheiro(Math.Abs(c.DiferencaDoCaixa))} de ajustes do caixa";
    }

    private static decimal Sinal(EntradaOuSaida l) => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno ? -l.Lancamento.Valor : l.Lancamento.Valor;

    private async Task<Montado> RdoAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        // O Dia: no RDO do dia, ele; num período (mês ou intervalo), hoje se hoje cai nele, senão o último dia (QA do Design, 26/11:
        // o mês corrente mostrava o dia 30, vazio). O Acumulado vai do dia 1º do mês (no RDO do dia) ou do início do período até o Dia.
        var dia = p.Inicio == p.Fim || Hoje < p.Inicio || Hoje > p.Fim ? p.Fim : Hoje;
        var desde = p.Inicio == p.Fim ? new DateOnly(dia.Year, dia.Month, 1) : p.Inicio;
        var carga = p with { Inicio = desde < p.Inicio ? desde : p.Inicio, Fim = p.Fim };

        // 1. O que se lê uma vez (em sequência), para o período inteiro da carga.
        var agenda = await Dados.ListarAsync(FiltrarAgenda(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), carga.Inicio, carga.Fim), p), ct).ConfigureAwait(false);
        var previsoes = (await PrevisaoDosHorariosAsync(carga, ct).ConfigureAwait(false)).ToDictionary(x => x.AgendamentoId);
        var (ofertados, bloqueados) = await OfertaDaGradeAsync(carga.Inicio, carga.Fim, p.ProfissionalId, ct).ConfigureAwait(false);
        var ids = agenda.Select(a => a.Id).ToList();
        var doPortal = (await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Portal.PedidoDeAgendamento>().Where(x => x.AgendamentoId != null && ids.Contains(x.AgendamentoId!.Value))
            .Select(x => x.AgendamentoId!.Value), ct).ConfigureAwait(false)).ToHashSet();
        var pacientes = agenda.Where(a => RegraDosAtendimentos.Atendido(a.Situacao)).Select(a => a.PacienteId).Distinct().ToList();
        // Primeira vez (Chefe, 26/11/2026): o PRIMEIRO atendimento realizado do paciente (o mais cedo; um só por paciente). Todo outro
        // realizado é "Paciente que já veio" (v122, A32: "Retorno" já é o tipo de atendimento): os dois somam o Total realizado.
        var primeiroAtendimento = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Situacao == SituacaoDoAgendamento.Atendido && pacientes.Contains(a.PacienteId))
                .Select(a => new { a.Id, a.PacienteId, a.Data, a.Inicio }), ct).ConfigureAwait(false))
            .GroupBy(a => a.PacienteId).ToDictionary(g => g.Key, g => g.OrderBy(a => a.Data).ThenBy(a => a.Inicio).ThenBy(a => a.Id).First().Id);

        var horarios = agenda.Select(a =>
        {
            var prev = previsoes.GetValueOrDefault(a.Id);
            var pacote = prev?.Modalidade == ModalidadePacote;
            var modalidade = pacote ? ModalidadeSessaoDePacote : a.Tipo switch { TipoDeAgendamento.Retorno => "Retorno", TipoDeAgendamento.Exame => "Exame", TipoDeAgendamento.Sessao => "Sessão", _ => "Consulta" };
            var segmento = a.ConvenioId is not null ? prev?.Modalidade ?? "Convênio" : pacote ? "Pacote" : prev?.Assistencia ?? "Particular";
            var origem = doPortal.Contains(a.Id) ? "Portal do paciente" : a.Encaixe ? "Encaixe" : a.Tipo == TipoDeAgendamento.Retorno ? "Retorno marcado" : "Recepção";
            return new HorarioDoRdo(a, prev, modalidade, segmento, RegraDosAtendimentos.Atendido(a.Situacao) && primeiroAtendimento.TryGetValue(a.PacienteId, out var pr) && pr == a.Id, origem);
        }).ToList();

        // v122 (A3/A30): o "Entrou" de cada dia pela regra única, para o Recebido sem filtro bater com os Indicadores e a Gestão.
        var entrouPorDia = (await Dados.ListarAsync(BaseDeLeitura.EntrouNoPeriodo(Dados.Ler<Movimento>(), carga.Inicio, carga.Fim)
            .GroupBy(m => m.Data).Select(g => new { Data = g.Key, Valor = g.Sum(m => m.Valor) }), ct).ConfigureAwait(false)).ToDictionary(x => x.Data, x => x.Valor);
        var linhas = await LeituraDasEntradasESaidas.DoPeriodoAsync(Dados, carga.Inicio, carga.Fim, ct).ConfigureAwait(false);
        linhas.AddRange(await EntradasForaDoBalcaoAsync(carga.Inicio, carga.Fim, ct).ConfigureAwait(false));
        // O desconto de 100% não deixa linha de entrada: o atendimento dele também entra na leitura.
        var descontos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.Data >= desde && r.Data <= dia && r.EstornadoEm == null && r.Desconto > 0)
            .Select(r => new { r.Data, r.Desconto, r.AgendamentoId }), ct).ConfigureAwait(false)).ToList();
        var ligados = linhas.Where(l => l.AgendamentoId is not null).Select(l => l.AgendamentoId!.Value).Concat(descontos.Select(x => x.AgendamentoId)).Distinct().ToList();
        var atendimentos = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ligados.Contains(a.Id))
            .Select(a => new { a.Id, a.ProfissionalId, a.Data, a.Tipo, a.ConvenioId }), ct).ConfigureAwait(false))
            .ToDictionary(a => a.Id, a => new AtendimentoDoRecebimento(a.ProfissionalId, a.Data, a.Tipo, a.ConvenioId));

        // Com filtro, o dinheiro é o dos atendimentos do filtro (v120); o que não tem atendimento é guardado para a tabela à parte.
        var filtrado = TemFiltroDeAgenda(p);
        var semAtendimento = linhas.Where(l => l.AgendamentoId is null).ToList();
        if (filtrado)
        {
            var doFiltro = await AtendimentosDoFiltroAsync(ligados, p, ct).ConfigureAwait(false);
            linhas = linhas.Where(l => l.AgendamentoId is { } id && doFiltro.Contains(id)).ToList();
            descontos = descontos.Where(x => doFiltro.Contains(x.AgendamentoId)).ToList();
        }

        var profIds = horarios.Select(h => h.A.ProfissionalId).Concat(ofertados.Keys.Select(k => k.Profissional)).Concat(atendimentos.Values.Select(a => a.ProfissionalId)).Distinct().ToList();
        var profs = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => profIds.Contains(x.Id)).Select(x => new { x.Id, x.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(x => x.Id);
        string NomeDo(Guid id) => profs.TryGetValue(id, out var x) ? x.Nome : "Profissional";
        // v95 (dono: "sem isso de especialidade"): a produção é por tipo de atendimento, o da agenda (o mesmo nome da Receita prevista).
        static string AtendimentoDo(HorarioDoRdo h) => h.Previsao?.Atendimento ?? Agendamento.Rotulo(h.A.Tipo);

        int OcupadosNaGrade(DateOnly de, DateOnly ate) => horarios
            .Where(h => h.A.Data >= de && h.A.Data <= ate && !h.Cancelado && !h.A.Encaixe && !h.A.SemHorario)
            .GroupBy(h => (h.A.ProfissionalId, h.A.Data))
            .Sum(g => Math.Min(g.Count(), ofertados.GetValueOrDefault((g.Key.ProfissionalId, g.Key.Data))));
        Corte Cortar(DateOnly de, DateOnly ate) => new(de, ate, horarios.Where(h => h.A.Data >= de && h.A.Data <= ate).ToList(),
            linhas.Where(l => l.Data >= de && l.Data <= ate).ToList(),
            ofertados.Where(k => k.Key.Dia >= de && k.Key.Dia <= ate).Sum(k => k.Value), bloqueados.Where(k => k.Key.Dia >= de && k.Key.Dia <= ate).Sum(k => k.Value),
            OcupadosNaGrade(de, ate), atendimentos, filtrado ? null : entrouPorDia.Where(x => x.Key >= de && x.Key <= ate).Sum(x => x.Value));
        var periodo = Cortar(p.Inicio, p.Fim);
        var d = Cortar(dia, dia);
        var acc = Cortar(desde, dia);
        var umDia = p.Inicio == p.Fim;

        // 2. Os números de topo: os do período pedido (no RDO do dia, o dia).
        var espera = ContagemDaAgenda.De(periodo.Horarios.Select(h => (h.A.Situacao, Espera(h.A.ChegouEm, h.A.AtendimentoIniciadoEm, h.A.ChamadoEm)))).EsperaMedia;
        var semValor = periodo.Realizados.Count(h => h.Faturado is null);
        var numeros = new List<NumeroDoRelatorio>
        {
            new("Atendimentos realizados", periodo.Realizados.Count, TipoDaColuna.Inteiro, umDia ? $"{acc.Realizados.Count} no mês até o dia" : null),
            new("Agendados", periodo.Agendados, TipoDaColuna.Inteiro, "marcados menos cancelados"),
            new("Faltas", periodo.Faltas, TipoDaColuna.Inteiro, Pct(periodo.Faltas, periodo.Agendados) is { } pf ? $"{pf.ToString("0.0", PtBr)}% dos agendados" : "sem agendado"),
            new("Cancelamentos", periodo.Cancelados, TipoDaColuna.Inteiro, Pct(periodo.Cancelados, periodo.Agendados + periodo.Cancelados) is { } pc ? $"{pc.ToString("0.0", PtBr)}% dos marcados" : null),
            new("Encaixes", periodo.NaoCancelados.Count(h => h.A.Encaixe), TipoDaColuna.Inteiro),
            new("Ocupação", periodo.Ocupacao, TipoDaColuna.Percentual, periodo.Ofertados == 0 ? p.ProfissionalId is null ? "sem horário ofertado na grade" : "nenhum dia com marcação no período" : $"{periodo.Agendados} de {Quantos(periodo.Ofertados, "horário ofertado", "horários ofertados")}"),
            new("Faturado", periodo.Faturado, TipoDaColuna.Dinheiro, semValor > 0 ? Quantos(semValor, "atendimento sem valor", "atendimentos sem valor") : umDia ? $"{Dinheiro(acc.Faturado)} no mês até o dia" : "dos atendimentos realizados"),
            // Q15 (Chefe, 07/12/2026): o Recebido se divide em "no balcão" (o "Entrou no balcão" de Entradas e saídas) e "fora do balcão"
            // (Contas a receber, convênio, outra receita); as duas partes somam o total.
            new("Recebido", periodo.Recebido, TipoDaColuna.Dinheiro, TextoDoRecebido(periodo)),
            new("A receber", periodo.AReceber, TipoDaColuna.Dinheiro, "dos atendimentos realizados, inclui quem saiu sem pagar"),
            new("Ticket médio", periodo.Ticket, TipoDaColuna.Dinheiro, periodo.Divisor == 0 ? "sem atendimento com valor" : TextoDoTicket(periodo)),
            new("Espera média", espera, TipoDaColuna.Minutos, "da chegada ao início do atendimento"),
        };

        var tabelas = new List<TabelaDoRelatorio>();
        var colunasValor = Colunas(("Dia", TipoDaColuna.Dinheiro), ("Acumulado", TipoDaColuna.Dinheiro), ("% do acumulado", TipoDaColuna.Percentual));

        // Bloco 1. Produção (faturado) por tipo de atendimento e por grupo (consulta, retorno, exame, procedimento; a "modalidade" saiu na v89).
        TabelaDoRelatorio Producao(string titulo, string rotulo, IEnumerable<string> chaves, Func<HorarioDoRdo, string> chave, string? vazio, bool doGrupo = false)
        {
            var linhasDaTabela = chaves.Select(k => (k, Dia: d.Realizados.Where(h => chave(h) == k).ToList(), Acc: acc.Realizados.Where(h => chave(h) == k).ToList()))
                .Select(x => (IReadOnlyList<object?>)(doGrupo && x.k == "Procedimento"
                    ? Linha(x.k, null, null, null)
                    : Linha(x.k, x.Dia.Sum(h => h.Faturado ?? 0m), x.Acc.Sum(h => h.Faturado ?? 0m), Pct(x.Acc.Sum(h => h.Faturado ?? 0m), acc.Faturado))))
                .ToList();
            return new TabelaDoRelatorio(titulo, [new ColunaDoRelatorio(rotulo), .. colunasValor], linhasDaTabela, Linha("Total produzido", d.Faturado, acc.Faturado, acc.Faturado == 0 ? null : 100m), vazio);
        }

        var atendimentosFeitos = acc.Realizados.Select(AtendimentoDo).Distinct().OrderBy(e => e, StringComparer.Create(PtBr, true)).ToList();
        tabelas.Add(Producao("Produção por tipo de atendimento", "Tipo de atendimento", atendimentosFeitos, AtendimentoDo, "Nenhum atendimento realizado no mês até o dia."));
        tabelas.Add(Producao("Produção por grupo", "Grupo", Modalidades, h => h.Modalidade, null, doGrupo: true));

        // Bloco 2. Recebimentos por forma; "Outras" não existe no balcão; o convênio a faturar é o realizado de convênio ainda não pago.
        decimal ConvenioAFaturar(Corte c) => c.Realizados.Where(h => h.A.ConvenioId is not null).Sum(h => h.Previsao?.AReceber ?? 0m);
        bool Da(EntradaOuSaida l, FormaNoBalcao f) => !l.OutraForma && l.Lancamento.Forma == f;
        var porForma = FormasDoRdo.Select(f => (IReadOnlyList<object?>)Linha(NomeDaForma(f), d.RecebidoDe(l => Da(l, f)), acc.RecebidoDe(l => Da(l, f)),
            Pct(acc.RecebidoDe(l => Da(l, f)), acc.Recebido))).ToList();
        porForma.Add(Linha("Outras formas (transferência, boleto, sem forma)", d.RecebidoDe(l => l.OutraForma), acc.RecebidoDe(l => l.OutraForma),
            Pct(acc.RecebidoDe(l => l.OutraForma), acc.Recebido)));
        if (d.DiferencaDoCaixa != 0m || acc.DiferencaDoCaixa != 0m)
        {
            porForma.Add(Linha(RotuloDaDiferenca, d.DiferencaDoCaixa, acc.DiferencaDoCaixa, Pct(acc.DiferencaDoCaixa, acc.Recebido)));
        }

        porForma.Add(Linha("Convênio a faturar", ConvenioAFaturar(d), ConvenioAFaturar(acc), null));
        tabelas.Add(new TabelaDoRelatorio("Recebimentos por forma", [new ColunaDoRelatorio("Forma"), .. colunasValor], porForma,
            Linha("Total recebido", d.Recebido, acc.Recebido, acc.Recebido == 0 ? null : 100m)));
        if (filtrado) tabelas.Add(ForaDoFiltro(semAtendimento, dia, desde));

        // Bloco 3. Frequência e ocupação.
        IReadOnlyList<object?> Item(string rotulo, Func<Corte, object?> valor, TipoDaColuna tipo) =>
            Linha(rotulo, new CelulaTipada(valor(d), tipo), new CelulaTipada(valor(acc), tipo));
        var colunasItem = Colunas(("Item", TipoDaColuna.Texto), ("Dia", TipoDaColuna.Inteiro), ("Acumulado", TipoDaColuna.Inteiro));
        tabelas.Add(new TabelaDoRelatorio("Frequência e ocupação", colunasItem,
        [
            Item("Horários ofertados", c => c.Ofertados, TipoDaColuna.Inteiro),
            Item("Ocupados na grade", c => c.OcupadosNaGrade, TipoDaColuna.Inteiro),
            Item("Vagos", c => c.Vagos, TipoDaColuna.Inteiro),
            Item("Encaixes e fora da grade (à parte)", c => c.ForaDaGrade, TipoDaColuna.Inteiro),
            Item("Bloqueados (bloqueio ou feriado; fora dos ofertados)", c => c.Bloqueados, TipoDaColuna.Inteiro),
            Item("Pacientes atendidos", c => c.Realizados.Select(h => h.A.PacienteId).Distinct().Count(), TipoDaColuna.Inteiro),
            Item("Ocupação", c => c.Ocupacao, TipoDaColuna.Percentual),
            Item("Ticket médio", c => c.Ticket, TipoDaColuna.Dinheiro),
            Item("Receita por horário ofertado", c => c.ReceitaPorHorario, TipoDaColuna.Dinheiro),
        ]));

        // Bloco 4. Movimento do dia.
        tabelas.Add(new TabelaDoRelatorio("Movimento", colunasItem,
        [
            Item("Agendados", c => c.Agendados, TipoDaColuna.Inteiro),
            Item("Chegaram", c => c.NaoCancelados.Count(h => h.A.ChegouEm is not null), TipoDaColuna.Inteiro),
            Item("Atendidos", c => c.Realizados.Count, TipoDaColuna.Inteiro),
            Item("Faltas", c => c.Faltas, TipoDaColuna.Inteiro),
            Item("% falta", c => Pct(c.Faltas, c.Agendados), TipoDaColuna.Percentual),
            Item("Cancelados", c => c.Cancelados, TipoDaColuna.Inteiro),
            Item("% cancelamento", c => Pct(c.Cancelados, c.Agendados + c.Cancelados), TipoDaColuna.Percentual),
            Item("Encaixes", c => c.NaoCancelados.Count(h => h.A.Encaixe), TipoDaColuna.Inteiro),
            Item("Sem horário", c => c.NaoCancelados.Count(h => h.A.SemHorario), TipoDaColuna.Inteiro),
        ]));

        // Bloco 5. Próximos 7 dias (depois do dia): agendados, oferta, ocupação prevista e a receber previsto.
        tabelas.Add(await ProximosSeteDiasAsync(p, dia, ct).ConfigureAwait(false));

        // Blocos 6 e 7. Segmentação e origem do agendamento (realizados na segmentação; agendados na origem): quantidade e valor.
        var colunasQtdValor = Colunas(("Dia (qtd)", TipoDaColuna.Inteiro), ("Dia (valor)", TipoDaColuna.Dinheiro), ("Acumulado (qtd)", TipoDaColuna.Inteiro),
            ("Acumulado (valor)", TipoDaColuna.Dinheiro));
        IReadOnlyList<object?> QtdValor(string rotulo, Func<Corte, List<HorarioDoRdo>> lista, Func<HorarioDoRdo, decimal?> valor) =>
            Linha(rotulo, lista(d).Count, lista(d).Sum(h => valor(h) ?? 0m), lista(acc).Count, lista(acc).Sum(h => valor(h) ?? 0m));
        var segmentos = new List<string> { "Particular" };
        segmentos.AddRange(acc.Realizados.Where(h => h.A.ConvenioId is null && h.Segmento is not ("Particular" or "Pacote")).Select(h => h.Segmento).Distinct()
            .OrderBy(n => n, StringComparer.Create(PtBr, true)));
        segmentos.AddRange(acc.Realizados.Where(h => h.A.ConvenioId is not null).Select(h => h.Segmento).Distinct().Except(segmentos).OrderBy(n => n, StringComparer.Create(PtBr, true)));
        segmentos.Add("Pacote");
        var segmentacao = segmentos.Select(s => QtdValor(s, c => c.Realizados.Where(h => h.Segmento == s).ToList(), h => h.Faturado)).ToList();
        segmentacao.Add(QtdValor("Paciente que já veio", c => c.Realizados.Where(h => !h.PrimeiraVez).ToList(), h => h.Faturado));
        segmentacao.Add(QtdValor("Primeira vez", c => c.Realizados.Where(h => h.PrimeiraVez).ToList(), h => h.Faturado));
        tabelas.Add(new TabelaDoRelatorio("Segmentação", [new ColunaDoRelatorio("Segmento"), .. colunasQtdValor], segmentacao,
            QtdValor("Total realizado", c => c.Realizados, h => h.Faturado)));
        var origens = new[] { "Recepção", "Portal do paciente", "Encaixe", "Retorno marcado" };
        tabelas.Add(new TabelaDoRelatorio("Origem do agendamento", [new ColunaDoRelatorio("Origem"), .. colunasQtdValor],
            origens.Select(o => QtdValor(o, c => c.NaoCancelados.Where(h => h.Origem == o).ToList(), h => h.Previsao?.Valor)).ToList(),
            QtdValor("Total agendado", c => c.NaoCancelados, h => h.Previsao?.Valor)));

        // Bloco 8. Desconto e estorno.
        // v118 (A9): o desfazer (valor negativo) tira um da contagem, como já tira o valor.
        int EstornosQtd(Corte c) => Math.Max(0, c.Linhas.Where(l => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno).GroupBy(l => l.Lancamento.Id)
            .Sum(g => g.First().Lancamento.Valor < 0 ? -1 : 1));
        decimal EstornosValor(Corte c) => c.Linhas.Where(l => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Estorno).Sum(l => l.Lancamento.Valor);
        tabelas.Add(new TabelaDoRelatorio("Desconto e estorno", colunasItem,
        [
            Item("Descontos (quantidade)", c => descontos.Count(x => x.Data >= c.De && x.Data <= c.Ate), TipoDaColuna.Inteiro),
            Item("Descontos (valor)", c => descontos.Where(x => x.Data >= c.De && x.Data <= c.Ate).Sum(x => x.Desconto), TipoDaColuna.Dinheiro),
            Item("Estornos (quantidade)", c => EstornosQtd(c), TipoDaColuna.Inteiro),
            Item("Estornos (valor)", c => EstornosValor(c), TipoDaColuna.Dinheiro),
        ]));

        // Bloco 9. Produção por profissional.
        IReadOnlyList<object?> DoProfissional(string nome, Func<HorarioDoRdo, bool> deQuem, Func<Corte, EntradaOuSaida, bool> recebeu)
        {
            var rd = d.Realizados.Where(deQuem).ToList();
            var ra = acc.Realizados.Where(deQuem).ToList();
            var recD = d.RecebidoDe(l => recebeu(d, l));
            var recA = acc.RecebidoDe(l => recebeu(acc, l));
            return Linha(nome, rd.Count, rd.Sum(h => h.Faturado ?? 0m), recD, TicketDe(rd), ra.Count, ra.Sum(h => h.Faturado ?? 0m), recA, TicketDe(ra));
        }

        var producao = profIds.Where(id => acc.Realizados.Any(h => h.A.ProfissionalId == id) || acc.Entradas.Any(l => acc.Atendimento(l)?.ProfissionalId == id))
            .OrderBy(NomeDo, StringComparer.Create(PtBr, true))
            .Select(id => DoProfissional(NomeDo(id), h => h.A.ProfissionalId == id, (c, l) => c.Atendimento(l)?.ProfissionalId == id)).ToList();
        if (acc.RecebidoDe(l => l.AgendamentoId is null && !l.ForaDoBalcao) != 0)
        {
            producao.Add(DoProfissional("Venda de pacote (sem profissional)", _ => false, (_, l) => l.AgendamentoId is null && !l.ForaDoBalcao));
        }

        if (acc.RecebidoDe(l => l.AgendamentoId is null && l.ForaDoBalcao) != 0)
        {
            producao.Add(DoProfissional("Outras entradas (sem atendimento)", _ => false, (_, l) => l.AgendamentoId is null && l.ForaDoBalcao));
        }

        if (d.DiferencaDoCaixa != 0m || acc.DiferencaDoCaixa != 0m)
        {
            producao.Add(Linha(RotuloDaDiferenca, null, null, d.DiferencaDoCaixa, null, null, null, acc.DiferencaDoCaixa, null));
        }

        tabelas.Add(new TabelaDoRelatorio("Produção por profissional",
            Colunas(("Profissional", TipoDaColuna.Texto), ("Dia: atendimentos", TipoDaColuna.Inteiro), ("Dia: produzido", TipoDaColuna.Dinheiro), ("Dia: recebido", TipoDaColuna.Dinheiro),
                ("Dia: ticket", TipoDaColuna.Dinheiro), ("Acumulado: atendimentos", TipoDaColuna.Inteiro), ("Acumulado: produzido", TipoDaColuna.Dinheiro),
                ("Acumulado: recebido", TipoDaColuna.Dinheiro), ("Acumulado: ticket", TipoDaColuna.Dinheiro)),
            producao, Linha("Total", d.Realizados.Count, d.Faturado, d.Recebido, d.Ticket, acc.Realizados.Count, acc.Faturado, acc.Recebido, acc.Ticket),
            "Nenhum atendimento realizado nem recebimento no mês até o dia."));

        // Bloco 10. Recebimentos × antecipações: de que atendimento veio o dinheiro que entrou.
        decimal DoProprioPeriodo(Corte c) => c.RecebidoDe(l => c.Atendimento(l) is { } a && a.Data >= c.De && a.Data <= c.Ate);
        // Chefe, 26/11/2026: o que entra por Contas a receber (sem atendimento ligado, ou de atendimento passado) é "de dias anteriores".
        decimal DeAntes(Corte c) => c.RecebidoDe(l => c.Atendimento(l) is { } a ? a.Data < c.De : l.ForaDoBalcao);
        decimal AoMarcar(Corte c) => c.RecebidoDe(l => c.Atendimento(l) is { } a && a.Data > c.Ate);
        decimal Pacotes(Corte c) => c.RecebidoDe(l => l.AgendamentoId is null && !l.ForaDoBalcao);
        List<IReadOnlyList<object?>> antecipacoes =
        [
            Linha("Recebido de atendimentos do próprio período", DoProprioPeriodo(d), DoProprioPeriodo(acc), Pct(DoProprioPeriodo(acc), acc.Recebido)),
            Linha("Recebido de dias anteriores (atendimentos passados e contas a receber)", DeAntes(d), DeAntes(acc), Pct(DeAntes(acc), acc.Recebido)),
            Linha("Antecipado: pago ao marcar (atendimento futuro)", AoMarcar(d), AoMarcar(acc), Pct(AoMarcar(acc), acc.Recebido)),
            Linha("Antecipado: pacotes vendidos", Pacotes(d), Pacotes(acc), Pct(Pacotes(acc), acc.Recebido)),
        ];
        if (d.DiferencaDoCaixa != 0m || acc.DiferencaDoCaixa != 0m)
        {
            antecipacoes.Add(Linha(RotuloDaDiferenca, d.DiferencaDoCaixa, acc.DiferencaDoCaixa, Pct(acc.DiferencaDoCaixa, acc.Recebido)));
        }

        tabelas.Add(new TabelaDoRelatorio("Recebimentos × antecipações", [new ColunaDoRelatorio("Item"), .. colunasValor], antecipacoes,
            Linha("Total recebido", d.Recebido, acc.Recebido, acc.Recebido == 0 ? null : 100m)));

        // Bloco 11. Saídas do balcão e a receber do período (quem saiu sem pagar).
        var saidas = periodo.Linhas.Where(l => l.Lancamento.Tipo == TipoDoLancamentoDoDia.Saida && l.Lancamento.Situacao != SituacaoDoLancamento.Estornado)
            .OrderBy(l => l.Lancamento.Em).ToList();
        tabelas.Add(new TabelaDoRelatorio("Saídas do balcão",
            Colunas(("Hora", TipoDaColuna.Texto), ("Motivo", TipoDaColuna.Texto), ("Categoria", TipoDaColuna.Texto), ("Forma", TipoDaColuna.Texto), ("Quem lançou", TipoDaColuna.Texto),
                ("Valor", TipoDaColuna.Dinheiro)),
            saidas.Select(l => (IReadOnlyList<object?>)Linha(Hora(l.Lancamento.Em, umDia), l.Lancamento.Descricao, l.Lancamento.Categoria, NomeDaForma(l.Lancamento.Forma),
                l.Lancamento.LancadoPor, l.Lancamento.Valor)).ToList(),
            Linha("Total", null, null, null, null, saidas.Sum(l => l.Lancamento.Valor)),
            filtrado ? "Saída do balcão não tem profissional: veja na tabela “Fora do filtro” ou tire o filtro." : "Nenhuma saída no período."));
        var devedores = periodo.Realizados.Where(h => h.Previsao?.AReceber is > 0m).OrderBy(h => h.A.Data).ThenBy(h => h.A.Inicio).ToList();
        var nomesDosDevedores = await NomesDosPacientesAsync(devedores.Select(h => h.A.PacienteId), ct).ConfigureAwait(false);
        tabelas.Add(new TabelaDoRelatorio("A receber do período",
            Colunas(("Dia", TipoDaColuna.Data), ("Paciente", TipoDaColuna.Texto), ("Profissional", TipoDaColuna.Texto), ("Pagamento", TipoDaColuna.Texto), ("A receber", TipoDaColuna.Dinheiro)),
            devedores.Select(h => (IReadOnlyList<object?>)Linha(h.A.Data, nomesDosDevedores.GetValueOrDefault(h.A.PacienteId, "Paciente"), NomeDo(h.A.ProfissionalId), h.Segmento,
                h.Previsao!.AReceber)).ToList(),
            Linha("Total", null, null, null, devedores.Sum(h => h.Previsao!.AReceber)), "Nenhum atendimento realizado ficou a receber no período."));

        // Por dia (só no período de mais de um dia).
        if (!umDia)
        {
            var porDia = Dias(p.Inicio, p.Fim).Select(x => Cortar(x, x))
                .Select(c => (IReadOnlyList<object?>)Linha(c.De, c.Realizados.Count, c.Ocupacao, c.Faturado, c.Recebido)).ToList();
            tabelas.Add(new TabelaDoRelatorio("Por dia",
                Colunas(("Dia", TipoDaColuna.Data), ("Atendimentos", TipoDaColuna.Inteiro), ("Ocupação", TipoDaColuna.Percentual), ("Faturado", TipoDaColuna.Dinheiro), ("Recebido", TipoDaColuna.Dinheiro)),
                porDia, Linha("Total", periodo.Realizados.Count, periodo.Ocupacao, periodo.Faturado, periodo.Recebido)));
        }

        var ponte = PonteDoRecebido(periodo, DoProprioPeriodo(periodo), DeAntes(periodo), AoMarcar(periodo) + Pacotes(periodo), EstornosValor(periodo));
        var avisos = new List<string>
        {
            umDia ? $"Dia: {dia:dd/MM/yyyy}. Acumulado: {desde:dd/MM/yyyy} a {dia:dd/MM/yyyy}." : $"Mês: {desde:dd/MM/yyyy} a {dia:dd/MM/yyyy}.",
            "Ticket médio: faturado ÷ atendimentos realizados com valor maior que zero; sessão de pacote e convênio sem valor ficam fora.",
            "Segmentação: Primeira vez é o primeiro atendimento realizado do paciente; todo outro é Paciente que já veio (os dois somam o Total realizado). Particular, assistências (que são particulares), convênios e Pacote também somam o Total realizado.",
            "Faturado (produzido): o valor dos atendimentos realizados. No particular, a conta do atendimento (tabela ou ajuste); sessão de pacote, o preço do pacote ÷ sessões, quando a sessão foi usada; no convênio, o valor da guia ou, sem guia, o preço do convênio.",
            p.ProfissionalId is null
                ? "Ocupação: horários ocupados (agendados) ÷ horários ofertados na grade (sem bloqueio nem feriado). O encaixe conta como ocupado e não aumenta a oferta; pode passar de 100%. A falta ocupa; o cancelado libera."
                : FraseDaOcupacaoDoProfissional,
            "Frequência: Horários ofertados = Ocupados na grade + Vagos. Encaixes, sem horário e o que passa da oferta ficam à parte (Agendados = Ocupados na grade + Encaixes e fora da grade). Bloqueados ficam fora dos ofertados.",
            "Recebido: toda entrada do período pela data do recebimento (balcão, pacotes, Contas a receber, convênio e outras receitas), menos os estornos do período; saídas e transferências não entram. O \"Entrou\" da tela Entradas e saídas é só o do balcão.",
            "Receita por horário ofertado: o faturado ÷ os horários ofertados.",
            "Procedimento: a agenda não separa procedimento de exame; os dois estão em Exame.",
        };
        if (filtrado) avisos.Add(FraseDoDinheiroFiltrado);
        if (periodo.Saiu > 0) avisos.Add($"Saídas do balcão no período: {Dinheiro(periodo.Saiu)} (não abatem o recebido).");

        // RDO do mês (decisão do Chefe, 26/11/2026): sem a coluna Dia; cada bloco mostra só o "Mês" (o acumulado do período, até hoje
        // no mês corrente), com o %. O "Por dia" e as listas com data ficam como estão.
        return new Montado(numeros, umDia ? tabelas : tabelas.Select(SoOMes).ToList(), avisos, Ponte: ponte);
    }

    /// <summary>
    /// v106 (dono, 02/12/2026: "Faturado 850 × Recebido 1.150" confundiu; a diferença era o pagamento de quem ainda estava em
    /// atendimento): a ponte, numa linha, do Faturado ao Recebido. Recebido = Faturado − o faturado que não teve entrada no período
    /// + o pago de atendimentos do período ainda não finalizados + o recebido de dias anteriores + o antecipado; os estornos e as
    /// devoluções já estão descontados de cada parte. Com filtro de agenda, os dois lados são os do filtro e a ponte fecha igual.
    /// </summary>
    private static string PonteDoRecebido(Corte c, decimal doProprioPeriodo, decimal deAntes, decimal antecipado, decimal estornos)
    {
        var realizados = c.Realizados.Select(h => h.A.Id).ToHashSet();
        var dosRealizados = c.RecebidoDe(l => l.AgendamentoId is { } id && realizados.Contains(id));
        var naoFinalizados = doProprioPeriodo - dosRealizados;
        var outros = c.Recebido - c.DiferencaDoCaixa - (dosRealizados + naoFinalizados + deAntes + antecipado);
        static string Termo(string rotulo, decimal valor) => valor < 0 ? $" − {rotulo} {Dinheiro(-valor)}" : $" + {rotulo} {Dinheiro(valor)}";
        return $"Recebido {Dinheiro(c.Recebido)} = Faturado {Dinheiro(c.Faturado)}" 
            + (c.Faturado - dosRealizados is var semEntrada && semEntrada >= 0 ? $" − faturado sem entrada no período {Dinheiro(semEntrada)}" : Termo("pago além do faturado pelos finalizados", -semEntrada))
            + Termo("pago de quem ainda não finalizou", naoFinalizados) + Termo("recebido de dias anteriores", deAntes) + Termo("antecipado (ao marcar e pacotes)", antecipado)
            + (outros == 0 ? string.Empty : Termo("outras entradas", outros))
            + (c.DiferencaDoCaixa == 0 ? string.Empty : Termo("ajustes do caixa", c.DiferencaDoCaixa))
            + (estornos == 0 ? "." : $" (estornos e devoluções do período, {Dinheiro(estornos)}, já descontados).");
    }

    /// <summary>Tira as colunas do Dia e chama o Acumulado de "Mês", na tabela que tem as duas (Dia… e Acumulado…).</summary>
    private static TabelaDoRelatorio SoOMes(TabelaDoRelatorio t)
    {
        static bool DoDia(string r) => r == "Dia" || r.StartsWith("Dia ", StringComparison.Ordinal) || r.StartsWith("Dia:", StringComparison.Ordinal);
        if (!t.Colunas.Any(c => DoDia(c.Rotulo)) || !t.Colunas.Any(c => c.Rotulo.StartsWith("Acumulado", StringComparison.Ordinal))) return t;
        var ficam = Enumerable.Range(0, t.Colunas.Count).Where(i => !DoDia(t.Colunas[i].Rotulo)).ToList();
        static string Renomear(string r) => r.StartsWith("Acumulado", StringComparison.Ordinal) ? "Mês" + r["Acumulado".Length..] : r == "% do acumulado" ? "% do mês" : r;
        IReadOnlyList<object?> Cortar(IReadOnlyList<object?> l) => ficam.Select(i => l[i]).ToList();
        return t with
        {
            Colunas = ficam.Select(i => t.Colunas[i] with { Rotulo = Renomear(t.Colunas[i].Rotulo) }).ToList(),
            Linhas = t.Linhas.Select(Cortar).ToList(),
            Total = t.Total is { } total ? Cortar(total) : null,
        };
    }

    private static IQueryable<Agendamento> FiltrarAgenda(IQueryable<Agendamento> q, PedidoDeRelatorio p)
    {
        if (p.ProfissionalId is { } prof) q = q.Where(a => a.ProfissionalId == prof);
        if (p.TipoDeAtendimentoId is { } tipo) q = q.Where(a => a.TipoDeAtendimentoId == tipo);
        return p.Pagamento switch
        {
            PagamentoDoRelatorio.Particular => RegraDosAtendimentos.SoParticular(q),
            PagamentoDoRelatorio.Convenio => RegraDosAtendimentos.SoConvenio(q),
            PagamentoDoRelatorio.Assistencia => RegraDosAtendimentos.SoAssistencia(q),
            _ => q,
        };
    }

    /// <summary>Bloco 5: os 7 dias depois do dia, com a ocupação prevista (agendados ÷ ofertados) e o a receber previsto (receita prevista).</summary>
    private async Task<TabelaDoRelatorio> ProximosSeteDiasAsync(PedidoDeRelatorio p, DateOnly dia, CancellationToken ct)
    {
        var de = dia.AddDays(1);
        var ate = dia.AddDays(7);
        var futuro = p with { Inicio = de, Fim = ate };
        var agendados = await Dados.ListarAsync(FiltrarAgenda(RegraDosAtendimentos.NoPeriodo(Dados.Ler<Agendamento>(), de, ate), p)
            .Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado).Select(a => a.Data), ct).ConfigureAwait(false);
        var (oferta, _) = await OfertaDaGradeAsync(de, ate, p.ProfissionalId, ct).ConfigureAwait(false);
        var previsao = await PrevisaoDosHorariosAsync(futuro, ct).ConfigureAwait(false);
        var linhas = Dias(de, ate).Select(x =>
        {
            var ag = agendados.Count(a => a == x);
            var of = oferta.Where(k => k.Key.Dia == x).Sum(k => k.Value);
            return (IReadOnlyList<object?>)Linha(x, ag, of, Pct(ag, of), previsao.Where(h => h.Data == x).Sum(h => h.AReceber));
        }).ToList();
        var ofTotal = oferta.Values.Sum();
        return new TabelaDoRelatorio("Próximos 7 dias",
            Colunas(("Dia", TipoDaColuna.Data), ("Agendados", TipoDaColuna.Inteiro), ("Ofertados", TipoDaColuna.Inteiro), ("Ocupação prevista", TipoDaColuna.Percentual),
                ("A receber previsto (com convênio)", TipoDaColuna.Dinheiro)), // v122 (R2-10): a Projeção de caixa deixa o convênio fora do saldo
            linhas, Linha("Total", agendados.Count, ofTotal, Pct(agendados.Count, ofTotal), previsao.Sum(h => h.AReceber)));
    }

    /// <summary>
    /// Q15 (Chefe, 07/12/2026): o "Recebido fora do balcão" de um dia, a mesma parte do Recebido do RDO (<see cref="EntradasForaDoBalcaoAsync"/>),
    /// para a linha de Entradas e saídas. Só leitura; pede o mesmo acesso do RDO.
    /// </summary>
    public async Task<decimal> RecebidoForaDoBalcaoAsync(DateOnly dia, CancellationToken ct = default)
    {
        if (!AcessoAosRelatorios.De(Usuario).Disponiveis.Contains(TipoDeRelatorio.Rdo))
        {
            throw new UnauthorizedAccessException(AcessoAosRelatorios.FraseSemAcesso(TipoDeRelatorio.Rdo));
        }

        return (await EntradasForaDoBalcaoAsync(dia, dia, ct).ConfigureAwait(false))
            .Where(l => l.Lancamento.Tipo is TipoDoLancamentoDoDia.Entrada or TipoDoLancamentoDoDia.Estorno).Sum(Sinal);
    }

    /// <summary>
    /// As entradas que não passaram pelo balcão (Chefe, 26/11/2026: o Recebido do RDO é TODA entrada): a regra única do "Entrou"
    /// (<see cref="BaseDeLeitura.EntrouNoPeriodo"/>) menos o que já é do balcão (as partes dos recebimentos e a venda de pacote, e os
    /// estornos deles). O atendimento vem da conta do atendimento (chave "atendimento:"), quando houver.
    /// </summary>
    private async Task<List<EntradaOuSaida>> EntradasForaDoBalcaoAsync(DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var candidatos = await Dados.ListarAsync(BaseDeLeitura.EntrouNoPeriodo(Dados.Ler<Movimento>(), de, ate)
            .Select(m => new { m.Id, m.Data, m.Valor, m.Tipo, m.EstornoDeId, m.FormaDePagamentoId, m.TituloId, m.RegistradoEm, m.RegistradoPorNome, m.Descricao, m.Observacao, m.MotivoDoEstorno }),
            ct).ConfigureAwait(false);
        if (candidatos.Count == 0) return [];
        var referidos = candidatos.Select(m => m.Id).Concat(candidatos.Where(m => m.EstornoDeId != null).Select(m => m.EstornoDeId!.Value)).Distinct().ToList();
        var doBalcao = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().SelectMany(r => r.Partes).Where(x => referidos.Contains(x.MovimentoId)).Select(x => x.MovimentoId), ct)
            .ConfigureAwait(false)).ToHashSet();
        doBalcao.UnionWith(await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => referidos.Contains(m.Id)
                && (m.Observacao == LeituraDasEntradasESaidas.ObservacaoDaVendaDePacote || (m.Observacao != null && m.Observacao.StartsWith(Movimento.PrefixoDoAjusteDeForma))))
            .Select(m => m.Id), ct).ConfigureAwait(false));
        // v106: a devolução de parte do comprovante é do balcão (a leitura das entradas e saídas já a abate, na forma em que saiu).
        doBalcao.UnionWith(await Dados.ListarAsync(Dados.Ler<DevolucaoNoBalcao>().Where(d => referidos.Contains(d.MovimentoId)).Select(d => d.MovimentoId), ct).ConfigureAwait(false));
        var fora = candidatos.Where(m => !doBalcao.Contains(m.Id) && !(m.EstornoDeId is { } o && doBalcao.Contains(o))).ToList();
        if (fora.Count == 0) return [];

        var formas = (await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Cadastros.FormaDePagamento>().Select(f => new { f.Id, f.Tipo }), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Tipo);
        var titulos = fora.Where(m => m.TituloId != null).Select(m => m.TituloId!.Value).Distinct().ToList();
        var chaves = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id) && t.ChaveDeOrigem != null).Select(t => new { t.Id, t.ChaveDeOrigem }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.ChaveDeOrigem!);
        const string Prefixo = "atendimento:";
        Guid? AtendimentoDo(Guid? tituloId)
        {
            if (tituloId is not { } t || !chaves.TryGetValue(t, out var chave) || !chave.StartsWith(Prefixo, StringComparison.Ordinal)) return null;
            // A conta do extra ("atendimento:{id}:extra") também é do atendimento (v106: antes caía em "sem atendimento").
            var id = chave[Prefixo.Length..].Split(':')[0];
            return Guid.TryParseExact(id, "N", out var atendimento) ? atendimento : null;
        }

        return fora.Select(m =>
        {
            var tipo = m.FormaDePagamentoId is { } f && formas.TryGetValue(f, out var t) ? t : (CDML.Dominio.Cadastros.TipoDeFormaDePagamento?)null;
            FormaNoBalcao? forma = tipo switch
            {
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Dinheiro => FormaNoBalcao.Dinheiro,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Pix => FormaNoBalcao.Pix,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeDebito => FormaNoBalcao.CartaoDeDebito,
                CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeCredito => FormaNoBalcao.CartaoDeCredito,
                _ => null,
            };
            var estorno = m.Valor < 0;
            var lancamento = new LancamentoDoDia(m.Id, estorno ? TipoDoLancamentoDoDia.Estorno : TipoDoLancamentoDoDia.Entrada, m.RegistradoEm, m.Descricao, null,
                forma ?? FormaNoBalcao.Pix, Math.Abs(m.Valor), m.RegistradoPorNome, SituacaoDoLancamento.Valido, null, null, null, estorno ? m.MotivoDoEstorno : null);
            return new EntradaOuSaida(m.Data, lancamento, AtendimentoDo(m.TituloId), null, ForaDoBalcao: true, OutraForma: forma is null);
        }).ToList();
    }

    private async Task<Dictionary<Guid, string>> NomesDosPacientesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        var civis = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Cadastros.Contraparte>().Where(c => lista.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var sociais = (await Dados.ListarAsync(Dados.Ler<Paciente>().Where(x => lista.Contains(x.Id)).Select(x => new { x.Id, x.NomeSocial }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => x.NomeSocial);
        return civis.ToDictionary(c => c.Id, c => Paciente.NomeParaChamar(c.Nome, sociais.GetValueOrDefault(c.Id)));
    }

    private static decimal? Pct(decimal parte, decimal todo) => CDML.Aplicacao.Analise.Gestao.RegrasDaGestao.Percentual(parte, todo);

    private static string Hora(DateTimeOffset em, bool umDia)
    {
        var local = TimeZoneInfo.ConvertTime(em, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"));
        return umDia ? local.ToString("HH:mm", PtBr) : local.ToString("dd/MM HH:mm", PtBr);
    }

    private static int? Espera(DateTimeOffset? chegou, DateTimeOffset? iniciado, DateTimeOffset? chamado) =>
        chegou is { } c && (iniciado ?? chamado) is { } i && i >= c ? (int)Math.Floor((i - c).TotalMinutes) : null;
}
