using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// A pré-consulta (v111), num lugar só. O paciente responde pelo portal (só as PRÓPRIAS consultas, de 3 dias antes até a hora
/// marcada); o médico lê no atendimento (as regras do prontuário, com a leitura em "Quem leu o prontuário") e copia para a
/// evolução; a recepção só sabe que foi respondida. Determinístico: nenhum serviço externo, nenhuma classificação, nenhuma
/// sugestão ao paciente (não é triagem). Nada daqui sai por e-mail nem WhatsApp.
/// </summary>
public sealed class ServicoDaPreConsulta(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDeRecursos? recursos = null)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDaPreConsulta
{
    public const string FraseNaoEncontrada = "Consulta não encontrada. Volte às suas consultas.";
    public const string FraseCedo = "A preparação abre 3 dias antes da consulta.";
    public const string FraseEncerrada = "A hora da consulta já chegou: conte ao médico pessoalmente.";
    public const string FraseJaChegou = "Você já chegou. Fale com o médico na consulta.";
    public const string FraseDesligada = "A preparação da consulta pelo portal está desligada pela clínica.";

    private static readonly Autor DoPortal = new(null, RegrasDoPortal.AutorDoPortal);

    public Task<bool> LigadaAsync(CancellationToken ct = default) => RecursoNoMotor.LigadoAsync(recursos, RecursosDaPreConsulta.PreConsulta, ct);

    // ═════════════ O lado do paciente (portal) ═════════════

