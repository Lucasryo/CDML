using CDML.Aplicacao.Filtros;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// As leituras da agenda de verdade: a grade (dia e semana), a procura do próximo horário, os tipos, os contatos, as faltas e a
/// lista de espera. A regra do horário livre é uma só (<see cref="ProcuraDeHorario"/>); quem combina com a vaga, também
/// (<see cref="RegrasDaListaDeEspera"/>). Nenhum valor.
/// </summary>
public sealed partial class ConsultasDaRecepcao : IConsultasDaAgenda
{
    /// <summary>Quantos dias à frente o aviso das vagas que combinam com a lista de espera olha.</summary>
    public const int DiasParaVagasComEspera = 7;

    public Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, Guid? profissionalId = null, string? especialidade = null, CancellationToken ct = default) =>
        GradeDoDiaAsync(data, new FiltroDaAgenda { Profissionais = profissionalId is { } p ? [p] : [] }, ct);

    public Task<GradeDaAgenda> GradeDoDiaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(filtro);
        return MontarDiaAsync(data, filtro, ct);
    }

    /// <summary>A grade do dia, sem conferir a permissão (quem chama confere: a grade da tela e a agenda impressa).</summary>
    private async Task<GradeDaAgenda> MontarDiaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct)
    {
        var todos = await ProfissionaisAtivosAsync(ct).ConfigureAwait(false);
        var profissionais = todos.Where(p => filtro.AceitaProfissional(p.ProfissionalId)).ToList();
        var ids = profissionais.Select(p => p.ProfissionalId).ToList();
        var contexto = await ContextoDaGradeAsync(ids, data, data, ct).ConfigureAwait(false);
        var colunas = profissionais.Select(p => Coluna(p, data, contexto, filtro)).ToList();
        var feriado = Feriado(data);
        var todosOsIds = todos.Select(p => p.ProfissionalId).ToList();
        var noTotal = !filtro.Ativo ? colunas.Sum(c => c.Blocos.Count)
            : await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == data && todosOsIds.Contains(a.ProfissionalId)
                && a.Situacao != SituacaoDoAgendamento.Cancelado), ct).ConfigureAwait(false);
        return Grade(data, data, feriado, colunas, contexto, todos, filtro) with
        {
            ColunasEscondidas = todos.Count - profissionais.Count,
            HorariosNoTotal = noTotal,
            HorariosEscondidos = Math.Max(0, noTotal - colunas.Sum(c => c.Blocos.Count)),
        };
    }

    public Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, CancellationToken ct = default) =>
        PrecoPrevistoAsync(profissionalId, tipo, tipoDeAtendimentoId, data, null, ct);

    public async Task<decimal?> PrecoPrevistoAsync(Guid profissionalId, TipoDeAgendamento tipo, Guid? tipoDeAtendimentoId, DateOnly data, Guid? convenioId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == tipo && p.ConvenioId == convenioId), ct).ConfigureAwait(false);
        // v93: o mesmo catálogo da conta do agendamento (a especialidade do serviço escolhido; sem preço por ela, a do profissional).
        return (await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos, tipo, null, profissionalId, data, tipoDeAtendimentoId, convenioId, ct).ConfigureAwait(false))?.Valor;
    }

    public Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default) =>
        GradeDaSemanaAsync(profissionalId, inicio, FiltroDaAgenda.Nenhum, ct);

    public Task<GradeDaAgenda?> GradeDaSemanaAsync(Guid profissionalId, DateOnly inicio, FiltroDaAgenda filtro, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(filtro);
        return MontarSemanaAsync(profissionalId, inicio, filtro, ct);
    }

    /// <summary>A grade da semana, sem conferir a permissão (quem chama confere).</summary>
    private async Task<GradeDaAgenda?> MontarSemanaAsync(Guid profissionalId, DateOnly inicio, FiltroDaAgenda filtro, CancellationToken ct)
    {
        var todos = await ProfissionaisAtivosAsync(ct).ConfigureAwait(false);
        if (todos.FirstOrDefault(p => p.ProfissionalId == profissionalId) is not { } p)
        {
            return null;
        }

        // A semana é de UM profissional (o escolhido na barra): o filtro de profissional e de especialidade não esconde a coluna dele.
        var doHorario = filtro with { Profissionais = [], Especialidade = null };
        var fim = inicio.AddDays(6);
        var contexto = await ContextoDaGradeAsync([profissionalId], inicio, fim, ct).ConfigureAwait(false);
        contexto.Agendas.TryGetValue(profissionalId, out var agenda);
        // Sem grade: a semana útil inteira aparece (os livres do expediente), mais o fim de semana que tiver horário marcado; um horário
        // marcado na semana não esconde os outros dias.
        var dias = Enumerable.Range(0, 7).Select(inicio.AddDays)
            .Where(d => (agenda is null ? d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) : agenda.TurnoDo(d) is not null)
                || contexto.Agendamentos.Any(a => a.Data == d && a.Situacao != SituacaoDoAgendamento.Cancelado))
            .ToList();
        if (dias.Count == 0)
        {
            dias = Enumerable.Range(0, 7).Select(inicio.AddDays).Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).ToList();
        }

        var colunas = dias.Select(d => Coluna(p, d, contexto, doHorario)).ToList();
        var noTotal = contexto.Agendamentos.Count(a => a.Situacao != SituacaoDoAgendamento.Cancelado);
        return Grade(inicio, fim, null, colunas, contexto, todos, doHorario) with
        {
            HorariosNoTotal = noTotal,
            HorariosEscondidos = Math.Max(0, noTotal - colunas.Sum(c => c.Blocos.Count)),
        };
    }

    public async Task<IReadOnlyList<HorarioSugerido>> ProximosHorariosAsync(BuscaDeHorario busca, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(busca);
        var todos = await ProfissionaisAtivosAsync(ct).ConfigureAwait(false);
        TipoDeAtendimentoDaAgenda? tipo = null;
        if (busca.TipoDeAtendimentoId is { } tipoId)
        {
            tipo = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId && t.Ativo), ct).ConfigureAwait(false);
            if (tipo?.ForaDoSistema == true)
            {
                return [];
            }
        }

        // v95 (dono, 29/11: "sem isso de especialidade"; "ele TEM que aparecer para todos os tipos"): sem profissional escolhido, procura em
        // TODOS os profissionais; o tipo dá só a duração, nunca filtra quem atende. A Especialidade da busca fica sem uso.
        var candidatos = todos.Where(p => p.Configurada && (busca.ProfissionalId is null || p.ProfissionalId == busca.ProfissionalId)).ToList();
        if (candidatos.Count == 0)
        {
            return [];
        }

        var ids = candidatos.Select(p => p.ProfissionalId).ToList();
        var porId = await GradesAsync(ids, ct).ConfigureAwait(false);
        var agendas = candidatos.Where(p => porId.ContainsKey(p.ProfissionalId)).Select(p => porId[p.ProfissionalId]).ToList();
        var hoje = Hoje;
        var de = busca.APartirDe is { } pedida && pedida > hoje ? pedida : hoje;
        var achados = new List<HorarioAchado>();
        const int Janela = 14;
        for (var inicio = de; inicio < de.AddDays(ProcuraDeHorario.DiasDeProcura) && achados.Count < ProcuraDeHorario.Opcoes; inicio = inicio.AddDays(Janela))
        {
            var fim = inicio.AddDays(Janela - 1);
            var marcados = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.ProfissionalId) && a.Data >= inicio && a.Data <= fim), ct).ConfigureAwait(false);
            var bloqueios = await BloqueiosAtivosAsync(inicio, fim, ct).ConfigureAwait(false);
            achados.AddRange(ProcuraDeHorario.Proximos(agendas, a => tipo?.DuracaoEmMinutos ?? a.DuracaoEmMinutos, inicio, Janela, Feriado, marcados, bloqueios, AgoraNaClinica,
                busca.Periodo, ProcuraDeHorario.Opcoes - achados.Count));
        }

        var nomes = candidatos.ToDictionary(p => p.ProfissionalId);
        return achados.Select(h => new HorarioSugerido(h.ProfissionalId, nomes[h.ProfissionalId].Nome, null, h.Data, h.Inicio, h.Fim)).ToList();
    }

    public async Task<LivresParaMarcar> LivresDoDiaAsync(Guid profissionalId, DateOnly data, Guid? tipoDeAtendimentoId = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        int? duracao = null;
        if (tipoDeAtendimentoId is { } tipoId)
        {
            duracao = await Dados.PrimeiroAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoId).Select(t => (int?)t.DuracaoEmMinutos), ct).ConfigureAwait(false);
        }

        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        // Sem grade (8 de 10 profissionais na implantação), a mesma regra da coluna da grade: o expediente da clínica, no passo dos
        // agendamentos dele. Antes, a agenda nula dava lista vazia e o Agendar só deixava o encaixe (v86).
        if (agenda is null)
        {
            return new LivresParaMarcar(ProcuraDeHorario.LivresSemGrade(profissionalId, data, ProcuraDeHorario.DuracaoSemAgenda(doDia), doDia, bloqueios, Feriado(data), AgoraNaClinica)
                .Select(h => h.Inicio).ToList(), SemGrade: true);
        }

        return new LivresParaMarcar(ProcuraDeHorario.Livres(agenda, data, duracao, doDia, bloqueios, Feriado(data), AgoraNaClinica).Select(h => h.Inicio).ToList());
    }

    public async Task<ConflitoDeHorario?> ConflitoAsync(Guid profissionalId, DateOnly data, TimeOnly inicio, int duracaoEmMinutos, Guid? ignorarAgendamentoId = null,
        CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
        var pedido = new HorarioPedido(profissionalId, data, inicio, duracaoEmMinutos, Encaixe: true, ignorarAgendamentoId);
        // Uma regra só com o gravar (revisão da Qualidade do 47040b52): o aviso nunca diz "normal" quando a gravação faz encaixe.
        if (!RegrasDaAgenda.PrecisaDeEncaixe(pedido, agenda, doDia)) return null;
        if (agenda is null) return new ConflitoDeHorario("Sem horário da clínica configurado");
        if (!agenda.Atende(data, inicio, pedido.Fim)) return new ConflitoDeHorario("Fora do horário da clínica");
        var outro = doDia.Where(a => a.Id != ignorarAgendamentoId && a.Ocupa && a.Inicio < pedido.Fim && a.Fim > inicio).OrderBy(a => a.Inicio).First();
        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == outro.PacienteId).Select(c => c.Nome), ct).ConfigureAwait(false);
        return new ConflitoDeHorario($"Cai sobre {nome ?? "outro paciente"} às {outro.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}");
    }

    public async Task<IReadOnlyDictionary<DateOnly, SituacaoDoDiaNaAgenda>> SituacaoDoMesAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var de = new DateOnly(ano, mes, 1);
        var ate = de.AddMonths(1).AddDays(-1);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        var maisUsado = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).FirstOrDefault(p => p.ProfissionalId == profissionalId)?.TipoMaisUsado;
        var duracao = DuracaoDoAgendar(maisUsado, await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false));
        var doMes = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data >= de && a.Data <= ate), ct).ConfigureAwait(false))
            .ToLookup(a => a.Data);
        var bloqueios = await BloqueiosAtivosAsync(de, ate, ct).ConfigureAwait(false);
        var hoje = Hoje;
        var situacao = new Dictionary<DateOnly, SituacaoDoDiaNaAgenda>();
        for (var d = de; d <= ate; d = d.AddDays(1))
        {
            var dia = d;
            var feriado = Feriado(dia);
            SituacaoDoDiaNaAgenda s;
            if (feriado is not null) s = SituacaoDoDiaNaAgenda.Feriado;
            else if (bloqueios.Any(b => b.HoraDe is null && b.De <= dia && b.Ate >= dia && (b.ProfissionalId is null || b.ProfissionalId == profissionalId))) s = SituacaoDoDiaNaAgenda.Bloqueado;
            else if (dia < hoje || agenda is not null && agenda.TurnoDo(dia) is null) s = SituacaoDoDiaNaAgenda.SemAtendimento;
            else
            {
                var doDia = doMes[dia].ToList();
                var livres = agenda is null
                    ? ProcuraDeHorario.LivresSemGrade(profissionalId, dia, ProcuraDeHorario.DuracaoSemAgenda(doDia), doDia, bloqueios, null, AgoraNaClinica)
                    : ProcuraDeHorario.Livres(agenda, dia, duracao, doDia, bloqueios, null, AgoraNaClinica);
                s = livres.Count > 0 ? SituacaoDoDiaNaAgenda.Livre : SituacaoDoDiaNaAgenda.Cheio;
            }

            situacao[dia] = s;
        }

        return situacao;
    }

    public async Task<IReadOnlyList<TipoDeAtendimentoNaTela>> TiposAsync(bool incluirInativos = false, CancellationToken ct = default)
    {
        // Lê quem vê a recepção ou quem configura os tipos (a gerência, na tela de Especialidades e exames).
        if (!Usuario.Pode(Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar)) ExigirLeitura(PermissoesDaRecepcao.Ver);
        // O antigo exame em parceria (saiu do sistema, dono 22/11/2026) fica fora de toda lista e escolha.
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => (incluirInativos || t.Ativo) && t.Local != LocalDoAtendimento.EmParceria), ct)
            .ConfigureAwait(false);
        return tipos.OrderByDescending(t => t.Ativo).ThenBy(t => t.Nome, StringComparer.Create(PtBr, true)).Select(NaTela).ToList();
    }

    private static TipoDeAtendimentoNaTela NaTela(TipoDeAtendimentoDaAgenda t) =>
        new(t.Id, t.Nome, t.Natureza, t.DuracaoEmMinutos, t.Especialidade, t.CodigoDoProcedimento, t.InstrucoesDePreparo, t.Ativo,
            t.RegiaoDoCorpo is null ? null : new ExameNoMapaDoCorpo(t.RegiaoDoCorpo, t.MedidaDaSerie, t.UnidadeDaSerie, t.ReferenciaDaSerie, t.ReferenciaEhMinima));

    /// <summary>
    /// CI v91: a duração com que a grade e o calendário calculam o livre de um profissional é a do tipo que o Agendar escolhe sozinho
    /// para ele (<see cref="RegrasDoFluxoDeAgendar.TipoPadrao"/>); sem tipo, a da agenda (a duração padrão da clínica). Livre na tela =
    /// horário que o Agendar aceita.
    /// </summary>
    private static int? DuracaoDoAgendar(Guid? maisUsado, IEnumerable<TipoDeAtendimentoDaAgenda> tipos) =>
        RegrasDoFluxoDeAgendar.TipoPadrao(maisUsado, tipos.Where(t => t.Local != LocalDoAtendimento.EmParceria).Select(NaTela))?.DuracaoEmMinutos;

    public async Task<IReadOnlyList<ContatoNaTela>> ContatosAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var lista = await Dados.ListarAsync(Dados.Ler<ContatoDoAgendamento>().Where(c => c.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
        return lista.OrderByDescending(c => c.RegistradoEm).Select(ParaTela).ToList();
    }

    public async Task<int> FaltasDoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Situacao == SituacaoDoAgendamento.Faltou), ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<EsperaNaTela>> ListaDeEsperaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeEspera>().Where(e => e.Situacao == SituacaoDaEspera.Aguardando), ct).ConfigureAwait(false);
        return await EsperasNaTelaAsync(pedidos.OrderBy(p => p, RegrasDaListaDeEspera.Ordem).ToList(), ct).ConfigureAwait(false);
    }

    public async Task<ListaFiltrada<EsperaNaTela>> ListaDeEsperaAsync(FiltroDaEspera filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todos = await ListaDeEsperaAsync(ct).ConfigureAwait(false);
        if (!filtro.Ativo)
        {
            return new ListaFiltrada<EsperaNaTela>(todos, todos.Count, todos.Count);
        }

        return ListaFiltrada.De(todos.ToList(), e => filtro.Aceita(e)); // v95: nenhuma especialidade filtra
    }

    public async Task<QuemCombina> QuemCombinaAsync(VagaPedida vaga, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(vaga);
        var profissional = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).FirstOrDefault(p => p.ProfissionalId == vaga.ProfissionalId);
        var contexto = await ContextoDaGradeAsync([vaga.ProfissionalId], vaga.Data, vaga.Data, ct).ConfigureAwait(false);
        contexto.Agendas.TryGetValue(vaga.ProfissionalId, out var agenda);
        var fim = vaga.Inicio.AddMinutes(agenda?.DuracaoEmMinutos ?? 30);
        if (profissional is null)
        {
            return new QuemCombina(vaga, "Profissional desativado", fim, [], false);
        }

        var pedidos = QuemCombinaNaVaga(profissional, agenda, vaga.Data, vaga.Inicio, contexto);
        return new QuemCombina(vaga, profissional.Nome, fim, await EsperasNaTelaAsync(pedidos, ct).ConfigureAwait(false),
            await AvisoLigadoAsync(ct).ConfigureAwait(false));
    }

    public async Task<VagasComEspera> VagasComEsperaAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.ListaDeEspera))
        {
            return new VagasComEspera(0, 0, DiasParaVagasComEspera, null);
        }

        var hoje = Hoje;
        var ate = hoje.AddDays(DiasParaVagasComEspera - 1);
        var profissionais = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).Where(p => p.Configurada).ToList();
        var contexto = await ContextoDaGradeAsync(profissionais.Select(p => p.ProfissionalId).ToList(), hoje, ate, ct).ConfigureAwait(false);
        if (contexto.Pedidos.Count == 0)
        {
            return new VagasComEspera(0, 0, DiasParaVagasComEspera, null);
        }

        int vagas = 0;
        var pessoas = new HashSet<Guid>();
        VagaPedida? primeira = null;
        for (var d = hoje; d <= ate; d = d.AddDays(1))
        {
            foreach (var p in profissionais)
            {
                contexto.Agendas.TryGetValue(p.ProfissionalId, out var agenda);
                foreach (var (inicio, _) in Livres(agenda, d, null, contexto))
                {
                    var quem = QuemCombinaNaVaga(p, agenda, d, inicio, contexto);
                    if (quem.Count == 0)
                    {
                        continue;
                    }

                    vagas++;
                    pessoas.UnionWith(quem.Select(q => q.Id));
                    primeira ??= new VagaPedida(p.ProfissionalId, d, inicio);
                }
            }
        }

        return new VagasComEspera(vagas, pessoas.Count, DiasParaVagasComEspera, primeira);
    }

    // ───────────── Montagem ─────────────

    /// <summary>Quem lê a grade e a lista de espera precisa disto, lido de uma vez para o período.</summary>
    private sealed record ContextoDaGrade(
        Dictionary<Guid, AgendaDoProfissional> Agendas,
        List<Agendamento> Agendamentos,
        ILookup<Guid, AgendamentoNaTela> NaTela,
        List<BloqueioDaAgenda> Bloqueios,
        Dictionary<Guid, TipoDeAtendimentoDaAgenda> Tipos,
        ILookup<Guid, ContatoDoAgendamento> Contatos,
        Dictionary<Guid, (int Numero, int Total)> Sessoes,
        List<PedidoDeEspera> Pedidos,
        Dictionary<Guid, int> Faltas,
        Dictionary<Guid, RespostaDoPaciente> PedidosDosPacientes,
        Dictionary<Guid, DateOnly> PrimeiroAtendimento);

    private async Task<ContextoDaGrade> ContextoDaGradeAsync(List<Guid> ids, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var agendas = await GradesAsync(ids, ct).ConfigureAwait(false);
        var consulta = Dados.Ler<Agendamento>().Where(a => ids.Contains(a.ProfissionalId) && a.Data >= de && a.Data <= ate);
        var agendamentos = await Dados.ListarAsync(consulta, ct).ConfigureAwait(false);
        var naTela = (await NaTelaAsync(consulta, ct).ConfigureAwait(false)).ToLookup(a => a.ProfissionalId);
        var bloqueios = await BloqueiosAtivosAsync(de, ate, ct).ConfigureAwait(false);
        var tipos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false)).ToDictionary(t => t.Id);
        var idsDosAgendamentos = agendamentos.Select(a => a.Id).ToList();
        var contatos = idsDosAgendamentos.Count == 0 ? Array.Empty<ContatoDoAgendamento>().ToLookup(c => c.AgendamentoId)
            : (await Dados.ListarAsync(Dados.Ler<ContatoDoAgendamento>().Where(c => idsDosAgendamentos.Contains(c.AgendamentoId)), ct).ConfigureAwait(false)).ToLookup(c => c.AgendamentoId);
        var series = agendamentos.Where(a => a.SerieId is not null).Select(a => a.SerieId!.Value).Distinct().ToList();
        var sessoes = new Dictionary<Guid, (int, int)>();
        if (series.Count > 0)
        {
            var daSerie = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.SerieId != null && series.Contains(a.SerieId.Value))
                .Select(a => new { a.Id, a.SerieId, a.Data, a.Inicio }), ct).ConfigureAwait(false);
            foreach (var g in daSerie.GroupBy(a => a.SerieId))
            {
                var ordem = g.OrderBy(a => a.Data).ThenBy(a => a.Inicio).ToList();
                for (var i = 0; i < ordem.Count; i++)
                {
                    sessoes[ordem[i].Id] = (i + 1, ordem.Count);
                }
            }
        }

        var pedidos = await Dados.ListarAsync(Dados.Ler<PedidoDeEspera>().Where(e => e.Situacao == SituacaoDaEspera.Aguardando), ct).ConfigureAwait(false);
        var pacientes = agendamentos.Select(a => a.PacienteId).Distinct().ToList();
        var faltas = pacientes.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(a => pacientes.Contains(a.PacienteId) && a.Situacao == SituacaoDoAgendamento.Faltou).Select(a => a.PacienteId), ct).ConfigureAwait(false))
            .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        // O pedido aberto do paciente pelo WhatsApp (remarcar, cancelar) e o primeiro atendimento de cada paciente: o filtro da
        // agenda ("pediu para remarcar", "primeira vez") e a marca do bloco usam o mesmo dado.
        var doPaciente = idsDosAgendamentos.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<MensagemRecebidaDoWhatsApp>()
                .Where(r => r.AgendamentoId != null && idsDosAgendamentos.Contains(r.AgendamentoId.Value) && r.PedeAcao && r.ResolvidaEm == null
                    && (r.Interpretacao == RespostaDoPaciente.PediuRemarcar || r.Interpretacao == RespostaDoPaciente.PediuCancelar))
                .Select(r => new { AgendamentoId = r.AgendamentoId!.Value, r.Interpretacao, r.RecebidaEm }), ct).ConfigureAwait(false))
            .GroupBy(r => r.AgendamentoId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RecebidaEm).First().Interpretacao);
        var primeiro = pacientes.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(a => pacientes.Contains(a.PacienteId) && a.Situacao == SituacaoDoAgendamento.Atendido)
                .GroupBy(a => a.PacienteId).Select(g => new { PacienteId = g.Key, Data = g.Min(a => a.Data) }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.PacienteId, x => x.Data);
        return new ContextoDaGrade(agendas, agendamentos, naTela, bloqueios, tipos, contatos, sessoes, pedidos, faltas, doPaciente, primeiro);
    }

    private IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> Livres(AgendaDoProfissional? agenda, DateOnly data, int? duracao, ContextoDaGrade c) =>
        agenda is null ? [] : ProcuraDeHorario.Livres(agenda, data, duracao, c.Agendamentos.Where(a => a.ProfissionalId == agenda.Id && a.Data == data), c.Bloqueios,
            Feriado(data), AgoraNaClinica);

    /// <summary>Quem da lista combina com o horário livre: o profissional, o período e o dia, e a duração do tipo cabendo ali.</summary>
    private List<PedidoDeEspera> QuemCombinaNaVaga(ProfissionalNaAgenda p, AgendaDoProfissional? agenda, DateOnly data, TimeOnly inicio, ContextoDaGrade c)
    {
        if (agenda is null || c.Pedidos.Count == 0)
        {
            return [];
        }

        var livresPorDuracao = new Dictionary<int, HashSet<TimeOnly>>();
        bool CabeAli(int duracao)
        {
            if (!livresPorDuracao.TryGetValue(duracao, out var inicios))
            {
                inicios = Livres(agenda, data, duracao, c).Select(h => h.Inicio).ToHashSet();
                livresPorDuracao[duracao] = inicios;
            }

            return inicios.Contains(inicio);
        }

        int? Duracao(Guid? tipo) => tipo is { } t && c.Tipos.TryGetValue(t, out var x) ? x.DuracaoEmMinutos : null;
        return c.Pedidos.Where(e =>
            {
                var duracao = Duracao(e.TipoDeAtendimentoId) ?? agenda.DuracaoEmMinutos;
                return CabeAli(duracao) && RegrasDaListaDeEspera.Combina(e, new VagaNaAgenda(p.ProfissionalId, p.Especialidade, data, inicio, inicio.AddMinutes(duracao)), duracao);
            })
            .OrderBy(e => e, RegrasDaListaDeEspera.Ordem).ToList();
    }

    private ColunaDaGrade Coluna(ProfissionalNaAgenda p, DateOnly data, ContextoDaGrade c, FiltroDaAgenda filtro)
    {
        c.Agendas.TryGetValue(p.ProfissionalId, out var agenda);
        var turno = agenda?.TurnoDo(data);
        var feriado = Feriado(data);
        var bloqueioDoDia = feriado is not null ? $"Feriado: {feriado}"
            : c.Bloqueios.FirstOrDefault(b => b.DiaInteiro && b.Cobre(p.ProfissionalId, data, TimeOnly.MinValue, TimeOnly.MaxValue))?.Motivo;
        var fechados = new List<TrechoFechado>();
        if (turno is { PausaDe: { } pd, PausaAte: { } pa })
        {
            fechados.Add(new TrechoFechado(pd, pa, "Pausa"));
        }

        if (turno is not null && bloqueioDoDia is null)
        {
            fechados.AddRange(c.Bloqueios.Where(b => !b.DiaInteiro && b.Cobre(p.ProfissionalId, data, turno.Inicio, turno.Fim))
                .Select(b => new TrechoFechado(b.HoraDe!.Value < turno.Inicio ? turno.Inicio : b.HoraDe.Value, b.HoraAte!.Value > turno.Fim ? turno.Fim : b.HoraAte.Value, b.Motivo,
                    b.PedidoDoPortalId)));
        }

        // Sem grade (o profissional importado, por exemplo), os horários do expediente aparecem livres e clicáveis, como encaixe:
        // nada trava a recepção (dono, 24/11/2026). A coluna ganha o expediente como "turno" só para o desenho.
        var doDia = c.Agendamentos.Where(a => a.ProfissionalId == p.ProfissionalId).ToList();
        var livres = bloqueioDoDia is not null ? []
            : agenda is null
                ? ProcuraDeHorario.LivresSemGrade(p.ProfissionalId, data, ProcuraDeHorario.DuracaoSemAgenda(doDia), doDia, c.Bloqueios, Feriado(data), AgoraNaClinica)
                    .Select(h => new LivreNaGrade(h.Inicio, h.Fim, 0, SemGrade: true)).ToList()
                : Livres(agenda, data, DuracaoDoAgendar(p.TipoMaisUsado, c.Tipos.Values), c).Select(h => new LivreNaGrade(h.Inicio, h.Fim, QuemCombinaNaVaga(p, agenda, data, h.Inicio, c).Count)).ToList();
        var entidades = c.Agendamentos.Where(a => a.ProfissionalId == p.ProfissionalId && a.Data == data).ToDictionary(a => a.Id);
        var naGrade = c.NaTela[p.ProfissionalId].Where(a => a.Data == data && a.Situacao != SituacaoDoAgendamento.Cancelado)
            .Select(a => (A: a, E: entidades[a.AgendamentoId], Pedido: PedidoDe(a, c), PrimeiraVez: PrimeiraVez(a, c)))
            .Where(x => filtro.AceitaHorario(x.A, x.E.TipoDeAtendimentoId, x.Pedido, x.PrimeiraVez))
            .ToList();
        var raias = RaiasDaGrade.Distribuir(naGrade.Select(x => (x.A.AgendamentoId, x.A.Inicio, x.A.Fim)));
        var blocos = naGrade.Select(x =>
        {
            var (a, e) = (x.A, x.E);
            var tipo = e.TipoDeAtendimentoId is { } t && c.Tipos.TryGetValue(t, out var tp) ? tp.Nome : Agendamento.Rotulo(a.Tipo);
            var contatos = c.Contatos[a.AgendamentoId].OrderByDescending(k => k.RegistradoEm).ToList();
            var sessao = c.Sessoes.TryGetValue(a.AgendamentoId, out var s) ? $"Sessão {s.Numero} de {s.Total}" : null;
            var (raia, total) = raias[a.AgendamentoId];
            return new BlocoNaGrade(a, tipo, e.TipoDeAtendimentoId, raia, total, e.SerieId, sessao, contatos.Count == 0 ? null : ParaTela(contatos[0]), contatos.Count,
                c.Faltas.GetValueOrDefault(a.PacienteId), x.Pedido, x.PrimeiraVez);
        }).ToList();
        var (turnoDe, turnoAte) = agenda is null ? ((TimeOnly?)ProcuraDeHorario.ExpedienteDe, (TimeOnly?)ProcuraDeHorario.ExpedienteAte) : (turno?.Inicio, turno?.Fim);
        return new ColunaDaGrade(p.ProfissionalId, p.Nome, p.Especialidade, data, agenda is not null, turnoDe, turnoAte, bloqueioDoDia, fechados, livres, blocos);
    }

    /// <summary>O pedido aberto do paciente para o horário (remarcar, cancelar), se há.</summary>
    private static RespostaDoPaciente? PedidoDe(AgendamentoNaTela a, ContextoDaGrade c) => c.PedidosDosPacientes.TryGetValue(a.AgendamentoId, out var r) ? r : null;

    /// <summary>Primeira vez: o paciente não tem atendimento (atendido) antes do dia do horário.</summary>
    private static bool PrimeiraVez(AgendamentoNaTela a, ContextoDaGrade c) => !c.PrimeiroAtendimento.TryGetValue(a.PacienteId, out var primeiro) || primeiro >= a.Data;

    private static GradeDaAgenda Grade(DateOnly inicio, DateOnly fim, string? feriado, List<ColunaDaGrade> colunas, ContextoDaGrade c, IReadOnlyList<ProfissionalNaAgenda> todos,
        FiltroDaAgenda filtro)
    {
        var comeco = colunas.SelectMany(k => k.Blocos.Select(b => b.Agendamento.Inicio).Concat(k.TurnoInicio is { } ti ? [ti] : [])).DefaultIfEmpty(new TimeOnly(8, 0)).Min();
        var final = colunas.SelectMany(k => k.Blocos.Select(b => b.Agendamento.Fim).Concat(k.TurnoFim is { } tf ? [tf] : [])).DefaultIfEmpty(new TimeOnly(18, 0)).Max();
        var de = new TimeOnly(comeco.Hour, 0);
        var ate = final.Minute == 0 || final.Hour == 23 ? new TimeOnly(final.Hour, 0) : new TimeOnly(final.Hour + 1, 0);
        if (ate <= de)
        {
            ate = de.AddHours(1);
        }

        var ids = colunas.Select(k => k.ProfissionalId).ToHashSet();
        var tipoDe = c.Agendamentos.ToDictionary(a => a.Id, a => a.TipoDeAtendimentoId);
        var cancelados = c.NaTela.SelectMany(g => g).Where(a => ids.Contains(a.ProfissionalId) && a.Situacao == SituacaoDoAgendamento.Cancelado
                && filtro.AceitaHorario(a, tipoDe.GetValueOrDefault(a.AgendamentoId), null, PrimeiraVez(a, c)))
            .OrderBy(a => a.Data).ThenBy(a => a.Inicio).ToList();
        return new GradeDaAgenda(inicio, fim, feriado, de, ate, colunas, cancelados, [], c.Pedidos.Count); // v95: sem especialidades
    }

    private async Task<List<EsperaNaTela>> EsperasNaTelaAsync(List<PedidoDeEspera> pedidos, CancellationToken ct)
    {
        if (pedidos.Count == 0)
        {
            return [];
        }

        var pacientes = pedidos.Select(p => p.PacienteId).Distinct().ToList();
        var pessoas = (await Dados.ListarAsync(
                from c in Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id))
                join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
                from f in fichas.DefaultIfEmpty()
                select new { c.Id, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone }, ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id);
        var faltas = (await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => pacientes.Contains(a.PacienteId) && a.Situacao == SituacaoDoAgendamento.Faltou)
            .Select(a => a.PacienteId), ct).ConfigureAwait(false)).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var profissionais = (await Dados.ListarAsync(Dados.Ler<Dominio.Faturamento.ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nome);
        var tipos = (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Select(t => new { t.Id, t.Nome }), ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome);
        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var idsDosPedidos = pedidos.Select(p => p.Id).ToList();
        var ofertas = (await Dados.ListarAsync(Dados.Ler<OfertaDeVaga>().Where(o => idsDosPedidos.Contains(o.EsperaId)), ct).ConfigureAwait(false)).ToLookup(o => o.EsperaId);
        var hoje = Hoje;
        return pedidos.Select(e =>
        {
            var pessoa = pessoas.GetValueOrDefault(e.PacienteId);
            return new EsperaNaTela(e.Id, e.PacienteId, pessoa is null ? "Paciente" : Paciente.NomeParaChamar(pessoa.Nome, pessoa.NomeSocial), pessoa?.Telefone,
                e.ProfissionalId, e.ProfissionalId is { } pid ? profissionais.GetValueOrDefault(pid) : null, e.Especialidade, e.TipoDeAtendimentoId,
                e.TipoDeAtendimentoId is { } tid ? tipos.GetValueOrDefault(tid) : null, e.Periodos, RegrasDaSerie.DosBits(e.DiasDaSemana), e.ConvenioId,
                e.ConvenioId is { } cid ? convenios.GetValueOrDefault(cid) : null, e.Prioridade, e.Observacao, e.DesdeEm,
                Math.Max(0, hoje.DayNumber - DateOnly.FromDateTime(e.DesdeEm.DateTime).DayNumber), e.Recusas, faltas.GetValueOrDefault(e.PacienteId),
                ofertas[e.Id].OrderByDescending(o => o.Em).Select(o => new OfertaNaTela(o.Data, o.Inicio, profissionais.GetValueOrDefault(o.ProfissionalId) ?? "Profissional",
                    o.Resultado, o.Observacao, o.Em, o.PorNome)).ToList());
        }).ToList();
    }

    private static ContatoNaTela ParaTela(ContatoDoAgendamento c) => new(c.Id, c.Meio, c.Resultado, c.Observacao, c.RegistradoEm, c.RegistradoPorNome);
}

