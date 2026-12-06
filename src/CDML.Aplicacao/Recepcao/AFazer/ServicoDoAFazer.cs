using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using OrigemNaCobranca = CDML.Dominio.Cobranca.OrigemDoTitulo;

namespace CDML.Aplicacao.Recepcao.AFazer;

/// <inheritdoc cref="IServicoDoAFazer"/>
/// <remarks>
/// Nenhuma regra nova de negócio: cada tipo lê a regra que já existe, no lugar dela. A vaga pergunta à agenda quem combina
/// (<see cref="IConsultasDaAgenda.QuemCombinaAsync"/>, a mesma do pop-out da agenda); o retorno vem da lista dos retornos devidos
/// (<see cref="IServicoDasPendencias.RetornosAsync"/>); a conta vencida e o "próximo passo" vêm da régua
/// (<see cref="ConsultasDaCobranca.InadimplenciaAsync"/>); o "sem confirmação" é a mesma conta do cartão Agora e do sino
/// (<see cref="SemConfirmacao"/>). Tudo em sequência (um DbContext por escopo). A régua é opcional: sem ela registrada (testes
/// sem a infraestrutura da cobrança), o tipo "cobrar" não vale.
/// </remarks>
public sealed class ServicoDoAFazer(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IConsultasDaAgenda agenda, IServicoDasPendencias pendencias, IServicoDeRecursos? recursos = null, ConsultasDaCobranca? cobranca = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoAFazer
{
    /// <summary>
    /// Os horários do dia ainda sem confirmação: agendados (não confirmados, sem chegada). A MESMA conta do cartão Agora e do sino:
    /// uma regra, um lugar.
    /// </summary>
    public static IQueryable<Agendamento> SemConfirmacao(IDadosDoFinanceiro dados, DateOnly dia)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return dados.Ler<Agendamento>().Where(a => a.Data == dia && a.Situacao == SituacaoDoAgendamento.Agendado);
    }

    public async Task<FilaDoAFazer> LerAsync(CancellationToken ct = default)
    {
        var desligados = recursos is null ? (IReadOnlySet<string>)new HashSet<string>() : await recursos.DesligadosAsync(ct).ConfigureAwait(false);
        var tipos = RegrasDoAFazer.QueValem(Usuario.Pode, desligados).Where(t => t != TipoDeSugestao.Cobrar || cobranca is not null).ToList();
        if (tipos.Count == 0) return FilaDoAFazer.Nada;

        var hoje = Hoje;
        var todas = new List<SugestaoNaTela>();
        if (tipos.Contains(TipoDeSugestao.Vaga)) todas.AddRange(await VagasAsync(hoje, ct).ConfigureAwait(false));
        if (tipos.Contains(TipoDeSugestao.Falta)) todas.AddRange(await FaltasAsync(hoje, ct).ConfigureAwait(false));
        if (tipos.Contains(TipoDeSugestao.Confirmar) && await ConfirmarAsync(hoje, ct).ConfigureAwait(false) is { } confirmar) todas.Add(confirmar);
        if (tipos.Contains(TipoDeSugestao.Cobrar)) todas.AddRange(await CobrarAsync(hoje, ct).ConfigureAwait(false));
        if (tipos.Contains(TipoDeSugestao.Retorno)) todas.AddRange(await RetornosAsync(hoje, ct).ConfigureAwait(false));

        var chaves = todas.Select(s => s.Chave).Distinct().ToList();
        var decisoes = chaves.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<DecisaoSobreSugestao>().Where(d => chaves.Contains(d.Chave)), ct).ConfigureAwait(false);
        var (naFila, deixadas) = RegrasDoAFazer.Separar(todas, decisoes, hoje);
        return new FilaDoAFazer(naFila, deixadas, tipos);
    }

    public Task<Resultado> AdiarAsync(string chave, DateOnly ate, string? motivo, CancellationToken ct = default) =>
        DecidirAsync(chave, () => DecisaoSobreSugestao.Adiar(chave, ate, motivo, Autor, Agora, Hoje), "sugestao.adiada",
            d => $"Sugestão adiada até {d.Ate:dd/MM/yyyy} ({chave})", ct);

    public Task<Resultado> DispensarAsync(string chave, string? motivo, CancellationToken ct = default) =>
        DecidirAsync(chave, () => DecisaoSobreSugestao.Dispensar(chave, motivo, Autor, Agora), "sugestao.dispensada", _ => $"Sugestão dispensada ({chave})", ct);

    public Task<Resultado> ReabrirAsync(string chave, CancellationToken ct = default) =>
        DecidirAsync(chave, () => DecisaoSobreSugestao.Reabrir(chave, Autor, Agora), "sugestao.reaberta", _ => $"Sugestão de volta à fila ({chave})", ct, conferirReabrir: true);

    /// <summary>
    /// Grava a decisão e a trilha no mesmo salvamento. A permissão é a do PRÓPRIO ato da sugestão (dispensar a cobrança pede a
    /// permissão de cobrar; a falta, a de agendar), conferida aqui e não só na tela.
    /// </summary>
    private Task<Resultado> DecidirAsync(string chave, Func<DecisaoSobreSugestao> nova, string acao, Func<DecisaoSobreSugestao, string> resumo, CancellationToken ct,
        bool conferirReabrir = false)
    {
        var tipo = RegrasDoAFazer.TipoDa(chave);
        var permissoes = tipo is { } t ? RegrasDoAFazer.Definicao(t).Permissoes : [PermissoesDaRecepcao.Ver];
        var exigida = permissoes.FirstOrDefault(p => !Usuario.Pode(p)) ?? permissoes[0];
        return ExecutarAsync(exigida, async () =>
        {
            if (tipo is null)
            {
                throw new RegraVioladaException("Esta sugestão não foi reconhecida. Recarregue a lista e tente de novo.", "chave");
            }

            // A decisão vale contra o estado de AGORA, não o da lista que a pessoa abriu: outra pessoa pode ter decidido no meio.
            var ultima = await Dados.PrimeiroAsync(Dados.Ler<DecisaoSobreSugestao>().Where(d => d.Chave == chave).OrderByDescending(d => d.Em), ct).ConfigureAwait(false);
            if (conferirReabrir)
            {
                if (ultima is null || !ultima.TiraDaFila(Hoje))
                {
                    throw new RegraVioladaException("Esta sugestão já está na fila.", "chave");
                }
            }
            else if (ultima is not null && ultima.TiraDaFila(Hoje))
            {
                // Sem campo: a frase aparece em cima, também no passo de adiar ou dispensar.
                throw new RegraVioladaException(FraseJaDecidida(ultima), campo: null);
            }

            var decisao = nova();
            Dados.Adicionar(decisao);
            Auditar(acao, nameof(DecisaoSobreSugestao), decisao.Id, resumo(decisao), decisao.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
    }

    /// <summary>A lista estava velha: outra pessoa já tirou a sugestão da fila. A frase diz quem e o que fez, e o que fazer agora.</summary>
    public static string FraseJaDecidida(DecisaoSobreSugestao ultima)
    {
        ArgumentNullException.ThrowIfNull(ultima);
        var feito = ultima.Decisao == DecisaoDaSugestao.Adiada ? $"adiou esta sugestão até {ultima.Ate:dd/MM}" : "dispensou esta sugestão";
        return $"{ultima.PorNome} já {feito}. Recarregue a lista; para trazê-la de volta, use \"Voltar para a fila\" em Adiadas e dispensadas.";
    }

    // ───────────── Vaga liberada com gente na espera ─────────────

    /// <summary>
    /// Os horários cancelados dos próximos <see cref="RegrasDoAFazer.DiasDaVaga"/> dias (de hoje, só os que ainda não passaram),
    /// cada um conferido com a lista de espera pela regra da agenda: a vaga já ocupada de novo, ou sem ninguém que combine, não vira
    /// sugestão. Sem ninguém esperando, nem confere.
    /// </summary>
    private async Task<List<SugestaoNaTela>> VagasAsync(DateOnly hoje, CancellationToken ct)
    {
        if (!await Dados.ExisteAsync(Dados.Ler<PedidoDeEspera>().Where(e => e.Situacao == SituacaoDaEspera.Aguardando), ct).ConfigureAwait(false)) return [];
        var ate = hoje.AddDays(RegrasDoAFazer.DiasDaVaga - 1);
        var agora = TimeOnly.FromDateTime(AgoraNaClinica);
        var canceladas = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => a.Situacao == SituacaoDoAgendamento.Cancelado && !a.SemHorario && a.Data >= hoje && a.Data <= ate)
            .Select(a => new { a.ProfissionalId, a.Data, a.Inicio }), ct).ConfigureAwait(false);
        var vagas = canceladas.Where(c => c.Data > hoje || c.Inicio > agora).Distinct()
            .OrderBy(c => c.Data).ThenBy(c => c.Inicio).Take(RegrasDoAFazer.VagasConferidas)
            .Select(c => new VagaPedida(c.ProfissionalId, c.Data, c.Inicio)).ToList();
        var lista = new List<SugestaoNaTela>();
        foreach (var vaga in vagas)
        {
            var quem = await agenda.QuemCombinaAsync(vaga, ct).ConfigureAwait(false);
            var fora = await ForaDaFilaAsync(quem.Pessoas.Select(p => p.PacienteId).Distinct().ToList(), ct).ConfigureAwait(false);
            var pessoas = quem.Pessoas.Where(p => !fora.Contains(p.PacienteId)).ToList();
            if (pessoas.Count == 0) continue;
            var primeiro = pessoas[0];
            lista.Add(new SugestaoNaTela(RegrasDoAFazer.ChaveDaVaga(vaga), TipoDeSugestao.Vaga, primeiro.Paciente,
                RegrasDoAFazer.PorQueDaVaga(vaga.Data, vaga.Inicio, quem.Profissional, pessoas.Count, hoje), RegrasDoAFazer.AcaoDaVaga(primeiro.Paciente),
                RegrasDoAFazer.Urgencia(TipoDeSugestao.Vaga, hoje, vaga.Data), vaga.Data, vaga.Inicio, PacienteId: primeiro.PacienteId, Telefone: primeiro.Telefone,
                ProfissionalId: vaga.ProfissionalId, ComQuem: quem.Profissional, Vaga: vaga));
        }

        return lista;
    }

    // ───────────── Falta sem reagendamento ─────────────

    /// <summary>
    /// Quem faltou hoje ou no último dia de atendimento antes de hoje e não tem outro horário depois da falta (marcado, confirmado,
    /// atendido…; cancelado e outra falta não contam). Uma sugestão por paciente: a falta mais recente. Também a falta mais antiga
    /// que a decisão traz de volta (adiada, reaberta: <see cref="RegrasDoAFazer.FaltasQueVoltam"/>). Paciente desativado ou
    /// falecido não entra (v115, revisão).
    /// </summary>
    private async Task<List<SugestaoNaTela>> FaltasAsync(DateOnly hoje, CancellationToken ct)
    {
        var horario = await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false);
        var desde = GradeDaClinica.DiaDeAtendimentoAnterior(horario, Calendario, hoje);
        var limite = Agora.AddDays(-(DecisaoSobreSugestao.DiasMaximosDeAdiamento + 7));
        var decididas = await Dados.ListarAsync(Dados.Ler<DecisaoSobreSugestao>().Where(d => d.Chave.StartsWith("falta:") && d.Em >= limite), ct).ConfigureAwait(false);
        var voltam = RegrasDoAFazer.FaltasQueVoltam(decididas, desde);
        var faltas = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => a.Situacao == SituacaoDoAgendamento.Faltou && ((a.Data >= desde && a.Data <= hoje) || voltam.Contains(a.Id))), ct)
            .ConfigureAwait(false);
        var fora = await ForaDaFilaAsync(faltas.Select(f => f.PacienteId).Distinct().ToList(), ct).ConfigureAwait(false);
        faltas = faltas.Where(f => !fora.Contains(f.PacienteId)).ToList();
        if (faltas.Count == 0) return [];
        var pacientes = faltas.Select(f => f.PacienteId).Distinct().ToList();
        var primeira = faltas.Min(f => f.Data);
        var outros = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => pacientes.Contains(a.PacienteId) && a.Data >= primeira && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou)
            .Select(a => new { a.PacienteId, a.Data, a.Inicio }), ct).ConfigureAwait(false);
        var semOutro = faltas.GroupBy(f => f.PacienteId)
            .Select(g => g.OrderByDescending(f => f.Data).ThenByDescending(f => f.Inicio).First())
            .Where(f => !outros.Any(o => o.PacienteId == f.PacienteId && (o.Data > f.Data || (o.Data == f.Data && o.Inicio > f.Inicio))))
            .ToList();
        if (semOutro.Count == 0) return [];
        var pessoas = await PessoasAsync(semOutro.Select(f => f.PacienteId).ToList(), ct).ConfigureAwait(false);
        var profissionais = await NomesDosProfissionaisAsync(semOutro.Select(f => f.ProfissionalId).Distinct().ToList(), ct).ConfigureAwait(false);
        return semOutro.Select(f =>
        {
            var pessoa = pessoas.GetValueOrDefault(f.PacienteId);
            var com = profissionais.GetValueOrDefault(f.ProfissionalId) ?? "Profissional";
            return new SugestaoNaTela(RegrasDoAFazer.ChaveDaFalta(f.Id), TipoDeSugestao.Falta, pessoa?.Nome ?? "Paciente",
                RegrasDoAFazer.PorQueDaFalta(f.Data, f.Inicio, com, hoje), RegrasDoAFazer.AcaoDaFalta, RegrasDoAFazer.Urgencia(TipoDeSugestao.Falta, hoje, f.Data),
                f.Data, f.Inicio, PacienteId: f.PacienteId, Telefone: pessoa?.Telefone, ProfissionalId: f.ProfissionalId, ComQuem: com, AgendamentoId: f.Id);
        }).ToList();
    }

    // ───────────── Consulta do próximo dia sem confirmação ─────────────

    /// <summary>
    /// UMA sugestão para o próximo dia de atendimento (a confirmação de cada horário tem a sua porta: a agenda do dia e a Rodada do
    /// dia). O detalhe lista os primeiros horários, para a pessoa saber o tamanho do trabalho.
    /// </summary>
    private async Task<SugestaoNaTela?> ConfirmarAsync(DateOnly hoje, CancellationToken ct)
    {
        // O próximo dia em que a clínica ATENDE (o sábado conta, se ela abre): o dia útil do financeiro pulava o sábado (v115, revisão).
        var proximo = GradeDaClinica.ProximoDiaDeAtendimento(await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false), Calendario, hoje.AddDays(1));
        var horarios = await Dados.ListarAsync(SemConfirmacao(Dados, proximo).OrderBy(a => a.Inicio)
            .Select(a => new { a.Inicio, a.PacienteId, a.ProfissionalId, a.SemHorario }), ct).ConfigureAwait(false);
        if (horarios.Count == 0) return null;
        var primeiros = horarios.Take(RegrasDoAFazer.HorariosNoDetalhe).ToList();
        var pessoas = await PessoasAsync(primeiros.Select(h => h.PacienteId).Distinct().ToList(), ct).ConfigureAwait(false);
        var profissionais = await NomesDosProfissionaisAsync(primeiros.Select(h => h.ProfissionalId).Distinct().ToList(), ct).ConfigureAwait(false);
        var lista = primeiros.Select(h => $"{(h.SemHorario ? "Sem horário" : RegrasDoAFazer.Hora(h.Inicio))} · {pessoas.GetValueOrDefault(h.PacienteId)?.Nome ?? "Paciente"} · {profissionais.GetValueOrDefault(h.ProfissionalId) ?? "Profissional"}")
            .ToList();
        if (horarios.Count > primeiros.Count) lista.Add($"e mais {horarios.Count - primeiros.Count} na agenda do dia");
        return new SugestaoNaTela(RegrasDoAFazer.ChaveDoConfirmar(proximo), TipoDeSugestao.Confirmar, RegrasDoAFazer.QuemConfirmar(horarios.Count),
            RegrasDoAFazer.PorQueDoConfirmar(proximo, hoje), RegrasDoAFazer.AcaoDoConfirmar, RegrasDoAFazer.Urgencia(TipoDeSugestao.Confirmar, hoje, proximo),
            proximo, Lista: lista);
    }

    // ───────────── Conta vencida sem cobrança em andamento ─────────────

    /// <summary>
    /// Os devedores particulares com parcela vencida em que a régua NÃO tem próximo passo (desligada, sem etapa à frente, sem canal) e
    /// nada em andamento: sem pausa em vigor (promessa, pedido, contestação), sem tarefa de WhatsApp esperando a equipe e sem aviso
    /// aberto. O que a régua já vai fazer, ou espera alguém fazer na tela dela, não se repete aqui.
    /// </summary>
    private async Task<List<SugestaoNaTela>> CobrarAsync(DateOnly hoje, CancellationToken ct)
    {
        if (cobranca is null) return [];
        var painel = await cobranca.InadimplenciaAsync(OrigemNaCobranca.Particular, null, ct).ConfigureAwait(false);
        var candidatos = painel.PorDevedor.Where(d => !d.ProximaEtapa.Existe && d.PausadaAte is null).ToList();
        if (candidatos.Count == 0) return [];
        var tarefas = (await cobranca.TarefasDeWhatsAppPendentesAsync(ct).ConfigureAwait(false)).Select(t => t.DevedorId).ToHashSet();
        var avisos = (await cobranca.AvisosAbertosAsync(ct).ConfigureAwait(false)).Select(a => a.DevedorId).ToHashSet();
        var semAndamento = candidatos.Where(d => !tarefas.Contains(d.DevedorId) && !avisos.Contains(d.DevedorId)).ToList();
        if (semAndamento.Count == 0) return [];
        var ids = semAndamento.Select(d => d.DevedorId).ToList();
        var telefones = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Telefone }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => c.Telefone);
        return semAndamento.Select(d => new SugestaoNaTela(RegrasDoAFazer.ChaveDoCobrar(d.DevedorId, d.VencimentoMaisAntigo), TipoDeSugestao.Cobrar, d.Nome,
                RegrasDoAFazer.PorQueDoCobrar(d.Parcelas, d.MaiorAtrasoEmDias, d.PediuParaNaoReceber, d.ProximaEtapa.Motivo), RegrasDoAFazer.AcaoDoCobrar,
                RegrasDoAFazer.Urgencia(TipoDeSugestao.Cobrar, hoje, diasDeAtraso: d.MaiorAtrasoEmDias), d.VencimentoMaisAntigo, Valor: d.Valor, PacienteId: d.DevedorId,
                Telefone: telefones.GetValueOrDefault(d.DevedorId), DevedorId: d.DevedorId))
            .ToList();
    }

    // ───────────── Retorno vencendo ou vencido sem horário ─────────────

    /// <summary>
    /// Os retornos devidos que já pedem ação (vencendo ou vencidos), da mesma lista de Recados e pendências › Retornos. Paciente
    /// desativado ou falecido não entra (v115, revisão).
    /// </summary>
    private async Task<List<SugestaoNaTela>> RetornosAsync(DateOnly hoje, CancellationToken ct)
    {
        var retornos = (await pendencias.RetornosAsync(false, ct).ConfigureAwait(false)).Where(r => r.Estado is EstadoDoRetorno.Vencendo or EstadoDoRetorno.Vencido).ToList();
        var fora = await ForaDaFilaAsync(retornos.Select(r => r.PacienteId).Distinct().ToList(), ct).ConfigureAwait(false);
        return retornos.Where(r => !fora.Contains(r.PacienteId))
            .Select(r => new SugestaoNaTela(RegrasDoAFazer.ChaveDoRetorno(r.RetornoId), TipoDeSugestao.Retorno, r.Paciente, RegrasDoAFazer.PorQueDoRetorno(r, hoje),
                RegrasDoAFazer.AcaoDoRetorno, RegrasDoAFazer.Urgencia(TipoDeSugestao.Retorno, hoje, r.Prazo, retorno: r.Estado), r.Prazo, PacienteId: r.PacienteId,
                Telefone: r.Telefone, ProfissionalId: r.ProfissionalId, ComQuem: r.ComQuem, Retorno: r))
            .ToList();
    }

    // ───────────── Apoio ─────────────

    private sealed record Pessoa(string Nome, string? Telefone);

    /// <summary>
    /// Quem não recebe sugestão de contato: o cadastro desativado e o paciente marcado como falecido (Retenção › não recebe mais,
    /// motivo falecimento). Ligar para oferecer horário a quem faleceu fere a família; o desativado saiu da clínica.
    /// </summary>
    private async Task<HashSet<Guid>> ForaDaFilaAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var inativos = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id) && !c.Ativa).Select(c => c.Id), ct).ConfigureAwait(false);
        var falecidos = await Dados.ListarAsync(Dados.Ler<PreferenciaDeRetencao>()
            .Where(p => ids.Contains(p.Id) && p.NaoRecebe && p.MotivoDeNaoReceber == MotivoDeNaoReceber.Faleceu).Select(p => p.Id), ct).ConfigureAwait(false);
        return [.. inativos, .. falecidos];
    }

    private async Task<Dictionary<Guid, Pessoa>> PessoasAsync(List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Nome, c.Telefone }), ct).ConfigureAwait(false))
            .ToDictionary(c => c.Id, c => new Pessoa(c.Nome, c.Telefone));

    private async Task<Dictionary<Guid, string>> NomesDosProfissionaisAsync(List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
}