    public async Task<IReadOnlyList<PreConsultaDaConsulta>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LigadaAsync(ct).ConfigureAwait(false)) return [];
        var hoje = Hoje;
        var ate = hoje.AddDays(PreConsulta.DiasAntes);
        var consultas = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => a.PacienteId == pacienteId && !a.SemHorario && a.Data >= hoje && a.Data <= ate
                && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
            .Select(a => new { a.Id, a.Data, a.Inicio }), ct).ConfigureAwait(false);
        var abertas = consultas.Where(c => PreConsulta.Janela(c.Data, c.Inicio, AgoraNaClinica) == JanelaDaPreConsulta.Aberta).Select(c => c.Id).ToList();
        if (abertas.Count == 0) return [];
        // Pelo agendamento (já filtrado como do paciente): na mescla de cadastros a consulta muda de dono e a resposta vai junto.
        var feitas = await Dados.ListarAsync(Dados.Ler<PreConsulta>().Where(p => abertas.Contains(p.AgendamentoId))
            .Select(p => new { p.AgendamentoId, p.RespondidaEm }), ct).ConfigureAwait(false);
        return abertas.Select(id => feitas.FirstOrDefault(f => f.AgendamentoId == id) is { } f
            ? new PreConsultaDaConsulta(id, true, f.RespondidaEm is not null)
            : new PreConsultaDaConsulta(id, false, false)).ToList();
    }

    public async Task<PreConsultaNoPortal?> AbrirAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default)
    {
        if (await ConsultaDoPacienteAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false) is not { } a) return null;
        var profissional = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == a.ProfissionalId).Select(p => p.Nome), ct).ConfigureAwait(false);
        var pre = await Dados.PrimeiroAsync(Dados.Ler<PreConsulta>().Where(p => p.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
        var porQueNao = await PorQueNaoEditaAsync(a, ct).ConfigureAwait(false);
        return new PreConsultaNoPortal(a.Id, a.Data, a.Inicio, profissional ?? "Profissional da clínica", Agendamento.Rotulo(a.Tipo), porQueNao is null, porQueNao,
            PerguntasDaPreConsulta.Para(a.Tipo), pre?.Lidas() ?? [], pre?.RespondidaEm, pre?.AtualizadaEm);
    }

    public Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, string? chaveDaPergunta, string? valor, string? complemento, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            var (a, pre) = await ParaEditarAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            var pergunta = PerguntasDaPreConsulta.Achar(PerguntasDaPreConsulta.Para(a.Tipo), chaveDaPergunta)
                ?? throw new RegraVioladaException("Esta pergunta não existe mais. Recarregue a página.", "pergunta");
            pre.Responder(pergunta, valor, complemento, Agora);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> EnviarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default) =>
        NoPortalAsync(async () =>
        {
            var (_, pre) = await ParaEditarAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
            var primeira = !pre.Enviada;
            pre.Enviar(Agora);
            // A trilha diz que foi enviada e quando; nunca o que o paciente escreveu (dado clínico).
            if (primeira)
            {
                Dados.Adicionar(RegistroDeAuditoria.Novo("portal.pre-consulta.enviada", nameof(PreConsulta), pre.Id, "Pré-consulta enviada ao médico pelo portal", null, DoPortal, Agora));
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ═════════════ O lado do médico (consultório) ═════════════

    public async Task<CartaoDaPreConsulta?> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false) || !await LigadaAsync(ct).ConfigureAwait(false)) return null;
        var at = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(x => x.Id == atendimentoId)
            .Select(x => new { x.AgendamentoId, x.PacienteId, x.ProfissionalId, x.Situacao }), ct).ConfigureAwait(false);
        if (at is null) return null;
        var pre = await Dados.PrimeiroAsync(Dados.Ler<PreConsulta>().Where(p => p.AgendamentoId == at.AgendamentoId && p.RespondidaEm != null), ct)
            .ConfigureAwait(false);
        if (pre is null) return null;
        var tipo = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == at.AgendamentoId).Select(a => (TipoDeAgendamento?)a.Tipo), ct).ConfigureAwait(false);
        var alergias = await Dados.ListarAsync(Dados.Ler<ProblemaDoPaciente>()
            .Where(x => x.PacienteId == at.PacienteId && x.Tipo == TipoDeProblema.Alergia && x.Situacao == SituacaoDoProblema.Ativo).Select(x => x.Descricao), ct).ConfigureAwait(false);
        var eu = await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false);
        // LGPD: ler o que o paciente contou é ler o prontuário. O detalhe nunca leva o conteúdo.
        RegistrarLeitura(at.PacienteId, OndeFoiLido.PreConsulta, pre.Id, "Pré-consulta do paciente pelo portal");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        // O paciente é o DO ATENDIMENTO (depois de uma mescla, o cadastro que ficou): é nele que a alergia confirmada entra.
        return LeituraDaPreConsulta.Montar(pre, PerguntasDaPreConsulta.Para(tipo ?? TipoDeAgendamento.Consulta), alergias,
            podeCopiar: at.Situacao != SituacaoDoAtendimentoClinico.Finalizado && eu?.Id == at.ProfissionalId && Usuario.Pode(PermissoesDoConsultorio.Atender))
            with { PacienteId = at.PacienteId };
    }

    public Task<Resultado<string>> CopiarParaAEvolucaoAsync(Guid atendimentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            if (!await LigadaAsync(ct).ConfigureAwait(false)) throw new RegraVioladaException(FraseDesligada, "texto");
            var at = await MeuAtendimentoAsync(atendimentoId, ct).ConfigureAwait(false);
            if (at.Finalizado) throw new RegraVioladaException("Este atendimento já foi finalizado: a correção entra como adendo.", "texto");
            var pre = await ObterAsync(Dados.Consultar<PreConsulta>().Where(p => p.AgendamentoId == at.AgendamentoId && p.RespondidaEm != null),
                "O paciente não respondeu a pré-consulta deste horário.", "texto", ct).ConfigureAwait(false);
            var tipo = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == at.AgendamentoId).Select(a => (TipoDeAgendamento?)a.Tipo), ct).ConfigureAwait(false);
            pre.MarcarCopiada(Agora);
            Auditar("consultorio.pre-consulta-copiada", nameof(AtendimentoClinico), at.Id, "Pré-consulta do paciente copiada para a evolução");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return pre.ParagrafoParaAEvolucao(PerguntasDaPreConsulta.Para(tipo ?? TipoDeAgendamento.Consulta));
        }, ct);

    // ═════════════ O lado da recepção: só o selo ═════════════

    public async Task<IReadOnlySet<Guid>> RespondidasNoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) || !await LigadaAsync(ct).ConfigureAwait(false)) return new HashSet<Guid>();
        var ids = await Dados.ListarAsync(
            from p in Dados.Ler<PreConsulta>().Where(p => p.RespondidaEm != null)
            join a in Dados.Ler<Agendamento>().Where(a => a.Data == dia) on p.AgendamentoId equals a.Id
            select p.AgendamentoId, ct).ConfigureAwait(false);
        return ids.ToHashSet();
    }

    // ═════════════ Apoio ═════════════

    private DateTime AgoraNaClinica => Agora.DateTime;

    /// <summary>A consulta, só se for DESTE paciente: a de outro e a que não existe dão a mesma resposta (nada).</summary>
    private Task<Agendamento?> ConsultaDoPacienteAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == agendamentoId && a.PacienteId == pacienteId && !a.SemHorario), ct);

    private async Task<string?> PorQueNaoEditaAsync(Agendamento a, CancellationToken ct) =>
        !await LigadaAsync(ct).ConfigureAwait(false) ? FraseDesligada
        : a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido ? FraseJaChegou
        : PreConsulta.Janela(a.Data, a.Inicio, AgoraNaClinica) switch
        {
            JanelaDaPreConsulta.Encerrada => FraseEncerrada,
            _ when !a.Aberto => "Esta consulta não está mais marcada.",
            JanelaDaPreConsulta.Cedo => FraseCedo,
            _ => null,
        };

    private async Task<(Agendamento Consulta, PreConsulta Pre)> ParaEditarAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct)
    {
        var a = await ConsultaDoPacienteAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false) ?? throw new RegraVioladaException(FraseNaoEncontrada, "consulta");
        if (await PorQueNaoEditaAsync(a, ct).ConfigureAwait(false) is { } recusa) throw new RegraVioladaException(recusa, "consulta");
        var pre = await Dados.PrimeiroAsync(Dados.Consultar<PreConsulta>().Where(p => p.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
        if (pre is null)
        {
            pre = PreConsulta.Iniciar(agendamentoId, pacienteId, Agora);
            Dados.Adicionar(pre);
        }

        return (a, pre);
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
        catch (Exception e) when (e is GravacaoConcorrenteException or RegistroRepetidoException)
        {
            Dados.Descartar();
            return Resultado.Falha("As respostas mudaram em outra tela. Recarregue a página e confira.", null, MotivoDaFalha.Conflito);
        }
    }
}
