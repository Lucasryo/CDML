using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// As sessões do pacote no fluxo guiado "Vender pacote + marcar as sessões" (dono, 26/11/2026): o ritmo sugerido pelo atendimento de
/// hoje, as datas com o feriado e o horário ocupado trocados sozinhos (a regra mora em <see cref="RegrasDasSessoesDoPacote"/>) e a
/// marcação de todas num salvamento só, como série. A conferência de cada dia é a mesma do agendamento avulso (RegrasDaAgenda).
/// </summary>
public sealed partial class ServicoDaAgenda
{
    public Task<Resultado<RitmoDasSessoes>> RitmoSugeridoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Atendimento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            var nome = await ProfissionalAtivoAsync(a.ProfissionalId, ct).ConfigureAwait(false);
            var agenda = await AgendaAsync(a.ProfissionalId, ct).ConfigureAwait(false);
            var diasDaGrade = agenda is null ? [] : Enum.GetValues<DayOfWeek>().Where(d => agenda.TurnoDo(ProximoDia(a.Data, d)) is not null).ToList();
            var dias = RegrasDasSessoesDoPacote.RitmoSugerido(a.Data.DayOfWeek, diasDaGrade);
            // QA de design (26/11/2026): nada de palpite. Fora da grade (um encaixe às 02:30), vale o horário da grade mais perto no mesmo
            // dia da semana; sem grade nesse dia, não há ritmo a sugerir (a tela mostra "Marque pela Agenda").
            // v98-2: o horário sugerido é um dos que se oferecem (o passo da duração desta sessão), como em toda a agenda.
            var horarios = agenda is null ? [] : ProcuraDeHorario.Passos(agenda, a.Data, a.DuracaoEmMinutos);
            if (horarios.Count == 0)
            {
                throw new RegraVioladaException($"A clínica não abre neste dia da semana: marque as sessões pela Agenda.", "ritmo");
            }

