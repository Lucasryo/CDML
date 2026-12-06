using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>As leituras da recepção: a agenda (dia e semana), a fila do dia, a "Minha agenda" e o que pede ação. Nenhum valor.</summary>
public sealed partial class ConsultasDaRecepcao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario,
    IAvisoDeVagaAoPaciente? avisoDeVaga = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IConsultasDaRecepcao
{
    /// <summary>Há envio de mensagem por trás do aviso de vaga (a tela só mostra o botão quando há).</summary>
    private async Task<bool> AvisoLigadoAsync(CancellationToken ct) =>
        avisoDeVaga is not null && await avisoDeVaga.LigadoAsync(ct).ConfigureAwait(false);

    /// <summary>Quantos dias à frente a recepção olha as carteirinhas de quem está agendado.</summary>
    public const int DiasParaConferirCarteirinha = 7;

    public async Task<IReadOnlyList<ProfissionalNaAgenda>> ProfissionaisAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return await ProfissionaisAtivosAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<UsuarioParaLigar>> UsuariosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.ConfigurarAgenda);
        var usuarios = await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => u.Ativo).Select(u => new { u.Id, u.Nome }), ct).ConfigureAwait(false);
        var ligados = (await Dados.ListarAsync(
                from a in Dados.Ler<AgendaDoProfissional>().Where(a => a.UsuarioId != null)
                join p in Dados.Ler<ProfissionalDaClinica>() on a.Id equals p.Id
                select new { a.UsuarioId, p.Nome }, ct).ConfigureAwait(false))
            .ToDictionary(x => x.UsuarioId!.Value, x => x.Nome);
        var lista = usuarios.Select(u => new UsuarioParaLigar(u.Id, u.Nome, ligados.GetValueOrDefault(u.Id))).ToList();
        return lista.OrderBy(u => u.Nome, StringComparer.Create(PtBr, true)).ToList();
    }

    public async Task<DiaDaAgenda> DiaAsync(DateOnly data, Guid? profissionalId = null, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var profissionais = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).Where(p => profissionalId is null || p.ProfissionalId == profissionalId).ToList();
        var ids = profissionais.Select(p => p.ProfissionalId).ToList();
        var agendamentos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == data && ids.Contains(a.ProfissionalId)), ct).ConfigureAwait(false);
        var naTela = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data == data && ids.Contains(a.ProfissionalId)), ct).ConfigureAwait(false)).ToLookup(a => a.ProfissionalId);
        var agendas = await GradesAsync(ids, ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        var feriado = Feriado(data);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false);
        var colunas = profissionais.Select(p =>
        {
            agendas.TryGetValue(p.ProfissionalId, out var agenda);
            // v98-2: a mesma duração da grade da Agenda (o tipo que o profissional mais marca), no passo dela.
            var duracao = DuracaoDoAgendar(p.TipoMaisUsado, tipos);
            var doProfissional = agendamentos.Where(a => a.ProfissionalId == p.ProfissionalId).ToList();
            var mostrados = naTela[p.ProfissionalId].ToList();
            var bloqueioDoDia = feriado is not null ? $"Feriado: {feriado}"
                : bloqueios.FirstOrDefault(b => b.DiaInteiro && b.Cobre(p.ProfissionalId, data, TimeOnly.MinValue, TimeOnly.MaxValue))?.Motivo;
            var livres = RegrasDaAgenda.HorariosLivres(agenda, data, doProfissional, bloqueios, feriado, AgoraNaClinica, duracao);
            var horarios = Horarios(agenda, data, mostrados, bloqueios, p.ProfissionalId, livres, duracao);
            return new ColunaDoProfissional(p.ProfissionalId, p.Nome, p.Especialidade, agenda is not null, agenda?.TurnoDo(data) is not null, bloqueioDoDia, livres.Count, horarios);
        }).ToList();
        return new DiaDaAgenda(data, feriado, colunas);
    }

    public async Task<SemanaDaAgenda?> SemanaAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var p = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).FirstOrDefault(x => x.ProfissionalId == profissionalId);
        return p is null ? null : new SemanaDaAgenda(inicio, p.ProfissionalId, p.Nome, await DiasAsync(profissionalId, inicio, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<BloqueioNaAgenda>> BloqueiosAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var nomes = (await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).ToDictionary(p => p.ProfissionalId, p => p.Nome);
        var lista = (await BloqueiosAtivosAsync(de, ate, ct, comReservas: false).ConfigureAwait(false))
            .Select(b => new BloqueioNaAgenda(b.Id, b.ProfissionalId, b.ProfissionalId is { } id ? nomes.GetValueOrDefault(id) ?? "Profissional desativado" : "Clínica toda",
                b.De, b.Ate, b.HoraDe, b.HoraAte, b.Motivo, false, b.CriadoPorNome))
            .ToList();
        for (var ano = de.Year; ano <= ate.Year; ano++)
        {
            lista.AddRange(Calendario.FeriadosDoAno(ano).Where(f => f.Data >= de && f.Data <= ate)
                .Select(f => new BloqueioNaAgenda(null, null, "Clínica toda", f.Data, f.Data, null, null, f.Nome, true, null)));
        }

        return lista.OrderBy(b => b.De).ThenBy(b => b.HoraDe).ToList();
    }

    public async Task<IReadOnlyList<TimeOnly>> HorariosLivresAsync(Guid profissionalId, DateOnly data, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == data), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        return RegrasDaAgenda.HorariosLivres(agenda, data, doDia, bloqueios, Feriado(data), AgoraNaClinica).Select(h => h.Inicio).ToList();
    }

    public Task<FilaDoDia> FilaAsync(DateOnly data, CancellationToken ct = default) => FilaAsync(data, FiltroDaAgenda.Nenhum, ct);

    public async Task<FilaDoDia> FilaAsync(DateOnly data, FiltroDaAgenda filtro, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(filtro);
        // v104: toda leitura da fila de hoje por quem recebe no balcão lança a conta prevista que faltou (o preço passou a existir);
        // quem só vê a recepção só lê (a passada das 00h05, o Receber e a confirmação cobrem o resto). Falha não impede a leitura.
        if (data == Hoje && Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao))
        {
            await ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, () => ContaQueFaltou.LancarAsync(Dados, data, data, Autor, Agora, Hoje, Trilha, "na fila de hoje", ct), ct)
                .ConfigureAwait(false);
        }

        var todos = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data == data), ct).ConfigureAwait(false);
        var itens = filtro.Ativo ? todos.Where(a => filtro.AceitaHorario(a)).ToList() : todos;
        var preferencias = await PreferenciasAsync(ct).ConfigureAwait(false);
        // v100: as mensagens do balcão (wa.me) já abertas para os horários do dia, numa leitura só.
        var ids = itens.Select(a => a.AgendamentoId).ToList();
        var contatos = ids.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<ContatoDoAgendamento>()
            .Where(c => ids.Contains(c.AgendamentoId) && c.Meio == MeioDoContato.WhatsApp && c.Resultado == ResultadoDoContato.MensagemAberta)
            .Select(c => new { c.AgendamentoId, c.Observacao, c.RegistradoEm, c.RegistradoPorNome }), ct).ConfigureAwait(false);
        var peloWhatsApp = contatos.GroupBy(c => c.AgendamentoId).Select(g => g.OrderByDescending(c => c.RegistradoEm).First())
            .Where(c => Relacionamento.WhatsAppDoBalcao.DaObservacao(c.Observacao) is not null)
            .ToDictionary(c => c.AgendamentoId, c => new Relacionamento.MensagemAbertaNoBalcao(Relacionamento.WhatsAppDoBalcao.DaObservacao(c.Observacao)!.Value,
                c.RegistradoEm, c.RegistradoPorNome));
        return new FilaDoDia(data, Resumo(itens), itens, preferencias.LimiteDeEsperaEmMinutos, preferencias.ToleranciaDeAtrasoEmMinutos, todos.Count,
            FilaDoDia.QuemEspera(todos)) { PeloWhatsApp = peloWhatsApp };
    }

    public async Task<AgendamentoNaTela?> AgendamentoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Id == agendamentoId), ct).ConfigureAwait(false)).FirstOrDefault();
    }

    public async Task<DadosDaChegada?> PrepararChegadaAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var a = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false)).FirstOrDefault();
        if (a is null)
        {
            return null;
        }

        // O sistema preenche o que sabe (regra de UX 3): o endereço, o nascimento (a prioridade pela idade) e as condições de
        // prioridade — as deste horário ou, se nenhuma, as permanentes da última chegada.
        var pessoa = await Dados.PrimeiroAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Id == a.PacienteId)
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Endereco, Nascimento = f == null ? null : f.DataDeNascimento, TemFicha = f != null, PreCadastro = f != null && f.PreCadastro }, ct).ConfigureAwait(false);
        var prioridade = a.Condicoes;
        if (prioridade == CondicaoDePrioridade.Nenhuma)
        {
            var anteriores = await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(x => x.PacienteId == a.PacienteId && x.Id != a.AgendamentoId && x.ChegouEm != null)
                .OrderByDescending(x => x.ChegouEm).Select(x => x.Prioridade).Take(1), ct).ConfigureAwait(false);
            prioridade = anteriores.Count == 0 ? CondicaoDePrioridade.Nenhuma : anteriores[0] & RegrasDaFila.Permanentes;
        }

        var incompleta = pessoa is null || !pessoa.TemFicha || pessoa.Nascimento is null || pessoa.PreCadastro;
        if (a.ConvenioId is not { } convenio)
        {
            // v109: o particular com carteirinha ativa de operadora ANS ativa no cadastro: a chegada pergunta como vai pagar hoje.
            var doCadastro = await Dados.ListarAsync(
                from c in Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == a.PacienteId && c.Ativa)
                join v in Dados.Ler<ConvenioDeFaturamento>().Where(v => v.EhOperadoraAns && v.Situacao == SituacaoDoConvenio.Ativo) on c.ConvenioId equals v.Id
                select new CarteirinhaParaAviso(c.ConvenioId, c.Numero, c.Validade, c.Ativa), ct).ConfigureAwait(false);
            var cadastro = doCadastro.OrderByDescending(c => c.Validade ?? DateOnly.MaxValue).Select(c => RegrasDaAgenda.CarteirinhaDoDia(c.ConvenioId, doCadastro, a.Data) ?? c).FirstOrDefault();
            return new DadosDaChegada(a.AgendamentoId, a.Paciente, a.Telefone, null, null, null, cadastro?.Numero, cadastro?.Validade, null, pessoa?.Endereco, prioridade,
                pessoa?.Nascimento, incompleta, cadastro?.ConvenioId);
        }

        var carteirinhas = await Dados.ListarAsync(Dados.Ler<CarteirinhaDoPaciente>().Where(c => c.PacienteId == a.PacienteId && c.ConvenioId == convenio && c.Ativa), ct).ConfigureAwait(false);
        var doDia = RegrasDaAgenda.CarteirinhaDoDia(convenio, carteirinhas.Select(c => new CarteirinhaParaAviso(c.ConvenioId, c.Numero, c.Validade, c.Ativa)), a.Data);
        var id = doDia is null ? (Guid?)null : carteirinhas.First(c => c.Numero == doDia.Numero).Id;
        return new DadosDaChegada(a.AgendamentoId, a.Paciente, a.Telefone, convenio, a.Convenio, id, doDia?.Numero, doDia?.Validade, a.AvisoDeCarteirinha,
            pessoa?.Endereco, prioridade, pessoa?.Nascimento, incompleta);
    }

    public async Task<MinhaAgenda> MinhaAgendaAsync(DateOnly inicio, CancellationToken ct = default)
    {
        // Quem vê o consultório de todos (o Master, decisão do dono 19/11/2026) abre a agenda sem a permissão da própria agenda.
        if (!Usuario.Pode(Consultorio.PermissoesDoConsultorio.VerTodos)) ExigirLeitura(PermissoesDaRecepcao.VerPropriaAgenda);
        var hoje = Hoje;
        var vista = await Consultorio.ProfissionalEmVista.ResolverAsync(Dados, Usuario, ct).ConfigureAwait(false);
        if (vista.Nenhum)
        {
            return new MinhaAgenda(false, null, hoje, inicio, []);
        }

        if (vista.ProfissionalId is { } um)
        {
            return new MinhaAgenda(true, vista.Nome, hoje, inicio, await DiasAsync(um, inicio, ct).ConfigureAwait(false), false, vista.Eu, um);
        }

        // Todos: o mesmo dia de cada profissional com agenda, junto (os horários de todos, pelo horário; a coluna Profissional diz de quem).
        // v91: todo profissional ativo tem agenda (o horário da clínica), não só quem tinha grade gravada.
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).Select(p => p.Id), ct).ConfigureAwait(false);
        // CI da v98 (dc969420): o que é igual para todos (os bloqueios da semana, os profissionais e os tipos que dão a duração) é
        // lido UMA vez aqui, não uma vez por profissional (o Meu dia da gestão passava das 120 idas ao banco).
        var bloqueios = await BloqueiosAtivosAsync(inicio, inicio.AddDays(6), ct).ConfigureAwait(false);
        var ativos = await ProfissionaisAtivosAsync(ct).ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false);
        var porDia = new SortedDictionary<DateOnly, (bool Atende, int Livres, List<AgendamentoNaTela> Itens)>();
        foreach (var id in profissionais)
        {
            var duracao = DuracaoDoAgendar(ativos.FirstOrDefault(p => p.ProfissionalId == id)?.TipoMaisUsado, tipos);
            foreach (var d in await DiasAsync(id, inicio, ct, new LidoUmaVez(bloqueios, duracao)).ConfigureAwait(false))
            {
                var atual = porDia.TryGetValue(d.Data, out var x) ? x : (Atende: false, Livres: 0, Itens: new List<AgendamentoNaTela>());
                atual.Itens.AddRange(d.Agendamentos);
                porDia[d.Data] = (atual.Atende || d.Atende, atual.Livres + d.Livres, atual.Itens);
            }
        }

        var dias = porDia.Select(kv => new DiaNaSemana(kv.Key, kv.Value.Atende, null, kv.Value.Livres,
            kv.Value.Itens.OrderBy(a => a.Inicio).ThenBy(a => a.Profissional).ToList())).ToList();
        return new MinhaAgenda(true, "Todos os profissionais", hoje, inicio, dias, true, vista.Eu);
    }

    public async Task<IReadOnlyList<AtendimentoSemGuia>> AtendimentosSemGuiaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var itens = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Guia == GuiaDoAtendimento.Pendente), ct).ConfigureAwait(false);
        return itens.Select(a => new AtendimentoSemGuia(a.AgendamentoId, a.Paciente, a.Profissional, a.Convenio ?? "Convênio", a.Data, a.Inicio, a.Tipo,
            a.MotivoDaGuiaPendente ?? "A guia não foi criada.", a.AtendidoEm)).ToList();
    }

    public async Task<AvisosDaRecepcao> AvisosAsync(CancellationToken ct = default)
    {
        var hoje = Hoje;
        var amanha = GradeDaClinica.ProximoDiaDeAtendimento(await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false), Calendario, hoje.AddDays(1));
        int semConfirmar = 0, carteirinhas = 0, semGuia = 0;
        if (Usuario.Pode(PermissoesDaRecepcao.Ver))
        {
            semConfirmar = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == amanha && a.Situacao == SituacaoDoAgendamento.Agendado), ct).ConfigureAwait(false);
            var ate = hoje.AddDays(DiasParaConferirCarteirinha);
            var deConvenio = await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(a => a.Data >= hoje && a.Data <= ate && a.ConvenioId != null
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))
                .Select(a => new { a.PacienteId, a.ConvenioId, a.Data }), ct).ConfigureAwait(false);
            if (deConvenio.Count > 0)
            {
                var porPaciente = (await CarteirinhasAsync(deConvenio.Select(a => a.PacienteId).Distinct().ToList(), ct).ConfigureAwait(false)).ToLookup(c => c.PacienteId, c => c.ParaAviso());
                carteirinhas = deConvenio.Count(a => RegrasDaAgenda.AvisoDeCarteirinha(a.ConvenioId, porPaciente[a.PacienteId], a.Data) is not null);
            }
        }

        if (Usuario.Pode(PermissoesDoFaturamento.Ver))
        {
            semGuia = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Guia == GuiaDoAtendimento.Pendente), ct).ConfigureAwait(false);
        }

        return new AvisosDaRecepcao(amanha, semConfirmar, carteirinhas, semGuia);
    }

    public async Task<IReadOnlyList<AgendamentoNaTela>> PedemAcaoAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var hoje = Hoje;
        var amanha = Calendario.ProximoDiaUtil(hoje.AddDays(1));
        var ate = hoje.AddDays(DiasParaConferirCarteirinha);
        var itens = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= hoje && a.Data <= (ate > amanha ? ate : amanha)
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false);
        // As confirmações (pelo WhatsApp) aparecem no selo de cada horário da agenda: aqui fica só a carteirinha a pedir.
        return itens.Where(a => a.Data <= ate && a.AvisoDeCarteirinha is not null).ToList();
    }

    public async Task<IReadOnlyList<AgendamentoNaTela>> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        // Quem abre a ficha: a recepção e quem atende (o selo já aparece no Meu dia do profissional, v44). Nunca o valor da guia.
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(Consultorio.PermissoesDoConsultorio.Atender) && !Usuario.Pode(Consultorio.PermissoesDoConsultorio.VerTodos))
        {
            ExigirLeitura(PermissoesDaRecepcao.Ver);
        }

        return await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId), ct).ConfigureAwait(false);
    }

    public async Task<ListaFiltrada<AgendamentoNaTela>> PedemAcaoAsync(FiltroDaAgenda filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todos = await PedemAcaoAsync(ct).ConfigureAwait(false);
        return ListaFiltrada.De(todos.ToList(), a => filtro.AceitaHorario(a));
    }

    private static ResumoDoDia Resumo(IReadOnlyList<AgendamentoNaTela> itens) => new(
        itens.Count(a => a.Situacao != SituacaoDoAgendamento.Cancelado),
        itens.Count(a => a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido),
        itens.Count(a => a.Situacao == SituacaoDoAgendamento.Chegou),
        itens.Count(a => a.Situacao == SituacaoDoAgendamento.EmAtendimento),
        itens.Count(a => a.Situacao == SituacaoDoAgendamento.Atendido),
        itens.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou),
        itens.Count(a => a.Situacao == SituacaoDoAgendamento.Cancelado),
        itens.Count(a => a.Situacao is SituacaoDoAgendamento.Agendado or SituacaoDoAgendamento.Confirmado));

    /// <summary>A coluna do dia: os horários da grade (livres, bloqueados ou ocupados) e, entre eles, os encaixes e o que ficou fora da grade.</summary>
    private static List<HorarioDoDia> Horarios(AgendaDoProfissional? agenda, DateOnly data, List<AgendamentoNaTela> agendamentos, List<BloqueioDaAgenda> bloqueios,
        Guid profissionalId, IReadOnlyList<(TimeOnly Inicio, TimeOnly Fim)> livres, int? duracao)
    {
        var lista = new List<HorarioDoDia>();
        var usados = new HashSet<Guid>();
        foreach (var (inicio, fim) in agenda is null ? [] : ProcuraDeHorario.Passos(agenda, data, duracao))
        {
            var aqui = agendamentos.Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado && a.Inicio >= inicio && a.Inicio < fim).ToList();
            usados.UnionWith(aqui.Select(a => a.AgendamentoId));
            var bloqueio = bloqueios.FirstOrDefault(b => b.Cobre(profissionalId, data, inicio, fim))?.Motivo;
            lista.Add(new HorarioDoDia(inicio, fim, aqui.Count == 0 && livres.Any(l => l.Inicio == inicio), bloqueio, aqui));
        }

        foreach (var fora in agendamentos.Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado && !usados.Contains(a.AgendamentoId)).GroupBy(a => a.Inicio))
        {
            lista.Add(new HorarioDoDia(fora.Key, fora.Max(a => a.Fim), false, null, fora.ToList()));
        }

        return lista.OrderBy(h => h.Inicio).ToList();
    }

    /// <summary>O que a semana de vários profissionais lê uma vez só: os bloqueios e a duração dos livres de cada um.</summary>
    private sealed record LidoUmaVez(IReadOnlyList<BloqueioDaAgenda> Bloqueios, int? Duracao);

    private async Task<IReadOnlyList<DiaNaSemana>> DiasAsync(Guid profissionalId, DateOnly inicio, CancellationToken ct, LidoUmaVez? lido = null)
    {
        var fim = inicio.AddDays(6);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissionalId, ct).ConfigureAwait(false);
        var agendamentos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data >= inicio && a.Data <= fim), ct).ConfigureAwait(false);
        var naTela = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data >= inicio && a.Data <= fim
            && a.Situacao != SituacaoDoAgendamento.Cancelado), ct).ConfigureAwait(false)).ToLookup(a => a.Data);
        var bloqueios = lido?.Bloqueios ?? await BloqueiosAtivosAsync(inicio, fim, ct).ConfigureAwait(false);
        // v98-2: a Minha agenda e a semana oferecem os livres da grade da Agenda (a duração do tipo que ele mais marca, no passo dela).
        var duracao = lido is not null ? lido.Duracao
            : DuracaoDoAgendar((await ProfissionaisAtivosAsync(ct).ConfigureAwait(false)).FirstOrDefault(p => p.ProfissionalId == profissionalId)?.TipoMaisUsado,
                await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>(), ct).ConfigureAwait(false));
        var dias = new List<DiaNaSemana>();
        for (var d = inicio; d <= fim; d = d.AddDays(1))
        {
            var feriado = Feriado(d);
            var dia = d;
            var bloqueio = feriado is not null ? $"Feriado: {feriado}"
                : bloqueios.FirstOrDefault(b => b.DiaInteiro && b.Cobre(profissionalId, dia, TimeOnly.MinValue, TimeOnly.MaxValue))?.Motivo;
            // Sem grade, os horários do expediente (dono, 24/11/2026), como na grade da Agenda.
            var horarios = bloqueio is not null ? []
                : agenda is null
                    ? ProcuraDeHorario.LivresSemGrade(profissionalId, d, ProcuraDeHorario.DuracaoSemAgenda(agendamentos), agendamentos, bloqueios, feriado, AgoraNaClinica)
                        .Select(h => h.Inicio).ToList()
                    : RegrasDaAgenda.HorariosLivres(agenda, d, agendamentos.Where(a => a.Data == dia), bloqueios, feriado, AgoraNaClinica, duracao).Select(h => h.Inicio).ToList();
            dias.Add(new DiaNaSemana(d, agenda?.TurnoDo(d) is not null, bloqueio, horarios.Count, naTela[d].ToList(), horarios, agenda is null));
        }

        return dias;
    }

    /// <summary>A grade de verdade: a agenda sem nenhum dia (só a ligação com o usuário, feita em Usuários e acessos) conta
    /// como "sem grade" e ganha os livres do expediente (teste da v69 na homologação, 24/11).</summary>
    /// <summary>v91: a "grade" de cada profissional é o horário da clínica (a grade própria saiu de vez).</summary>
    private Task<Dictionary<Guid, AgendaDoProfissional>> GradesAsync(List<Guid> ids, CancellationToken ct) =>
        GradeDaClinica.DosProfissionaisAsync(Dados, ids, ct);

    private async Task<Dictionary<Guid, AgendaDoProfissional>> AgendasAsync(List<Guid> ids, CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);

    private async Task<List<ProfissionalNaAgenda>> ProfissionaisAtivosAsync(CancellationToken ct)
    {
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo), ct).ConfigureAwait(false);
        var ids = profissionais.Select(p => p.Id).ToList();
        var agendas = await AgendasAsync(ids, ct).ConfigureAwait(false);
        var daClinica = await GradeDaClinica.DoProfissionalAsync(Dados, Guid.Empty, ct).ConfigureAwait(false);
        var usuarios = agendas.Values.Where(a => a.UsuarioId is not null).Select(a => a.UsuarioId!.Value).ToList();
        var nomes = usuarios.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<Usuario>().Where(u => usuarios.Contains(u.Id)).Select(u => new { u.Id, u.Nome }), ct).ConfigureAwait(false))
            .ToDictionary(u => u.Id, u => u.Nome);
        // v95 (dono, 29/11: "Retirar todo vínculo de especialidade"): a agenda não lê especialidade. O tipo que o Agendar sugere é o que o
        // profissional mais marcou nos últimos 180 dias (dado, não palpite); sem histórico, RegrasDoFluxoDeAgendar.TipoPadrao decide.
        var desde = Hoje.AddDays(-180);
        var usos = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => ids.Contains(a.ProfissionalId) && a.TipoDeAtendimentoId != null && a.Data >= desde && a.Situacao != SituacaoDoAgendamento.Cancelado)
            .GroupBy(a => new { a.ProfissionalId, a.TipoDeAtendimentoId })
            .Select(g => new { g.Key.ProfissionalId, g.Key.TipoDeAtendimentoId, Vezes = g.Count() }), ct).ConfigureAwait(false);
        var maisUsado = usos.GroupBy(u => u.ProfissionalId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Vezes).ThenBy(x => x.TipoDeAtendimentoId).First().TipoDeAtendimentoId);
        return profissionais.OrderBy(p => p.Nome, StringComparer.Create(PtBr, true)).Select(p =>
        {
            agendas.TryGetValue(p.Id, out var a);
            // v91: sem grade própria; todo profissional "está configurado" e atende no horário da clínica, com a duração padrão.
            return new ProfissionalNaAgenda(p.Id, p.Nome, null, true, daClinica.DuracaoEmMinutos,
                daClinica.Turnos.Select(t => new TurnoInformado(t.Dia, t.Inicio, t.Fim, t.PausaDe, t.PausaAte)).ToList(),
                a?.ProcedimentoDaConsulta, a?.UsuarioId, a?.UsuarioId is { } u ? nomes.GetValueOrDefault(u) : null, [], maisUsado.GetValueOrDefault(p.Id));
        }).ToList();
    }
}
