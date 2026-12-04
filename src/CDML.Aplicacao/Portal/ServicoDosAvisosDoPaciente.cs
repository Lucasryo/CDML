using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// v111: o dia da consulta pelo celular do paciente. "Cheguei" e "Vou me atrasar" gravam um AVISO (<see cref="AvisoDoPaciente"/>)
/// que a Recepção do dia mostra como selo na linha: o agendamento não muda, e a chegada continua sendo registrada pela recepção, no
/// fluxo de sempre (conferência, pagamento). "Confirmar presença" usa a confirmação que a agenda já tem. "Sua vez" lê a mesma ordem
/// sugerida da fila da recepção e o atraso previsto do imprevisto do profissional. Toda consulta do lado do paciente filtra pelo
/// paciente da sessão: a consulta de outro responde como se não existisse.
/// </summary>
public sealed class ServicoDosAvisosDoPaciente(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IServicoDeRecursos? recursos = null, AvisosDaAgenda? avisosDaAgenda = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDosAvisosDoPaciente
{
    public const string FraseNaoEncontrada = "Consulta não encontrada. Recarregue a página.";
    public const string FraseForaDaJanela = "O aviso de chegada vale de 60 minutos antes até o horário da consulta. Fale com a recepção.";
    public const string FraseDesligado = "Esta função está desligada pela clínica. Fale com a recepção.";

    /// <summary>Quem assina a confirmação e a trilha quando o ato é do paciente, pelo portal.</summary>
    public static readonly Autor PeloPaciente = new(null, "Paciente, pelo portal");

    private const int MaximoDeCartoes = 3;

    // ═════════════ O lado do paciente (portal) ═════════════

    public async Task<IReadOnlyList<ConsultaComAcoesNoPortal>> ConsultasComAcoesAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var chegueiLigado = await LigadoNoPortalAsync(RecursosDoPortalChegada.Cheguei, ct).ConfigureAwait(false);
        var atrasoLigado = await LigadoNoPortalAsync(RecursosDoPortalChegada.ConfirmarEAtraso, ct).ConfigureAwait(false);
        var vezLigada = await LigadoNoPortalAsync(RecursosDoPortalChegada.SuaVez, ct).ConfigureAwait(false);
        if (!chegueiLigado && !atrasoLigado && !vezLigada) return [];

        var hoje = Hoje;
        var agora = AgoraNaClinica;
        var linhas = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Data >= hoje
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado || a.Situacao == SituacaoDoAgendamento.Chegou))
            join p in Dados.Ler<ProfissionalDaClinica>() on a.ProfissionalId equals p.Id
            select new { A = a, Profissional = p.Nome }, ct).ConfigureAwait(false);
        if (linhas.Count == 0) return [];

        var ids = linhas.Select(l => l.A.Id).ToList();
        var avisos = (await Dados.ListarAsync(Dados.Ler<AvisoDoPaciente>().Where(v => v.PacienteId == pacienteId && ids.Contains(v.AgendamentoId)), ct).ConfigureAwait(false))
            .GroupBy(v => v.AgendamentoId).ToDictionary(g => g.Key, g => g.First());

        var lista = new List<ConsultaComAcoesNoPortal>();
        foreach (var l in linhas.OrderBy(l => l.A.Data).ThenBy(l => l.A.Inicio))
        {
            var a = l.A;
            avisos.TryGetValue(a.Id, out var aviso);
            // O aviso só vale para o dia do horário: remarcado para outro dia, o aviso antigo não conta e o botão volta.
            var avisouChegada = aviso?.ChegadaNoDia(a.Data);
            var naClinica = a.Situacao == SituacaoDoAgendamento.Chegou;
            // A vez é lida só para a consulta de HOJE com a chegada registrada (uma, na prática): não é uma leitura por linha da lista.
            var vez = vezLigada && naClinica && a.Data == hoje ? await VezAsync(a, ct).ConfigureAwait(false) : null;
            var consulta = new ConsultaComAcoesNoPortal(a.Id, a.Data, a.Inicio, l.Profissional, Agendamento.Rotulo(a.Tipo), a.Data == hoje,
                a.Situacao == SituacaoDoAgendamento.Confirmado,
                atrasoLigado && RegrasDoAvisoDoPaciente.PodeConfirmar(a.Data, a.Inicio, a.Situacao, a.SemHorario, agora),
                chegueiLigado && avisouChegada is null && RegrasDoAvisoDoPaciente.PodeAvisarChegada(a.Data, a.Inicio, a.Situacao, a.SemHorario, agora),
                chegueiLigado && !naClinica ? avisouChegada : null,
                atrasoLigado && avisouChegada is null && RegrasDoAvisoDoPaciente.PodeAvisarAtraso(a.Data, a.Inicio, a.Situacao, a.SemHorario, agora),
                atrasoLigado && !naClinica && avisouChegada is null ? aviso?.AtrasoNoDia(a.Data) : null,
                naClinica, vez);
            if (consulta.TemOQueMostrar) lista.Add(consulta);
            if (lista.Count == MaximoDeCartoes) break;
        }

        return lista;
    }

    public Task<Resultado> AvisarChegadaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            await ExigirLigadoAsync(RecursosDoPortalChegada.Cheguei, ct).ConfigureAwait(false);
            var a = await DoPacienteAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            if (a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido)
            {
                throw new RegraVioladaException("A recepção já registrou a sua chegada.", "consulta");
            }

            if (!RegrasDoAvisoDoPaciente.PodeAvisarChegada(a.Data, a.Inicio, a.Situacao, a.SemHorario, AgoraNaClinica))
            {
                throw new RegraVioladaException(FraseForaDaJanela, "consulta");
            }

            var aviso = await AvisoAsync(a, ct).ConfigureAwait(false);
            aviso.AvisarChegada(Agora, a.Data);
            var paciente = await NomeDoPacienteAsync(pacienteId, ct).ConfigureAwait(false);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.aviso-de-chegada", nameof(Agendamento), a.Id,
                $"{paciente} avisou pelo portal que chegou às {Agora:HH\\:mm} (horário das {a.Inicio:HH\\:mm}); a recepção confirma a chegada", null, PeloPaciente, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            Publicar(a);
        }, ct);

    public Task<Resultado> AvisarAtrasoAsync(Guid pacienteId, Guid agendamentoId, int minutos, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            await ExigirLigadoAsync(RecursosDoPortalChegada.ConfirmarEAtraso, ct).ConfigureAwait(false);
            var a = await DoPacienteAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            if (!RegrasDoAvisoDoPaciente.AtrasosPossiveis.Contains(minutos)) throw new RegraVioladaException("Escolha 10, 20 ou 30 minutos.", "atraso");
            if (!RegrasDoAvisoDoPaciente.PodeAvisarAtraso(a.Data, a.Inicio, a.Situacao, a.SemHorario, AgoraNaClinica))
            {
                throw new RegraVioladaException("O aviso de atraso vale só no dia da consulta, até 30 minutos depois do horário. Fale com a recepção.", "atraso");
            }

            var aviso = await AvisoAsync(a, ct).ConfigureAwait(false);
            // Os mesmos minutos de antes: nada mudou, nada a gravar, a auditar nem a avisar à recepção.
            if (!aviso.AvisarAtraso(minutos, Agora, a.Data)) return;
            var paciente = await NomeDoPacienteAsync(pacienteId, ct).ConfigureAwait(false);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.aviso-de-atraso", nameof(Agendamento), a.Id,
                $"{paciente} avisou pelo portal que vai se atrasar {minutos} min (horário das {a.Inicio:HH\\:mm}); o horário não mudou", null, PeloPaciente, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            Publicar(a);
        }, ct);

    public Task<Resultado> ConfirmarPresencaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            await ExigirLigadoAsync(RecursosDoPortalChegada.ConfirmarEAtraso, ct).ConfigureAwait(false);
            var a = await DoPacienteAsync(pacienteId, agendamentoId, ct, paraAlterar: true).ConfigureAwait(false);
            if (a.Situacao == SituacaoDoAgendamento.Agendado && !RegrasDoAvisoDoPaciente.PodeConfirmar(a.Data, a.Inicio, a.Situacao, a.SemHorario, AgoraNaClinica))
            {
                throw new RegraVioladaException("O horário desta consulta já passou. Fale com a recepção.", "consulta");
            }

            // A mesma confirmação da agenda (a regra e as frases são do Agendamento); o paciente assina.
            a.Confirmar(PeloPaciente, Agora);
            Dados.Adicionar(RegistroDeAuditoria.Novo("agenda.confirmado", nameof(Agendamento), a.Id,
                $"Presença confirmada pelo paciente, pelo portal, para {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", null, PeloPaciente, Agora));
            // v104: marcado antes do preço, a conta prevista nasce na confirmação (a regra única ContaDoAgendamento), como no WhatsApp.
            await ContaDoAgendamento.AlinharAsync(Dados, a, PeloPaciente, Agora, Hoje, (acao, entidade, id, resumo, motivo) =>
                Dados.Adicionar(RegistroDeAuditoria.Novo(acao, entidade, id, resumo, motivo, PeloPaciente, Agora)), ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            Publicar(a);
        }, ct);

    public async Task<bool> TemPresencaConfirmadaAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var hoje = Hoje;
        var nome = PeloPaciente.Nome;
        return await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Data >= hoje
            && a.Situacao == SituacaoDoAgendamento.Confirmado && a.ConfirmadoPorNome == nome), ct).ConfigureAwait(false);
    }

    // ═════════════ O lado da recepção ═════════════

    public async Task<IReadOnlyList<AvisoDoPacienteNaRecepcao>> DoDiaNaRecepcaoAsync(DateOnly dia, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var chegada = await RecursoNoMotor.LigadoAsync(recursos, RecursosDoPortalChegada.Cheguei, ct).ConfigureAwait(false);
        var atraso = await RecursoNoMotor.LigadoAsync(recursos, RecursosDoPortalChegada.ConfirmarEAtraso, ct).ConfigureAwait(false);
        if (!chegada && !atraso) return [];

        // Só de quem ainda não teve a chegada registrada: depois dela, o aviso já cumpriu o papel e o selo sai da linha.
        var linhas = await Dados.ListarAsync(
            from v in Dados.Ler<AvisoDoPaciente>()
            join a in Dados.Ler<Agendamento>().Where(a => a.Data == dia && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
                on v.AgendamentoId equals a.Id
            join c in Dados.Ler<Contraparte>() on a.PacienteId equals c.Id
            select new { v.AgendamentoId, c.Nome, v.ChegadaAvisadaEm, v.AtrasoEmMinutos, v.AtrasoAvisadoEm, a.Data }, ct).ConfigureAwait(false);
        return linhas
            // O aviso dado para outro dia (antes de remarcar) não vale no dia novo: nem selo de chegada nem de atraso.
            .Select(l => new { l.AgendamentoId, l.Nome, Chegada = RegrasDoAvisoDoPaciente.NoDia(l.ChegadaAvisadaEm, l.Data) ? l.ChegadaAvisadaEm : null,
                Atraso = RegrasDoAvisoDoPaciente.NoDia(l.AtrasoAvisadoEm, l.Data) ? l.AtrasoEmMinutos : null })
            .Select(l => new AvisoDoPacienteNaRecepcao(l.AgendamentoId, l.Nome, chegada ? l.Chegada : null, atraso && l.Chegada is null ? l.Atraso : null))
            .Where(l => l.ChegadaAvisadaEm is not null || l.AtrasoEmMinutos is not null)
            .ToList();
    }

    // ═════════════ Apoio ═════════════

    /// <summary>
    /// A vez de quem já chegou: os que esperam o MESMO profissional hoje (sem nome, só ordem e duração), o que falta do atendimento em
    /// curso e o atraso previsto do imprevisto aberto do profissional. A conta é de <see cref="RegrasDoAvisoDoPaciente.Vez"/>.
    /// </summary>
    private async Task<VezEstimada?> VezAsync(Agendamento meu, CancellationToken ct)
    {
        var hoje = Hoje;
        var doProfissional = await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == meu.ProfissionalId && a.Data == hoje
                && (a.Situacao == SituacaoDoAgendamento.Chegou || a.Situacao == SituacaoDoAgendamento.EmAtendimento))
            join f in Dados.Ler<Paciente>() on a.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new
            {
                a.Id, a.Situacao, a.ChegouEm, a.Inicio, a.DuracaoEmMinutos, a.SemHorario, a.Prioridade, a.AtendimentoIniciadoEm,
                Nascimento = f == null ? null : f.DataDeNascimento,
            }, ct).ConfigureAwait(false);
        var esperando = doProfissional.Where(a => a.Situacao == SituacaoDoAgendamento.Chegou && a.ChegouEm is not null)
            .Select(a => new EsperaParaAVez(a.Id, a.ChegouEm!.Value, a.Inicio, a.DuracaoEmMinutos, a.SemHorario, RegrasDaFila.Nivel(a.Nascimento, a.Prioridade, hoje)))
            .ToList();
        var agora = Agora;
        var restante = doProfissional.Where(a => a.Situacao == SituacaoDoAgendamento.EmAtendimento && a.AtendimentoIniciadoEm is not null)
            .Select(a => Math.Clamp(a.DuracaoEmMinutos - (int)(agora - a.AtendimentoIniciadoEm!.Value).TotalMinutes, 0, a.DuracaoEmMinutos))
            .DefaultIfEmpty(0).Max();
        var imprevistos = await Dados.ListarAsync(Dados.Ler<ImprevistoDoProfissional>()
            .Where(i => i.ProfissionalId == meu.ProfissionalId && i.Data == hoje && i.Situacao == SituacaoDoImprevisto.Aberto), ct).ConfigureAwait(false);
        var atraso = imprevistos.SelectMany(i => i.Afetados).Where(x => x.AgendamentoId == meu.Id).Select(x => x.AtrasoPrevisto).Max();
        return RegrasDoAvisoDoPaciente.Vez(meu.Id, esperando, restante, atraso, AgoraNaClinica);
    }

    /// <summary>A consulta, só se for do paciente da sessão. A de outro paciente e a que não existe respondem igual.</summary>
    private async Task<Agendamento> DoPacienteAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct, bool paraAlterar = false)
    {
        var q = paraAlterar ? Dados.Consultar<Agendamento>() : Dados.Ler<Agendamento>();
        return await Dados.PrimeiroAsync(q.Where(a => a.Id == agendamentoId && a.PacienteId == pacienteId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException(FraseNaoEncontrada, "consulta");
    }

    /// <summary>A linha de avisos da consulta (uma por agendamento): a que existe, para alterar, ou uma nova.</summary>
    private async Task<AvisoDoPaciente> AvisoAsync(Agendamento a, CancellationToken ct)
    {
        var aviso = await Dados.PrimeiroAsync(Dados.Consultar<AvisoDoPaciente>().Where(v => v.AgendamentoId == a.Id), ct).ConfigureAwait(false);
        if (aviso is not null) return aviso;
        aviso = AvisoDoPaciente.Novo(a.Id, a.PacienteId, Agora);
        Dados.Adicionar(aviso);
        return aviso;
    }

    private async Task<string> NomeDoPacienteAsync(Guid pacienteId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";

    /// <summary>A Recepção do dia aberta relê na hora (o mesmo aviso das mudanças da agenda): o selo aparece sem recarregar.</summary>
    private void Publicar(Agendamento a) => avisosDaAgenda?.Publicar([new MudancaNaAgenda(a.Data, a.ProfissionalId)]);

    /// <summary>O paciente não é usuário da equipe: vale o ambiente e o padrão do recurso (como no pedido pelo portal).</summary>
    private async Task<bool> LigadoNoPortalAsync(string chave, CancellationToken ct)
    {
        if (recursos is null) return true;
        try
        {
            return await recursos.EstaLigadoParaAsync(chave, null, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // como no RecursoNoMotor: a leitura do recurso que falha vira o padrão (ligado); a regra da ação continua valendo
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
#pragma warning restore CA1031
    }

    private async Task ExigirLigadoAsync(string chave, CancellationToken ct)
    {
        if (!await LigadoNoPortalAsync(chave, ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligado, "consulta");
    }

    private async Task<Resultado> NoPortalAsync(Func<Task> acao, CancellationToken ct)
    {
        try
        {
            await acao().ConfigureAwait(false);
            return Resultado.Ok();
        }
        catch (RegraVioladaException e)
        {
            Dados.Descartar();
            return Resultado.Falha(e.Message, e.Campo);
        }
        catch (GravacaoConcorrenteException)
        {
            Dados.Descartar();
            return Resultado.Falha("A clínica acabou de mexer nesta consulta. Recarregue a página e confira.", null, MotivoDaFalha.Conflito);
        }
        catch (RegistroRepetidoException)
        {
            // Dois toques ao mesmo tempo: o índice único (um aviso por consulta) segurou o segundo.
            Dados.Descartar();
            return Resultado.Falha(RegrasDoAvisoDoPaciente.FraseJaAvisou, "consulta", MotivoDaFalha.Conflito);
        }
    }
}