            var inicio = horarios.Any(h => h.Inicio == a.Inicio) ? a.Inicio
                : horarios.OrderBy(h => Math.Abs((h.Inicio.ToTimeSpan() - a.Inicio.ToTimeSpan()).TotalMinutes)).ThenBy(h => h.Inicio).First().Inicio;
            return new RitmoDasSessoes(a.PacienteId, a.ProfissionalId, nome, dias, inicio, a.Tipo, a.TipoDeAtendimentoId, a.CodigoDoProcedimento, a.Data.AddDays(1));
        }, ct);

    public Task<Resultado<RitmoDasSessoes?>> RitmoDoPacienteAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () =>
        {
            var hoje = Hoje;
            var validos = Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.ConvenioId == null
                && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou);
            var perto = await Dados.PrimeiroAsync(validos.Where(a => a.Data <= hoje).OrderByDescending(a => a.Data).ThenByDescending(a => a.Inicio).Select(a => (Guid?)a.Id), ct)
                .ConfigureAwait(false)
                ?? await Dados.PrimeiroAsync(validos.Where(a => a.Data > hoje).OrderBy(a => a.Data).ThenBy(a => a.Inicio).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false);
            if (perto is not { } id) return (RitmoDasSessoes?)null;
            var r = await RitmoSugeridoAsync(id, ct).ConfigureAwait(false);
            if (!r.Sucesso) return null; // sem grade no dia (ou sem permissão de ler a agenda): sem sugestão, nunca um palpite
            return r.Valor! with { APartirDe = r.Valor.APartirDe < hoje.AddDays(1) ? hoje.AddDays(1) : r.Valor.APartirDe };
        }, ct);

    public Task<Resultado<IReadOnlyList<SessaoSugerida>>> SugerirSessoesAsync(PedidoDeSessoes pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Ver, async () => await SessoesAsync(pedido, ct).ConfigureAwait(false), ct);

    public Task<Resultado<SessoesMarcadas>> MarcarSessoesAsync(PedidoDeSessoes pedido, IReadOnlyCollection<DateOnly>? apenas = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var sessoes = await SessoesAsync(pedido, ct).ConfigureAwait(false);
            var marcar = sessoes.Where(s => s.Marcavel && (apenas is null || apenas.Contains(s.Data))).ToList();
            if (marcar.Count == 0)
            {
                throw new RegraVioladaException("Nenhuma sessão para marcar: escolha ao menos um dia que cabe.", "sessoes");
            }

            var serie = SerieDeAgendamentos.Criar(pedido.PacienteId, pedido.ProfissionalId, pedido.TipoDeAtendimentoId, marcar[0].Data, pedido.Inicio, pedido.Dias, 1,
                Math.Max(2, sessoes.Count), Math.Max(2, marcar.Count), Autor, Agora);
            Dados.Adicionar(serie);
            foreach (var s in marcar)
            {
                await MarcarSemSalvarAsync(new DadosDoAgendamento(pedido.PacienteId, pedido.ProfissionalId, s.Data, s.Inicio, pedido.Tipo, null,
                    CodigoDoProcedimento: pedido.CodigoDoProcedimento, TipoDeAtendimentoId: pedido.TipoDeAtendimentoId), serie.Id, ct).ConfigureAwait(false);
            }

            var trocadas = marcar.Where(s => s.Original is not null).ToList();
            var fora = sessoes.Where(s => !s.Marcavel).ToList();
            Auditar("agenda.sessoes-do-pacote", nameof(SerieDeAgendamentos), serie.Id,
                $"{marcar.Count} de {sessoes.Count} sessões marcadas a partir de {marcar[0].Data:dd/MM/yyyy} às {pedido.Inicio:HH\\:mm}"
                + (trocadas.Count == 0 ? string.Empty : $"; trocadas: {string.Join(", ", trocadas.Select(t => $"{t.Original:dd/MM}→{t.Data:dd/MM}"))}")
                + (fora.Count == 0 ? string.Empty : $"; de fora: {string.Join(", ", fora.Select(f => f.Data.ToString("dd/MM", PtBr)))}"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new SessoesMarcadas(serie.Id, sessoes, marcar.Select(s => s.Data).ToList());
        }, ct);

    /// <summary>As sessões sugeridas para o pedido (a regra do domínio sobre a conferência da agenda), pelo pacote até o saldo e a validade.</summary>
    private async Task<IReadOnlyList<SessaoSugerida>> SessoesAsync(PedidoDeSessoes pedido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (pedido.PacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente (busque pelo nome, CPF ou telefone).", "paciente");
        }

        await ProfissionalAtivoAsync(pedido.ProfissionalId, ct).ConfigureAwait(false);
        var quantidade = pedido.Quantidade;
        DateOnly? validoAte = null;
        if (pedido.PeloPacote)
        {
            var saldo = await PacoteQueCobre.ParaMarcarAsync(Dados, pedido.PacienteId, pedido.Tipo, pedido.CodigoDoProcedimento, Hoje, ct, todos: true).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Este paciente não tem pacote ativo que cubra este atendimento.", "quantidade");
            if (saldo.SemHorario == 0)
            {
                throw new RegraVioladaException($"Todas as sessões do pacote {saldo.Nome} já têm horário.", "quantidade");
            }

            quantidade = Math.Min(quantidade, saldo.SemHorario);
            validoAte = saldo.ValidoAte;
        }

        var agenda = await AgendaAsync(pedido.ProfissionalId, ct).ConfigureAwait(false);
        int? duracaoDoTipo = pedido.TipoDeAtendimentoId is { } tipoId
            ? await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId).Select(t => (int?)t.DuracaoEmMinutos), ct).ConfigureAwait(false)
            : null;
        var duracao = duracaoDoTipo ?? agenda?.DuracaoEmMinutos ?? 30;
        var de = pedido.APartirDe < Hoje ? Hoje : pedido.APartirDe;
        var semanas = quantidade / Math.Max(1, pedido.Dias.Count) + 3;
        var ate = de.AddDays(semanas * 7 + RegrasDasSessoesDoPacote.DiasParaTrocar);
        var marcados = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == pedido.ProfissionalId && a.Data >= de && a.Data <= ate), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(de, ate, ct).ConfigureAwait(false);

        (string? Motivo, bool Feriado) Conferir(DateOnly dia)
        {
            var feriado = Feriado(dia);
            try
            {
                RegrasDaAgenda.Conferir(new HorarioPedido(pedido.ProfissionalId, dia, pedido.Inicio, duracao, false), agenda, marcados.Where(a => a.Data == dia), bloqueios,
                    feriado, AgoraNaClinica);
                return (null, false);
            }
            catch (RegraVioladaException e)
            {
                return (e.Message, feriado is not null);
            }
        }

        return RegrasDasSessoesDoPacote.Sugerir(de, pedido.Dias, pedido.Inicio, quantidade, validoAte, Conferir);
    }

    private static DateOnly ProximoDia(DateOnly de, DayOfWeek dia) => de.AddDays(((int)dia - (int)de.DayOfWeek + 7) % 7);
}
