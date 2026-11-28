using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// O pedido de agendamento pelo portal (dono, 22/11/2026), num lugar só: o paciente PEDE um horário livre (que fica reservado por
/// X horas, configurável), a recepção aceita (vira o agendamento com a conta prevista do particular, o mesmo caminho de antes),
/// recusa com motivo ou propõe outro horário, e o paciente responde à proposta. Sem resposta no prazo, expira e o horário volta.
/// A reserva NÃO tem tabela própria na agenda: vem do pedido (<see cref="BaseDaRecepcao.ReservasDoPortalAsync"/>).
/// O PIX só aparece depois de aceito (a pendência do portal nasce do agendamento): ninguém paga por pedido que pode ser recusado.
/// </summary>
public sealed class ServicoDosPedidosDoPortal(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IAvisoDoPedidoAoPaciente? aviso = null, CDML.Aplicacao.Recursos.IServicoDeRecursos? recursos = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDosPedidosDoPortal
{
    private static readonly Autor DoPortal = new(null, RegrasDoPortal.AutorDoPortal);
    private static readonly Autor DoSistema = new(null, "Sistema");

    public async Task<bool> LigadoAsync(CancellationToken ct = default)
    {
        if (recursos is null) return true;
        return await recursos.EstaLigadoParaAsync(CDML.Dominio.Recursos.CatalogoDeRecursos.PedidoPeloPortal, null, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TipoDeAgendamento>> TiposNoPortalAsync(CancellationToken ct = default) =>
        (await PreferenciasAsync(ct, paraAlterar: false).ConfigureAwait(false)).TiposLiberadosNoPortal();

    // ═════════════ O lado do paciente (portal) ═════════════

    public Task<Resultado<PedidoNoPortal>> PedirAsync(Guid pacienteId, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            if (!await LigadoAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException("O pedido pelo portal está desligado pela clínica. Fale com a recepção.", "inicio");
            var paciente = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente && c.Ativa), ct)
                .ConfigureAwait(false) ?? throw new RegraVioladaException("O seu cadastro não está ativo. Fale com a recepção.", "paciente");
            var preferencias = await PreferenciasAsync(ct, paraAlterar: false).ConfigureAwait(false);
            if (!preferencias.TiposLiberadosNoPortal().Contains(tipo)) throw new RegraVioladaException("Este tipo de atendimento não está liberado no portal. Fale com a recepção.", "tipo");
            if (data < Hoje || data > Hoje.AddDays(RegrasDoPortal.DiasParaMarcar))
            {
                throw new RegraVioladaException($"Escolha um dia de hoje até {Hoje.AddDays(RegrasDoPortal.DiasParaMarcar):dd/MM/yyyy}.", "data");
            }

            // v91: o horário da clínica; quem atende por ordem de chegada não abre pelo portal.
            var agenda = await Dados.ExisteAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == profissionalId && a.PorOrdemDeChegada), ct).ConfigureAwait(false)
                ? null : await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
            var profissional = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId && p.Ativo).Select(p => p.Nome), ct).ConfigureAwait(false);
            if (agenda is null || profissional is null) throw new RegraVioladaException("Este profissional não tem agenda aberta pelo portal. Escolha outro.", "profissional");

            await ConferirLimitesAsync(pacienteId, profissionalId, profissional, data, ct).ConfigureAwait(false);

            // O horário tem de estar livre AGORA (a reserva de outro pedido também ocupa).
            var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
            var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
            var livres = RegrasDaAgenda.HorariosLivres(agenda, data, doDia, bloqueios, Feriado(data), AgoraNaClinica);
            if (!livres.Any(h => h.Inicio == inicio)) throw new RegraVioladaException("Este horário acabou de ser ocupado. Escolha outro.", "inicio");

            var pedido = PedidoDeAgendamento.Criar(pacienteId, profissionalId, tipo, data, inicio, agenda.DuracaoEmMinutos, preferencias.HorasDeReservaDoPortal,
                RegrasDoPortal.AutorDoPortal, Agora);
            Dados.Adicionar(pedido);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pedido.criado", nameof(PedidoDeAgendamento), pedido.Id,
                $"Pedido de {Agendamento.Rotulo(tipo).ToLowerInvariant()} de {paciente.Nome} com {profissional} em {data:dd/MM/yyyy} às {inicio:HH\\:mm}; reservado até {Formatar(pedido.ExpiraEm)}",
                null, DoPortal, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await AvisarAsync(pedido, ct).ConfigureAwait(false);
            return NoPortal(pedido, profissional, null, Agora);
        }, ct);

    public async Task<IReadOnlyList<PedidoNoPortal>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeAgendamento>().Where(p => p.PacienteId == pacienteId), ct).ConfigureAwait(false);
        var nomes = await NomesAsync(pedidos.Select(p => p.ProfissionalId).Concat(pedidos.Where(p => p.ProfissionalPropostoId != null).Select(p => p.ProfissionalPropostoId!.Value)), ct)
            .ConfigureAwait(false);
        var agora = Agora;
        return pedidos.Select(p => NoPortal(p, nomes.GetValueOrDefault(p.ProfissionalId, "o profissional"),
                p.ProfissionalPropostoId is { } pp ? nomes.GetValueOrDefault(pp, "o profissional") : null, agora))
            .OrderByDescending(p => p.Aberto).ThenByDescending(p => p.CriadoEm).ToList();
    }

    public Task<Resultado<PedidoNoPortal>> ResponderPropostaAsync(Guid pacienteId, Guid pedidoId, bool aceita, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            var pedido = await Dados.PrimeiroAsync(Dados.Consultar<PedidoDeAgendamento>().Where(p => p.Id == pedidoId && p.PacienteId == pacienteId), ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Pedido não encontrado. Recarregue a página.", "pedido");
            if (pedido.Situacao != SituacaoDoPedidoDoPortal.Proposto) throw new RegraVioladaException("Esta proposta já foi respondida. Recarregue a página.", "pedido");
            var paciente = await NomeDoPacienteAsync(pacienteId, ct).ConfigureAwait(false);
            if (aceita)
            {
                var marcado = await MarcarAsync(pedido, pedido.ProfissionalPropostoId!.Value, pedido.TipoProposto!.Value, pedido.DataProposta!.Value, pedido.InicioProposto!.Value,
                    DoPortal, ct).ConfigureAwait(false);
                pedido.AceitarProposta(marcado.Id, Agora);
                Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pedido.proposta-aceita", nameof(PedidoDeAgendamento), pedido.Id,
                    $"{paciente} aceitou a proposta: {pedido.DataProposta:dd/MM/yyyy} às {pedido.InicioProposto:HH\\:mm}", null, DoPortal, Agora));
            }
            else
            {
                pedido.RecusarProposta(Agora);
                Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pedido.proposta-recusada", nameof(PedidoDeAgendamento), pedido.Id,
                    $"{paciente} recusou a proposta de {pedido.DataProposta:dd/MM/yyyy} às {pedido.InicioProposto:HH\\:mm}; o horário voltou a ficar livre", null, DoPortal, Agora));
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            var nomes = await NomesAsync([pedido.ProfissionalId, pedido.ProfissionalPropostoId!.Value], ct).ConfigureAwait(false);
            return NoPortal(pedido, nomes.GetValueOrDefault(pedido.ProfissionalId, "o profissional"), nomes.GetValueOrDefault(pedido.ProfissionalPropostoId!.Value), Agora);
        }, ct);

    // ═════════════ O lado da recepção ═════════════

    public async Task<PainelDosPedidos> PainelAsync(bool soAbertos = false, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var agora = Agora;
        var desde = Hoje.AddDays(-30);
        var q = Dados.Ler<PedidoDeAgendamento>().Where(p => p.Data >= desde || p.Situacao == SituacaoDoPedidoDoPortal.Pendente || p.Situacao == SituacaoDoPedidoDoPortal.Proposto);
        var lista = await NaRecepcaoAsync(q, ct).ConfigureAwait(false);
        if (soAbertos) lista = lista.Where(p => p.Estado is SituacaoDoPedidoDoPortal.Pendente or SituacaoDoPedidoDoPortal.Proposto).ToList();
        var ordenada = lista
            .OrderBy(p => p.Estado switch { SituacaoDoPedidoDoPortal.Pendente => 0, SituacaoDoPedidoDoPortal.Proposto => 1, _ => 2 })
            .ThenBy(p => p.EsperaARecepcao ? p.ExpiraEm : DateTimeOffset.MaxValue)
            .ThenByDescending(p => p.CriadoEm)
            .ToList();
        var preferencias = await PreferenciasAsync(ct, paraAlterar: false).ConfigureAwait(false);
        return new PainelDosPedidos(ordenada, ordenada.Count(p => p.EsperaARecepcao && p.ExpiraEm > agora), PedidoDeAgendamento.HorasValidas(preferencias.HorasDeReservaDoPortal));
    }

    public async Task<int> EsperamARecepcaoAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver)) return 0;
        var agora = Agora;
        return await Dados.ContarAsync(Dados.Ler<PedidoDeAgendamento>().Where(p => p.Situacao == SituacaoDoPedidoDoPortal.Pendente && p.ExpiraEm > agora), ct)
            .ConfigureAwait(false);
    }

    public async Task<PedidoNaRecepcao?> PedidoAsync(Guid pedidoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return (await NaRecepcaoAsync(Dados.Ler<PedidoDeAgendamento>().Where(p => p.Id == pedidoId), ct).ConfigureAwait(false)).FirstOrDefault();
    }

    public Task<Resultado<Guid>> AceitarAsync(Guid pedidoId, Guid? profissionalId = null, TipoDeAgendamento? tipo = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var pedido = await PedidoParaResponderAsync(pedidoId, ct).ConfigureAwait(false);
            var prof = profissionalId ?? pedido.ProfissionalId;
            var tp = tipo ?? pedido.Tipo;
            var marcado = await MarcarAsync(pedido, prof, tp, pedido.Data, pedido.Inicio, Autor, ct).ConfigureAwait(false);
            pedido.Aceitar(marcado.Id, Autor, Agora);
            var troca = prof != pedido.ProfissionalId || tp != pedido.Tipo ? " (com troca de profissional ou tipo)" : string.Empty;
            Auditar("portal.pedido.aceito", nameof(PedidoDeAgendamento), pedido.Id,
                $"Pedido do portal aceito{troca}: {Agendamento.Rotulo(tp).ToLowerInvariant()} em {pedido.Data:dd/MM/yyyy} às {pedido.Inicio:HH\\:mm}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await AvisarAsync(pedido, ct).ConfigureAwait(false);
            return marcado.Id;
        }, ct);

    public Task<Resultado> RecusarAsync(Guid pedidoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var pedido = await PedidoParaResponderAsync(pedidoId, ct).ConfigureAwait(false);
            pedido.Recusar(motivo, Autor, Agora);
            Auditar("portal.pedido.recusado", nameof(PedidoDeAgendamento), pedido.Id,
                $"Pedido do portal de {pedido.Data:dd/MM/yyyy} às {pedido.Inicio:HH\\:mm} recusado; o horário voltou a ficar livre", pedido.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await AvisarAsync(pedido, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> ProporAsync(Guid pedidoId, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, string? recado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var pedido = await PedidoParaResponderAsync(pedidoId, ct).ConfigureAwait(false);
            if (data < Hoje || data > Hoje.AddDays(RegrasDoPortal.DiasParaMarcar))
            {
                throw new RegraVioladaException($"Proponha um dia de hoje até {Hoje.AddDays(RegrasDoPortal.DiasParaMarcar):dd/MM/yyyy}.", "data");
            }

            var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
            // A proposta reserva o novo horário: ele tem de estar livre (a reserva do próprio pedido não conta, porque sai).
            var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
            var bloqueios = await BloqueiosAtivosAsync(data, data, ct, ignorarPedido: pedido.Id).ConfigureAwait(false);
            var duracao = agenda?.DuracaoEmMinutos ?? 30;
            RegrasDaAgenda.Conferir(new HorarioPedido(profissionalId, data, inicio, duracao, false), agenda, doDia, bloqueios, Feriado(data), AgoraNaClinica);
            var preferencias = await PreferenciasAsync(ct, paraAlterar: false).ConfigureAwait(false);
            pedido.Propor(profissionalId, tipo, data, inicio, duracao, recado, preferencias.HorasDeReservaDoPortal, Autor, Agora);
            Auditar("portal.pedido.proposto", nameof(PedidoDeAgendamento), pedido.Id,
                $"Proposta ao paciente: {Agendamento.Rotulo(tipo).ToLowerInvariant()} em {data:dd/MM/yyyy} às {inicio:HH\\:mm}; reservado até {Formatar(pedido.ExpiraEm)}", pedido.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            await AvisarAsync(pedido, ct).ConfigureAwait(false);
        }, ct);

    public async Task<PreferenciasDoPortal> PreferenciasAsync(CancellationToken ct = default)
    {
        var p = await PreferenciasAsync(ct, paraAlterar: false).ConfigureAwait(false);
        return new PreferenciasDoPortal(PedidoDeAgendamento.HorasValidas(p.HorasDeReservaDoPortal), p.TiposLiberadosNoPortal());
    }

    public Task<Resultado> DefinirPreferenciasAsync(int horasDeReserva, IReadOnlyCollection<TipoDeAgendamento> tipos, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(tipos);
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PreferenciasDaRecepcao>().Where(x => x.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false);
            var nova = p is null;
            p ??= PreferenciasDaRecepcao.Padrao();
            var antes = $"{PedidoDeAgendamento.HorasValidas(p.HorasDeReservaDoPortal)} h; {string.Join(", ", p.TiposLiberadosNoPortal().Select(Agendamento.Rotulo))}";
            p.DefinirPortal(horasDeReserva, tipos, Autor, Agora);
            if (nova) Dados.Adicionar(p);
            Auditar("portal.pedido.configuracao", nameof(PreferenciasDaRecepcao), p.Id,
                $"Pedido pelo portal: reserva de {horasDeReserva} h; tipos {string.Join(", ", p.TiposLiberadosNoPortal().Select(Agendamento.Rotulo))}", $"Antes: {antes}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<int> ExpirarVencidosAsync(CancellationToken ct = default)
    {
        var agora = Agora;
        var vencidos = await Dados.ListarAsync(Dados.Consultar<PedidoDeAgendamento>()
            .Where(p => (p.Situacao == SituacaoDoPedidoDoPortal.Pendente || p.Situacao == SituacaoDoPedidoDoPortal.Proposto) && p.ExpiraEm <= agora), ct).ConfigureAwait(false);
        var expirados = new List<PedidoDeAgendamento>();
        foreach (var p in vencidos)
        {
            var era = p.Situacao;
            if (!p.Expirar(agora)) continue;
            expirados.Add(p);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pedido.expirado", nameof(PedidoDeAgendamento), p.Id,
                era == SituacaoDoPedidoDoPortal.Proposto
                    ? $"A proposta de {p.DataProposta:dd/MM/yyyy} às {p.InicioProposto:HH\\:mm} expirou sem resposta do paciente; o horário voltou a ficar livre"
                    : $"O pedido de {p.Data:dd/MM/yyyy} às {p.Inicio:HH\\:mm} expirou sem resposta da clínica; o horário voltou a ficar livre", null, DoSistema, agora));
        }

        if (expirados.Count == 0) return 0;
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        foreach (var p in expirados) await AvisarAsync(p, ct).ConfigureAwait(false);
        return expirados.Count;
    }

    // ═════════════ Por dentro ═════════════

    /// <summary>
    /// O pedido vira o agendamento, pelo mesmo caminho da marcação do portal: confere a grade, o conflito e os bloqueios (sem a
    /// reserva do próprio pedido), marca como particular e alinha a conta prevista (ContaDoAgendamento), tudo no mesmo salvamento.
    /// </summary>
    private async Task<Agendamento> MarcarAsync(PedidoDeAgendamento pedido, Guid profissionalId, TipoDeAgendamento tipo, DateOnly data, TimeOnly inicio, Autor autor,
        CancellationToken ct)
    {
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        var consulta = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == profissionalId).Select(a => a.ProcedimentoDaConsulta), ct).ConfigureAwait(false);
        var ativo = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => (bool?)p.Ativo), ct).ConfigureAwait(false);
        if (ativo != true) throw new RegraVioladaException("Este profissional está desativado: escolha outro.", "profissional");
        var duracao = (int)(pedido.Fim - pedido.Inicio).TotalMinutes; // v91: a duração que o pedido reservou
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct, ignorarPedido: pedido.Id).ConfigureAwait(false);
        RegrasDaAgenda.Conferir(new HorarioPedido(profissionalId, data, inicio, duracao, false), agenda, doDia, bloqueios, Feriado(data), AgoraNaClinica);
        var marcado = Agendamento.Marcar(pedido.PacienteId, profissionalId, data, inicio, duracao, tipo, null, false,
            tipo == TipoDeAgendamento.Consulta ? consulta : null, "Pedido pelo portal do paciente", autor, Agora);
        Dados.Adicionar(marcado);
        await ContaDoAgendamento.AlinharAsync(Dados, marcado, autor, Agora, Hoje,
            (acao, entidade, id, resumo, motivo) => Dados.Adicionar(RegistroDeAuditoria.Novo(acao, entidade, id, resumo, motivo, autor, Agora)), ct).ConfigureAwait(false);
        return marcado;
    }

    /// <summary>
    /// As regras de antes continuam (dono): até 60 dias à frente, até 3 em aberto pelo portal (agendamentos do portal e pedidos
    /// abertos contam juntos) e um por dia com o mesmo profissional.
    /// </summary>
    private async Task ConferirLimitesAsync(Guid pacienteId, Guid profissionalId, string profissional, DateOnly data, CancellationToken ct)
    {
        var agora = Agora;
        var hoje = Hoje;
        var abertos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Data >= hoje
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false);
        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeAgendamento>().Where(p => p.PacienteId == pacienteId), ct).ConfigureAwait(false);
        var pedidosAbertos = pedidos.Where(p => p.Aberto(agora)).ToList();
        var doPortal = pedidos.Where(p => p.AgendamentoId != null).Select(p => p.AgendamentoId!.Value).ToHashSet();
        if (abertos.Any(a => a.ProfissionalId == profissionalId && a.Data == data)
            || pedidosAbertos.Any(p => p.Reserva(agora) is { } r && r.ProfissionalId == profissionalId && r.Data == data))
        {
            throw new RegraVioladaException($"Você já tem horário ou pedido com {profissional} neste dia. Veja em Consultas.", "data");
        }

        var emAberto = abertos.Count(a => a.CriadoPorNome == RegrasDoPortal.AutorDoPortal || doPortal.Contains(a.Id)) + pedidosAbertos.Count;
        if (emAberto >= RegrasDoPortal.MarcacoesAbertasNoPortal)
        {
            throw new RegraVioladaException(
                $"Você já tem {RegrasDoPortal.MarcacoesAbertasNoPortal} consultas ou pedidos em aberto pelo portal. Para outro, fale com a recepção.", "data");
        }
    }

    private async Task<PedidoDeAgendamento> PedidoParaResponderAsync(Guid pedidoId, CancellationToken ct)
    {
        var pedido = await ObterAsync(Dados.Consultar<PedidoDeAgendamento>().Where(p => p.Id == pedidoId), "Pedido não encontrado: recarregue a lista.", "pedido", ct)
            .ConfigureAwait(false);
        if (pedido.Situacao == SituacaoDoPedidoDoPortal.Pendente && pedido.ExpiraEm <= Agora)
        {
            throw new RegraVioladaException("Este pedido expirou: o horário voltou a ficar livre. Fale com o paciente se ainda quiser marcar.", "situacao");
        }

        pedido.ConferirQueEsperaARecepcao(Agora);
        return pedido;
    }

    private async Task<List<PedidoNaRecepcao>> NaRecepcaoAsync(IQueryable<PedidoDeAgendamento> q, CancellationToken ct)
    {
        var linhas = await Dados.ListarAsync(
            from p in q
            join c in Dados.Ler<Contraparte>() on p.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { P = p, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone, c.Email, Consente = c.Consentimento.WhatsApp }, ct).ConfigureAwait(false);
        var nomes = await NomesAsync(linhas.Select(l => l.P.ProfissionalId).Concat(linhas.Where(l => l.P.ProfissionalPropostoId != null).Select(l => l.P.ProfissionalPropostoId!.Value)), ct)
            .ConfigureAwait(false);
        var agora = Agora;
        return linhas.Select(l =>
        {
            var p = l.P;
            var proposta = p.ProfissionalPropostoId is { } pp
                ? new PropostaNaRecepcao(pp, nomes.GetValueOrDefault(pp, "Profissional"), p.TipoProposto!.Value, p.DataProposta!.Value, p.InicioProposto!.Value, p.FimProposto!.Value)
                : null;
            return new PedidoNaRecepcao(p.Id, p.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Telefone, l.Email, l.Consente, p.ProfissionalId,
                nomes.GetValueOrDefault(p.ProfissionalId, "Profissional"), p.Tipo, p.Data, p.Inicio, p.Fim, Estado(p, agora), p.CriadoEm, p.ExpiraEm, p.Motivo, proposta,
                p.AgendamentoId, p.RespondidoPorNome, p.RespondidoEm);
        }).ToList();
    }

    /// <summary>O estado que a tela mostra: aberto com o prazo vencido já é "Expirou", antes mesmo de a tarefa gravar.</summary>
    private static SituacaoDoPedidoDoPortal Estado(PedidoDeAgendamento p, DateTimeOffset agora) =>
        p.Situacao is SituacaoDoPedidoDoPortal.Pendente or SituacaoDoPedidoDoPortal.Proposto && p.ExpiraEm <= agora ? SituacaoDoPedidoDoPortal.Expirado : p.Situacao;

    private static PedidoNoPortal NoPortal(PedidoDeAgendamento p, string profissional, string? profissionalProposto, DateTimeOffset agora)
    {
        var estado = Estado(p, agora);
        var proposta = p.DataProposta is { } dp && p.InicioProposto is { } ip
            ? new PropostaNoPortal(profissionalProposto ?? profissional, Agendamento.Rotulo(p.TipoProposto ?? p.Tipo), dp, ip)
            : null;
        return new PedidoNoPortal(p.Id, estado, PedidoDeAgendamento.RotuloNoPortal(estado), Agendamento.Rotulo(p.Tipo), profissional, p.Data, p.Inicio, p.CriadoEm,
            p.ExpiraEm, p.Motivo, proposta, p.AgendamentoId);
    }

    /// <summary>Avisa o paciente depois de gravar (o aviso nunca desfaz o ato) e guarda na trilha o que aconteceu.</summary>
    private async Task AvisarAsync(PedidoDeAgendamento p, CancellationToken ct)
    {
        if (aviso is null) return;
        var l = await Dados.PrimeiroAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Id == p.PacienteId)
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Email, c.Telefone, Consente = c.Consentimento.WhatsApp }, ct).ConfigureAwait(false);
        if (l is null) return;
        var (prof, data, inicio) = p.Situacao == SituacaoDoPedidoDoPortal.Proposto
            ? (p.ProfissionalPropostoId!.Value, p.DataProposta!.Value, p.InicioProposto!.Value)
            : (p.ProfissionalId, p.Data, p.Inicio);
        var nome = (await NomesAsync([prof], ct).ConfigureAwait(false)).GetValueOrDefault(prof, "o profissional");
        string resumo;
        try
        {
            resumo = await aviso.AvisarAsync(new AvisoDoPedido(p.Id, p.PacienteId, Paciente.NomeParaChamar(l.Nome, l.NomeSocial), l.Email,
                TelefoneCelular.Normalizar(l.Telefone), l.Consente, p.Situacao, nome, data, inicio, p.Motivo), ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // o aviso que falha não desfaz o pedido: fica na trilha como "não sei", e o estado segue no portal
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            resumo = $"Aviso não confirmado ({ex.GetType().Name}); o estado aparece no portal. Não reenviamos sozinhos.";
        }

        Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pedido.aviso", nameof(PedidoDeAgendamento), p.Id,
            $"{PedidoDeAgendamento.RotuloNoPortal(p.Situacao)}: {resumo}", null, DoSistema, Agora));
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
    }

    private async Task<Dictionary<Guid, string>> NomesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];
        return (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => lista.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
    }

    private async Task<string> NomeDoPacienteAsync(Guid pacienteId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";

    /// <summary>O caso de uso do lado do paciente: sem permissão da equipe, com a mesma tradução de regra e de conflito para a frase.</summary>
    private async Task<Resultado<T>> NoPortalAsync<T>(Func<Task<T>> acao, CancellationToken ct)
    {
        try
        {
            return Resultado.Ok(await acao().ConfigureAwait(false));
        }
        catch (RegrasVioladasException e) when (e.Erros.Count > 0)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Erros);
        }
        catch (RegraVioladaException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, e.Campo);
        }
        catch (GravacaoConcorrenteException)
        {
            Dados.Descartar();
            return Resultado.Falha<T>("A clínica acabou de mexer neste pedido. Recarregue a página e confira.", null, MotivoDaFalha.Conflito);
        }
        catch (RegistroRepetidoException)
        {
            Dados.Descartar();
            return Resultado.Falha<T>("Este horário acabou de ser ocupado. Escolha outro.", "inicio", MotivoDaFalha.Conflito);
        }
    }

    private static string Formatar(DateTimeOffset quando) =>
        TimeZoneInfo.ConvertTime(quando, Fuso).ToString("dd/MM 'às' HH:mm", PtBr);

    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
}