/// <summary>
/// As raias da grade: agendamentos que se sobrepõem (o encaixe por cima de outro horário) ficam lado a lado, cada um na
/// primeira raia livre do seu grupo; o grupo inteiro divide a largura pelo número de raias que usou.
/// </summary>
public static class RaiasDaGrade
{
    public static IReadOnlyDictionary<Guid, (int Raia, int Raias)> Distribuir(IEnumerable<(Guid Id, TimeOnly Inicio, TimeOnly Fim)> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var resultado = new Dictionary<Guid, (int, int)>();
        var grupo = new List<(Guid Id, int Raia)>();
        var fimDasRaias = new List<TimeOnly>();
        var fimDoGrupo = TimeOnly.MinValue;

        void Fechar()
        {
            foreach (var (id, raia) in grupo)
            {
                resultado[id] = (raia, fimDasRaias.Count);
            }

            grupo.Clear();
            fimDasRaias.Clear();
        }

        foreach (var (id, inicio, fim) in itens.OrderBy(i => i.Inicio).ThenByDescending(i => i.Fim))
        {
            if (grupo.Count > 0 && inicio >= fimDoGrupo)
            {
                Fechar();
            }

            var raia = fimDasRaias.FindIndex(f => f <= inicio);
            if (raia < 0)
            {
                fimDasRaias.Add(fim);
                raia = fimDasRaias.Count - 1;
            }
            else
            {
                fimDasRaias[raia] = fim;
            }

            grupo.Add((id, raia));
            fimDoGrupo = grupo.Count == 1 || fim > fimDoGrupo ? fim : fimDoGrupo;
        }

        Fechar();
        return resultado;
    }
}
