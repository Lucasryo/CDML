using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio.Teleconsulta;

/// <summary>
/// v115: a teleconsulta, num lugar só (docs/decisoes/teleconsulta.md). Desligada por padrão: sem o recurso ligado, nada é lido
/// nem gravado. O padrão seguro vale também na falha: se a leitura do recurso falha, a teleconsulta fica DESLIGADA (o contrário
/// do RecursoNoMotor, que assume ligado para recurso antigo). A sala é aberta pelo adaptador (<see cref="ISalaDeVideo"/>) só
/// quando alguém entra, e o que fica guardado é o nome aleatório da sala, nunca dado do paciente. Nada é gravado em vídeo.
/// </summary>
public sealed class ServicoDaTeleconsulta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ISalaDeVideo sala,
    ConfiguracaoDaTeleconsulta configuracao, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDaTeleconsulta
{
    public const string FraseDesligada = "A teleconsulta está desligada pela clínica.";
    public const string FraseNaoEncontrada = "Consulta não encontrada. Volte às suas consultas.";
    public const string FraseNaoETeleconsulta = "Esta consulta não é teleconsulta. Fale com a recepção.";
    public const string FraseEncerradaPeloProfissional = "Esta teleconsulta foi encerrada pelo profissional.";

    public const string FraseSemAceite = "Antes de entrar, leia e aceite a teleconsulta.";
    public const string FraseEncerrada = "O horário desta teleconsulta já passou. Fale com a recepção.";
    public const string FraseSalaNaoPronta = "A sala ainda não está pronta. Fale com a recepção.";
    public const string FraseSemLink = "Cole o link da sala no horário, na agenda, antes de abrir.";
    public const string FraseSoOProfissional = "Só o profissional do horário abre a sala.";
    public const string FraseNaoSei = "Não consegui falar com o servidor de vídeo. Tente de novo em instantes.";
    public const string NomeDoPaciente = "Paciente";

    private static readonly Autor DoPortal = new(null, RegrasDoPortal.AutorDoPortal);

    private static readonly SituacaoDoAgendamento[] QueEntram =
        [SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.EmAtendimento];

    public Task<bool> LigadaAsync(CancellationToken ct = default) => LigadoParaAsync(Usuario.Id, ct);

    /// <summary>No portal não há usuário da equipe: vale o ambiente e o padrão (desligado).</summary>
    private Task<bool> LigadaNoPortalAsync(CancellationToken ct) => LigadoParaAsync(null, ct);

    private async Task<bool> LigadoParaAsync(Guid? usuarioId, CancellationToken ct)
    {
        if (recursos is null) return CatalogoDeRecursos.Achar(RecursosDaTeleconsulta.Teleconsulta)?.LigadoPorPadrao ?? false;
        try
        {
            return await recursos.EstaLigadoParaAsync(RecursosDaTeleconsulta.Teleconsulta, usuarioId, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // a leitura do recurso falhou: a teleconsulta fica desligada (padrão seguro), nunca aparece pela metade
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
#pragma warning restore CA1031
    }

    // ═════════════ Recepção: o detalhe do horário ═════════════

    public async Task<TeleconsultaNoHorario?> DoHorarioAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.Agendar)) return null;
        if (!await LigadaAsync(ct).ConfigureAwait(false)) return null;
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId && !x.SemHorario)
            .Select(x => new { x.Id, x.Situacao }), ct).ConfigureAwait(false);
        if (a is null) return null;
        var t = await Dados.PrimeiroAsync(Dados.Ler<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
        var pode = Usuario.Pode(PermissoesDaRecepcao.Agendar) && a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado;
        var ativa = t is { Ativa: true };
        return new TeleconsultaNoHorario(a.Id, ativa, pode, sala.PedeLinkExterno, pode && ativa ? t!.LinkExterno : null, ativa ? t!.AceiteValendoEm : null,
            sala.Configurada ? null : sala.Pendencia);
    }

    public Task<Resultado> MarcarAsync(Guid agendamentoId, bool teleconsulta, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            await ExigirLigadaAsync(ct).ConfigureAwait(false);
            var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId && !x.SemHorario), "Horário não encontrado. Recarregue a agenda.", "agendamento", ct)
                .ConfigureAwait(false);
            if (!a.Aberto) throw new RegraVioladaException("Só horário marcado ou confirmado muda de forma.", "agendamento");
            var t = await Dados.PrimeiroAsync(Dados.Consultar<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
            if (teleconsulta)
            {
                if (t is { Ativa: true }) return;
                if (t is null)
                {
                    t = TeleconsultaDoAgendamento.Marcar(agendamentoId, Agora);
                    Dados.Adicionar(t);
                }
                else
                {
                    t.Reativar(Agora);
                }

                Auditar("teleconsulta.marcada", nameof(TeleconsultaDoAgendamento), t.Id, $"Horário de {Formatar(a.Data, a.Inicio)} marcado como teleconsulta");
            }
            else
            {
                if (t is not { Ativa: true }) return;
                t.Desmarcar(Agora);
                Auditar("teleconsulta.desmarcada", nameof(TeleconsultaDoAgendamento), t.Id, $"Horário de {Formatar(a.Data, a.Inicio)} volta a ser presencial");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> InformarLinkAsync(Guid agendamentoId, string? link, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            await ExigirLigadaAsync(ct).ConfigureAwait(false);
            if (!sala.PedeLinkExterno) throw new RegraVioladaException("A clínica usa o servidor de vídeo próprio: o link sai sozinho.", "link");
            var t = await ObterAsync(Dados.Consultar<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId && x.Ativa),
                FraseNaoETeleconsulta, "link", ct).ConfigureAwait(false);
            var antes = t.LinkExterno;
            t.InformarLink(link);
            if (antes == t.LinkExterno) return;
            // A trilha diz que o link mudou, sem o link: ele é a chave da sala.
            Auditar("teleconsulta.link", nameof(TeleconsultaDoAgendamento), t.Id, t.LinkExterno is null ? "Link da sala retirado" : "Link da sala informado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ═════════════ Paciente (portal) ═════════════

    public async Task<IReadOnlyList<TeleconsultaNoPortal>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LigadaNoPortalAsync(ct).ConfigureAwait(false)) return [];
        var hoje = Hoje;
        // Desde ontem: o horário que passa da meia-noite (ou termina perto dela) ainda vale na tolerância (v115, revisão: sumia à meia-noite).
        var ontem = hoje.AddDays(-1);
        var versao = RegrasDaTeleconsulta.VersaoDoAceite;
        var lidas = (await Dados.ListarAsync(
            from a in Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && !a.SemHorario && a.Data >= ontem && QueEntram.Contains(a.Situacao))
            join t in Dados.Ler<TeleconsultaDoAgendamento>().Where(t => t.Ativa) on a.Id equals t.AgendamentoId
            orderby a.Data, a.Inicio
            select new { a.Id, a.Data, a.Inicio, a.DuracaoEmMinutos, a.ProfissionalId, t.AceiteEm, t.VersaoDoAceite, t.LinkExterno }, ct).ConfigureAwait(false))
            .Select(x => new { x.Id, x.Data, x.Inicio, x.DuracaoEmMinutos, x.ProfissionalId, AceiteEm = x.VersaoDoAceite == versao ? x.AceiteEm : null, x.LinkExterno })
            .ToList();
        var agora = AgoraNaClinica;
        var minutos = configuracao.MinutosAntesValendo;
        var abertas = lidas.Where(x => RegrasDaTeleconsulta.Janela(x.Data, x.Inicio, x.Inicio.AddMinutes(x.DuracaoEmMinutos), agora, minutos) != JanelaDaTeleconsulta.Encerrada)
            .Take(3).ToList();
        if (abertas.Count == 0) return [];
        var ids = abertas.Select(x => x.ProfissionalId).Distinct().ToList();
        var nomes = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
        return abertas.Select(x =>
        {
            var abreAs = RegrasDaTeleconsulta.AbreAs(x.Data, x.Inicio, minutos);
            var janela = RegrasDaTeleconsulta.Janela(x.Data, x.Inicio, x.Inicio.AddMinutes(x.DuracaoEmMinutos), agora, minutos);
            var porQue = x.AceiteEm is null ? null : PorQueOPacienteNaoEntra(janela, abreAs, x.Data == hoje, x.LinkExterno);
            return new TeleconsultaNoPortal(x.Id, x.Data, x.Inicio, nomes.FirstOrDefault(n => n.Id == x.ProfissionalId)?.Nome ?? "Profissional da clínica",
                x.Data == hoje, x.AceiteEm, abreAs, x.AceiteEm is not null && porQue is null, porQue);
        }).ToList();
    }

    public Task<Resultado> AceitarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) =>
        NoPortalSemValorAsync(async () =>
        {
            var (a, t) = await DoPacienteNaJanelaAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            if (t.Aceita) return true;
            t.Aceitar(Agora);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.teleconsulta.aceite", nameof(TeleconsultaDoAgendamento), t.Id,
                $"Paciente aceitou pelo portal a teleconsulta de {Formatar(a.Data, a.Inicio)} (texto {RegrasDaTeleconsulta.VersaoDoAceite})", null, DoPortal, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return true;
        });

    public async Task<Resultado<Uri>> EntrarComoPacienteAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default)
    {
        var r = await NoPortalAsync(async () =>
        {
            var (a, t) = await DoPacienteNaJanelaAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            if (!t.Aceita) throw new RegraVioladaException(FraseSemAceite, "aceite");
            // O médico encerrou: só ele reabre (abrir de novo limpa o encerramento). O paciente não acorda a sala sozinho.
            if (t.SalaEncerradaEm is not null) throw new RegraVioladaException(FraseEncerradaPeloProfissional, "consulta");
            var janela = RegrasDaTeleconsulta.Janela(a.Data, a.Inicio, a.Fim, AgoraNaClinica, configuracao.MinutosAntesValendo);
            if (PorQueOPacienteNaoEntra(janela, RegrasDaTeleconsulta.AbreAs(a.Data, a.Inicio, configuracao.MinutosAntesValendo), a.Data == Hoje, t.LinkExterno) is { } recusa)
            {
                throw new RegraVioladaException(recusa, "consulta");
            }

            var nome = await NomeDoProfissionalAsync(a.ProfissionalId, ct).ConfigureAwait(false);
            var aberta = await AbrirSalaAsync(a, t, nome, ct, paraOPaciente: true).ConfigureAwait(false);
            await ConferirQueNaoEncerrouAsync(t, ct).ConfigureAwait(false);
            Dados.Adicionar(RegistroDeAuditoria.Novo("portal.teleconsulta.entrou", nameof(TeleconsultaDoAgendamento), t.Id,
                $"Paciente entrou pelo portal na teleconsulta de {Formatar(a.Data, a.Inicio)}", null, DoPortal, Agora));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return aberta.LinkDoPaciente;
        }).ConfigureAwait(false);
        return r;
    }

    // ═════════════ Médico: o atendimento ═════════════

    public async Task<SalaNoAtendimento?> DoAtendimentoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoConsultorio.Atender) && !Usuario.Pode(PermissoesDoConsultorio.VerTodos)) return null;
        if (!await LigadaAsync(ct).ConfigureAwait(false)) return null;
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId)
                .Select(x => new { x.Id, x.ProfissionalId, x.Situacao, x.Data, x.Inicio, x.DuracaoEmMinutos }), ct)
            .ConfigureAwait(false);
        var t = a is null ? null : await Dados.PrimeiroAsync(Dados.Ler<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId && x.Ativa), ct)
            .ConfigureAwait(false);
        if (a is null || t is null) return null;
        var eu = Usuario.Pode(PermissoesDoConsultorio.Atender) ? await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) : null;
        var porQue = eu?.Id != a.ProfissionalId ? FraseSoOProfissional
            : a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou ? "O horário não está mais marcado."
            : !sala.Configurada ? sala.Pendencia ?? SemSalaDeVideo.Frase
            : sala.PedeLinkExterno && t.LinkExterno is null ? FraseSemLink
            : RegrasDaTeleconsulta.PorQueOMedicoNaoAbre(a.Data, a.Inicio, a.Inicio.AddMinutes(a.DuracaoEmMinutos), AgoraNaClinica);
        return new SalaNoAtendimento(a.Id, porQue is null, porQue, t.SalaAberta, t.AceiteValendoEm);
    }

    public Task<Resultado<Uri>> AbrirComoMedicoAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var (a, t, nome) = await DoMeuHorarioAsync(agendamentoId, ct).ConfigureAwait(false);
            if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou) throw new RegraVioladaException("O horário não está mais marcado.", "sala");
            if (RegrasDaTeleconsulta.PorQueOMedicoNaoAbre(a.Data, a.Inicio, a.Fim, AgoraNaClinica) is { } fora) throw new RegraVioladaException(fora, "sala");
            var novaSala = !t.SalaAberta;
            var aberta = await AbrirSalaAsync(a, t, nome, ct).ConfigureAwait(false);
            Auditar("consultorio.teleconsulta.sala", nameof(TeleconsultaDoAgendamento), t.Id,
                $"{(novaSala ? "Sala aberta" : "Sala reaberta")} pelo profissional na teleconsulta de {Formatar(a.Data, a.Inicio)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return aberta.LinkDoMedico;
        }, ct);

    public Task<Resultado> EncerrarAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var (a, t, _) = await DoMeuHorarioAsync(agendamentoId, ct).ConfigureAwait(false);
            if (!t.SalaAberta) return;
            var nomeDaSala = t.Sala!;
            t.EncerrarSala(Agora);
            Auditar("consultorio.teleconsulta.encerrada", nameof(TeleconsultaDoAgendamento), t.Id, $"Sala encerrada pelo profissional na teleconsulta de {Formatar(a.Data, a.Inicio)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            // Gravado o encerramento, o link não sai mais. Avisar o servidor é melhor esforço: "não sei" não desfaz nada.
            await sala.EncerrarAsync(nomeDaSala, ct).ConfigureAwait(false);
        }, ct);

    // ═════════════ Apoio ═════════════

    private DateTime AgoraNaClinica => Agora.DateTime;

    private static string Formatar(DateOnly data, TimeOnly inicio) =>
        data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + " às " + inicio.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Hora(DateTime quando) => quando.ToString("HH:mm", CultureInfo.InvariantCulture);

    private async Task ExigirLigadaAsync(CancellationToken ct)
    {
        if (!await LigadaAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligada, "teleconsulta");
    }

    private string? PorQueOPacienteNaoEntra(JanelaDaTeleconsulta janela, DateTime abreAs, bool hoje, string? linkExterno) => janela switch
    {
        JanelaDaTeleconsulta.Encerrada => FraseEncerrada,
        JanelaDaTeleconsulta.Cedo => hoje ? $"O botão libera às {Hora(abreAs)}." : $"O botão libera no dia da consulta, às {Hora(abreAs)}.",
        _ when !sala.Configurada || (sala.PedeLinkExterno && linkExterno is null) => FraseSalaNaoPronta,
        _ => null,
    };

    /// <summary>A consulta, só se for DESTE paciente e teleconsulta valendo: a de outro e a que não existe dão a mesma resposta.</summary>
    private async Task<(Agendamento Consulta, TeleconsultaDoAgendamento Tele)> DoPacienteNaJanelaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct)
    {
        if (!await LigadaNoPortalAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligada, "consulta");
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId && x.PacienteId == pacienteId && !x.SemHorario), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException(FraseNaoEncontrada, "consulta");
        var t = await Dados.PrimeiroAsync(Dados.Consultar<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId && x.Ativa), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException(FraseNaoETeleconsulta, "consulta");
        if (!QueEntram.Contains(a.Situacao)) throw new RegraVioladaException("Esta consulta não está mais marcada. Fale com a recepção.", "consulta");
        if (RegrasDaTeleconsulta.Janela(a.Data, a.Inicio, a.Fim, AgoraNaClinica, configuracao.MinutosAntesValendo) == JanelaDaTeleconsulta.Encerrada)
        {
            throw new RegraVioladaException(FraseEncerrada, "consulta");
        }

        return (a, t);
    }

    /// <summary>O horário do profissional logado, teleconsulta valendo. De outro profissional (ou sem profissional): recusa.</summary>
    private async Task<(Agendamento Consulta, TeleconsultaDoAgendamento Tele, string Profissional)> DoMeuHorarioAsync(Guid agendamentoId, CancellationToken ct)
    {
        await ExigirLigadaAsync(ct).ConfigureAwait(false);
        var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), "Horário não encontrado.", "sala", ct).ConfigureAwait(false);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu || eu.Id != a.ProfissionalId) throw new SemPermissaoException(FraseSoOProfissional);
        var t = await ObterAsync(Dados.Consultar<TeleconsultaDoAgendamento>().Where(x => x.AgendamentoId == agendamentoId && x.Ativa), FraseNaoETeleconsulta, "sala", ct)
            .ConfigureAwait(false);
        return (a, t, eu.Nome);
    }

    private async Task<string> NomeDoProfissionalAsync(Guid profissionalId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => p.Nome), ct).ConfigureAwait(false)
        ?? "Profissional da clínica";

    /// <summary>
    /// A sala pelo adaptador: a que está aberta (o outro lado já entrou) ou uma nova. Guarda só o nome da sala. "Recusada" volta
    /// com a frase do adaptador; "não sei" volta como "tente de novo" (nunca como recusada).
    /// </summary>
    private async Task<SalaDeVideo> AbrirSalaAsync(Agendamento a, TeleconsultaDoAgendamento t, string profissional, CancellationToken ct, bool paraOPaciente = false)
    {
        if (!sala.Configurada) throw new RegraVioladaException(sala.Pendencia ?? SemSalaDeVideo.Frase, "sala");
        if (sala.PedeLinkExterno && t.LinkExterno is null) throw new RegraVioladaException(FraseSalaNaoPronta, "sala");
        var validaAte = new DateTimeOffset(RegrasDaTeleconsulta.Termino(a.Data, a.Inicio, a.Fim), Agora.Offset);
        // O link do paciente vale poucos minutos (cada "Entrar" gera outro): o encaminhado não abre a sala pelo resto do horário.
        var doPaciente = Agora.AddMinutes(RegrasDaTeleconsulta.MinutosDoLinkDoPaciente);
        var pacienteAte = paraOPaciente && doPaciente < validaAte ? doPaciente : validaAte;
        var r = await sala.AbrirAsync(new PedidoDaSala(a.Id, t.SalaAberta ? t.Sala : null, t.LinkExterno, profissional, validaAte, pacienteAte), ct).ConfigureAwait(false);
        return r switch
        {
            { Resposta: RespostaDaSalaDeVideo.Pronta, Sala: { } pronta } => Guardar(t, pronta),
            { Resposta: RespostaDaSalaDeVideo.Recusada } => throw new RegraVioladaException(r.Motivo ?? FraseSalaNaoPronta, "sala"),
            _ => throw new RegraVioladaException(FraseNaoSei, "sala"),
        };
    }

    /// <summary>
    /// v115 (revisão de concorrência): o servidor de vídeo pode demorar, e o médico pode encerrar a sala nesse meio-tempo. Quando a
    /// sala já estava aberta, entrar nela não muda a linha, e a versão (xmin) não seguraria nada: o link sairia para uma sala
    /// encerrada. Por isso a linha é relida do banco depois do servidor responder; encerrada nesse meio-tempo, o link não sai. Sala
    /// nova (outro nome) muda a linha: aí quem segura é a versão, no salvar.
    /// </summary>
    private async Task ConferirQueNaoEncerrouAsync(TeleconsultaDoAgendamento t, CancellationToken ct)
    {
        var noBanco = await Dados.PrimeiroAsync(Dados.Ler<TeleconsultaDoAgendamento>().Where(x => x.Id == t.Id).Select(x => new { x.Ativa, x.Sala, x.SalaEncerradaEm }), ct)
            .ConfigureAwait(false);
        if (noBanco is null || !noBanco.Ativa) throw new RegraVioladaException(FraseNaoETeleconsulta, "consulta");
        if (noBanco.SalaEncerradaEm is not null && noBanco.Sala == t.Sala) throw new RegraVioladaException(FraseEncerradaPeloProfissional, "consulta");
    }

    private SalaDeVideo Guardar(TeleconsultaDoAgendamento t, SalaDeVideo pronta)
    {
        t.AbrirSala(pronta.Sala, Agora);
        return pronta;
    }

    private async Task<Resultado<T>> NoPortalAsync<T>(Func<Task<T>> acao)
    {
        try
        {
            return Resultado.Ok(await acao().ConfigureAwait(false));
        }
        catch (RegraVioladaException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, e.Campo);
        }
        catch (Exception e) when (e is GravacaoConcorrenteException or RegistroRepetidoException)
        {
            Dados.Descartar();
            return Resultado.Falha<T>("A consulta mudou em outra tela. Recarregue a página e tente de novo.", null, MotivoDaFalha.Conflito);
        }
    }

    private async Task<Resultado> NoPortalSemValorAsync(Func<Task<bool>> acao)
    {
        var r = await NoPortalAsync(acao).ConfigureAwait(false);
        return r.Sucesso ? Resultado.Ok() : Resultado.Falha(r.Mensagem ?? FraseNaoEncontrada, r.Campo, r.Motivo ?? MotivoDaFalha.Regra);
    }
}
