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

namespace CDML.Aplicacao.Portal.DepoisDaConsulta;

/// <summary>
/// v111, "Depois da consulta" e "Como foi a consulta?". A regra de quem vê o quê mora aqui: a consulta é lida pelo id E pelo
/// paciente da sessão, e tudo o mais sai dela. Os documentos são os que a lista de Documentos do portal já mostra
/// (<see cref="IServicoDoPortalDoPaciente.DocumentosAsync"/>), filtrados pelos emitidos neste atendimento: o que o portal não
/// deixa baixar lá não aparece aqui. Nenhum campo clínico do atendimento é lido (só o id dele, para achar os documentos).
/// </summary>
public sealed class ServicoDepoisDaConsulta(IDadosDoFinanceiro dados, IRelogio relogio, IServicoDoPortalDoPaciente portal, IServicoDeRecursos? recursos = null)
    : IServicoDepoisDaConsulta
{
    public const string FraseJaRespondida = "Você já respondeu sobre esta consulta. Obrigado.";
    public const string FraseNaoEncontrada = "Consulta não encontrada.";
    public const string FraseDesligada = "A clínica não está recebendo avaliações pelo portal agora.";

    private DateOnly Hoje => relogio.Hoje;

    public Task<bool> LigadoAsync(CancellationToken ct = default) => LigadoAsync(RecursosDoPortalDepois.DepoisDaConsulta, ct);

    /// <summary>Para o paciente: o ambiente e o padrão (sem exceção de perfil ou de usuário). Sem leitura, ligado (RecursoNoMotor).</summary>
    private async Task<bool> LigadoAsync(string chave, CancellationToken ct)
    {
        if (recursos is null) return true;
        try
        {
            return await recursos.EstaLigadoParaAsync(chave, null, ct).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // qualquer falha da leitura vira o padrão (ligado), como em RecursoNoMotor
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return true;
        }
#pragma warning restore CA1031
    }

    /// <summary>A consulta REALIZADA deste paciente; nula para a de outro paciente (acesso cruzado), a que não existe e a não realizada.</summary>
    private Task<Agendamento?> ConsultaRealizadaAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct) =>
        dados.PrimeiroAsync(dados.Ler<Agendamento>()
            .Where(a => a.Id == agendamentoId && a.PacienteId == pacienteId && a.Situacao == SituacaoDoAgendamento.Atendido), ct);

    public async Task<ResumoDepoisDaConsulta?> ResumoAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default)
    {
        if (!await LigadoAsync(ct).ConfigureAwait(false)) return null;
        var consulta = await ConsultaRealizadaAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
        if (consulta is null) return null;
        var profissional = await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == consulta.ProfissionalId).Select(p => p.Nome), ct)
            .ConfigureAwait(false) ?? "Profissional da clínica";

        var documentos = await DocumentosAsync(consulta, ct).ConfigureAwait(false);
        var retorno = await RetornoAsync(consulta, ct).ConfigureAwait(false);
        var recibos = await dados.ListarAsync(dados.Ler<RecebimentoNoBalcao>()
            .Where(r => r.AgendamentoId == consulta.Id && r.PacienteId == pacienteId && r.EstornadoEm == null), ct).ConfigureAwait(false);
        var pagamentos = recibos.OrderBy(r => r.Data).ThenBy(r => r.Numero).Select(r => new PagamentoDaConsulta(r.Id, r.Numero, r.Data, r.Total)).ToList();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(consulta.Id);
        var contas = await dados.ListarAsync(dados.Ler<Titulo>().Where(t => t.ContraparteId == pacienteId && t.Natureza == NaturezaDoTitulo.Receber
            && t.CanceladoEm == null && t.ChaveDeOrigem == chave), ct).ConfigureAwait(false);
        var falta = contas.Sum(t => t.Parcelas.Sum(p => p.Saldo));
        var proxima = (await portal.ConsultasAsync(pacienteId, ct).ConfigureAwait(false)).Where(c => c.Futura && c.AgendamentoId != consulta.Id)
            .OrderBy(c => c.Data).ThenBy(c => c.Inicio).FirstOrDefault();
        var pergunta = await PerguntaAsync(consulta, ct).ConfigureAwait(false);
        return new ResumoDepoisDaConsulta(consulta.Id, consulta.Data, consulta.Inicio, profissional, Agendamento.Rotulo(consulta.Tipo), documentos, retorno,
            pagamentos, Math.Max(0m, falta), proxima, pergunta);
    }

    /// <summary>
    /// Os documentos deste atendimento entre os que o portal já lista (a mesma regra: receita, atestado, pedido de exame, laudo e
    /// demais documentos clínicos, e as imagens enviadas ao portal). O recibo fica com o pagamento.
    /// </summary>
    private async Task<IReadOnlyList<DocumentoNoPortal>> DocumentosAsync(Agendamento consulta, CancellationToken ct)
    {
        var atendimento = await dados.PrimeiroAsync(dados.Ler<AtendimentoClinico>()
            .Where(a => a.AgendamentoId == consulta.Id && a.PacienteId == consulta.PacienteId).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false);
        if (atendimento is not { } id) return [];
        var doAtendimento = new HashSet<Guid>();
        doAtendimento.UnionWith(await dados.ListarAsync(dados.Ler<Prescricao>().Where(x => x.AtendimentoId == id).Select(x => x.Id), ct).ConfigureAwait(false));
        doAtendimento.UnionWith(await dados.ListarAsync(dados.Ler<Atestado>().Where(x => x.AtendimentoId == id).Select(x => x.Id), ct).ConfigureAwait(false));
        doAtendimento.UnionWith(await dados.ListarAsync(dados.Ler<PedidoDeExame>().Where(x => x.AtendimentoId == id).Select(x => x.Id), ct).ConfigureAwait(false));
        doAtendimento.UnionWith(await dados.ListarAsync(dados.Ler<DocumentoClinico>().Where(x => x.AtendimentoId == id).Select(x => x.Id), ct).ConfigureAwait(false));
        doAtendimento.UnionWith(await dados.ListarAsync(dados.Ler<ExameDicom>().Where(x => x.AtendimentoId == id && x.RemovidoEm == null).Select(x => x.Id), ct).ConfigureAwait(false));
        if (doAtendimento.Count == 0) return [];
        var doPortal = await portal.DocumentosAsync(consulta.PacienteId, ct).ConfigureAwait(false);
        return doPortal.Where(d => d.Tipo != "recibo" && doAtendimento.Contains(d.Id)).ToList();
    }

    /// <summary>O direito de retorno aberto que nasceu desta consulta e o horário que já o cumpre (o pedido do profissional saiu em 07/12/2026, dono).</summary>
    private async Task<RetornoCombinado?> RetornoAsync(Agendamento consulta, CancellationToken ct)
    {
        var retornos = await dados.ListarAsync(dados.Ler<RetornoDevido>().Where(r => r.AgendamentoDeOrigemId == consulta.Id && r.PacienteId == consulta.PacienteId
            && r.Situacao == SituacaoDoRetorno.Aberto && r.Origem == OrigemDoRetorno.DireitoDeRetorno), ct).ConfigureAwait(false);
        var r = retornos.OrderBy(x => x.Prazo).FirstOrDefault();
        if (r is null) return null;
        var depois = await dados.ListarAsync(dados.Ler<Agendamento>().Where(a => a.PacienteId == consulta.PacienteId && a.Data > r.DataDeOrigem), ct).ConfigureAwait(false);
        var marcado = depois.Where(a => RegrasDoRetorno.Cumpre(r, a)).OrderBy(a => a.Data).ThenBy(a => a.Inicio).Select(a => (DateOnly?)a.Data).FirstOrDefault();
        var com = r.ProfissionalId is { } pid
            ? await dados.PrimeiroAsync(dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pid && p.Ativo).Select(p => p.Nome), ct).ConfigureAwait(false)
            : null;
        return new RetornoCombinado(r.Prazo, com, com is null ? null : r.ProfissionalId, marcado, marcado is null && Hoje > r.Prazo,
            RegrasDoRetorno.DiaParaAgendar(r, Hoje), r.Origem);
    }

    private async Task<PerguntaDaConsulta?> PerguntaAsync(Agendamento consulta, CancellationToken ct)
    {
        var resposta = await dados.PrimeiroAsync(dados.Ler<AvaliacaoDaConsulta>().Where(a => a.AgendamentoId == consulta.Id), ct).ConfigureAwait(false);
        var ate = AvaliacaoDaConsulta.UltimoDia(consulta.Data);
        if (resposta is not null) return new PerguntaDaConsulta(false, ate, true, resposta.Nota);
        if (!AvaliacaoDaConsulta.NoPrazo(consulta.Data, Hoje)) return null;
        return await LigadoAsync(RecursosDoPortalDepois.ComoFoiAConsulta, ct).ConfigureAwait(false) ? new PerguntaDaConsulta(true, ate, false, null) : null;
    }

    public async Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, int? nota, string? comentario, CancellationToken ct = default)
    {
        if (!await LigadoAsync(ct).ConfigureAwait(false) || !await LigadoAsync(RecursosDoPortalDepois.ComoFoiAConsulta, ct).ConfigureAwait(false))
        {
            return Resultado.Falha(FraseDesligada, "recurso");
        }

        var consulta = await ConsultaRealizadaAsync(pacienteId, agendamentoId, ct).ConfigureAwait(false);
        if (consulta is null) return Resultado.Falha(FraseNaoEncontrada, "consulta", MotivoDaFalha.NaoEncontrado);
        if (await dados.ExisteAsync(dados.Ler<AvaliacaoDaConsulta>().Where(a => a.AgendamentoId == consulta.Id), ct).ConfigureAwait(false))
        {
            return Resultado.Falha(FraseJaRespondida, "consulta");
        }

        try
        {
            dados.Adicionar(AvaliacaoDaConsulta.Responder(consulta, nota, comentario, Hoje, relogio.Agora));
            await dados.SalvarAsync(ct).ConfigureAwait(false);
            return Resultado.Ok();
        }
        catch (RegraVioladaException e)
        {
            dados.Descartar();
            return Resultado.Falha(e.Message, e.Campo);
        }
        catch (RegistroRepetidoException)
        {
            // Dois envios ao mesmo tempo (toque duplo): o índice único do banco deixa gravar um só.
            dados.Descartar();
            return Resultado.Falha(FraseJaRespondida, "consulta");
        }
    }
}
