using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A mesa da secretária (docs/decisoes/recepcao-mesa-da-secretaria.md). As regras moram no domínio: a presença
/// (<see cref="RegrasDaPresenca"/>), quem o imprevisto alcança e a proposta de remarcação (<see cref="RegrasDoImprevisto"/>),
/// o horário que cabe (<see cref="RegrasDaAgenda"/>, <see cref="ProcuraDeHorario"/>). A grade do dia (livres e quem da lista
/// de espera combina) vem da mesma leitura da agenda (<see cref="IConsultasDaAgenda.GradeDoDiaAsync"/>). Aqui se lê o que as
/// regras precisam e se grava cada ato inteiro, com a trilha, num salvamento só (UX 7).
/// </summary>
public sealed class ServicoDaMesa(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IConsultasDaAgenda agenda,
    IAvisoDeImprevistoAoPaciente? avisoPorMensagem = null)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaMesa
{
    private readonly IAvisoDeImprevistoAoPaciente _mensagem = avisoPorMensagem ?? new AvisoDeImprevistoDesligado();

    // ═════════════ Leitura ═════════════

    public async Task<MesaDoDia> MesaAsync(DateOnly data, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var hoje = Hoje;
        var grade = await agenda.GradeDoDiaAsync(data, null, null, ct).ConfigureAwait(false);
        var preferencias = await PreferenciasAsync(ct).ConfigureAwait(false);
        var itens = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data == data), ct).ConfigureAwait(false);
        var presencas = await Dados.ListarAsync(Dados.Ler<PresencaDoProfissional>().Where(p => p.Data == data), ct).ConfigureAwait(false);
        var imprevistos = await Dados.ListarAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.Data == data), ct).ConfigureAwait(false);
        var ids = grade.Colunas.Select(c => c.ProfissionalId).ToList();
        var agendas = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        var agora = Agora;
        var ehHoje = data == hoje;
        var horaDeAgora = ehHoje ? TimeOnly.FromDateTime(AgoraNaClinica) : (TimeOnly?)null;

        var profissionais = new List<ProfissionalNoDia>();
        var naoAtendem = 0;
        foreach (var coluna in grade.Colunas)
        {
            var doProfissional = itens.Where(a => a.ProfissionalId == coluna.ProfissionalId).ToList();
            var movimentos = presencas.Where(p => p.ProfissionalId == coluna.ProfissionalId).OrderBy(p => p.Em).ThenBy(p => p.RegistradoEm).ToList();
            var abertos = imprevistos.Where(i => i.ProfissionalId == coluna.ProfissionalId && i.Situacao == SituacaoDoImprevisto.Aberto).ToList();
            agendas.TryGetValue(coluna.ProfissionalId, out var ag);
            var turno = ag?.TurnoDo(data);
            var marcadosNoDia = doProfissional.Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado).ToList();
            if (turno is null && marcadosNoDia.Count == 0 && movimentos.Count == 0 && abertos.Count == 0)
            {
                naoAtendem++;
                continue;
            }

            var comeca = RegrasDaPresenca.Inicio(turno, marcadosNoDia.Where(a => !a.SemHorario).Select(a => a.Inicio));
            var termina = turno?.Fim ?? (marcadosNoDia.Count == 0 ? null : marcadosNoDia.Max(a => a.Fim));
            var temPacientes = doProfissional.Any(x => x.Aberto || x.Situacao == SituacaoDoAgendamento.Chegou);
            var situacao = ehHoje
                ? RegrasDaPresenca.Situacao(comeca, movimentos, abertos, agora, preferencias.ToleranciaDeAtrasoEmMinutos, temPacientes)
                : new SituacaoDoProfissional(abertos.Any(i => i.Tipo == TipoDeImprevisto.NaoVem) ? EstadoDoProfissional.NaoVem
                    : comeca is null ? EstadoDoProfissional.NaoAtendeHoje : EstadoDoProfissional.AindaNaoChegou, SaiAs: abertos.LastOrDefault(i => i.Tipo == TipoDeImprevisto.SaiAntes)?.SaiAs);
            var horariosDaGrade = ag is null || coluna.BloqueioDoDia is not null ? 0
                : ag.Horarios(data).Count(h => !bloqueios.Any(b => b.Cobre(coluna.ProfissionalId, data, h.Inicio, h.Fim)));
            var ocupa = marcadosNoDia.Where(a => !a.SemHorario && a.Situacao != SituacaoDoAgendamento.Faltou).ToList();
            var ocupacao = new OcupacaoDoDia(horariosDaGrade, ocupa.Count(a => !a.Encaixe), ocupa.Count(a => a.Encaixe), coluna.Livres.Count, coluna.Livres.Count(l => l.NaEspera > 0));
            var esperando = doProfissional.Where(a => a.Situacao == SituacaoDoAgendamento.Chegou).OrderBy(a => a.ChegouEm).ToList();
            var aChegar = doProfissional.Where(a => a.Aberto).OrderBy(a => a.Inicio).ToList();
            int? atrasoDaFila = null;
            if (horaDeAgora is { } h && esperando.FirstOrDefault(a => !a.SemHorario && a.Inicio < h) is { } primeiro)
            {
                atrasoDaFila = (int)(h - primeiro.Inicio).TotalMinutes;
            }

            var proximo = esperando.FirstOrDefault() ?? aChegar.FirstOrDefault();
            profissionais.Add(new ProfissionalNoDia(coluna.ProfissionalId, coluna.Profissional, coluna.Especialidade, comeca, termina, situacao, ocupacao, esperando.Count,
                doProfissional.Count(a => a.Situacao == SituacaoDoAgendamento.EmAtendimento), doProfissional.Count(a => a.Situacao == SituacaoDoAgendamento.Atendido),
                aChegar.Count, doProfissional.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou), atrasoDaFila, proximo?.Paciente, proximo?.Inicio,
                movimentos.Select(m => new MovimentoNaTela(m.Movimento, m.Em, m.RegistradoPorNome, m.Observacao)).ToList(),
                abertos.OrderByDescending(i => i.RegistradoEm).FirstOrDefault()?.Id, coluna.BloqueioDoDia));
        }

        // A ordem da mesa: quem pede ação primeiro, depois pela hora de começar.
        profissionais = profissionais.OrderBy(p => p.Situacao.PedeAcao ? 0 : 1).ThenBy(p => p.Comeca ?? TimeOnly.MaxValue)
            .ThenBy(p => p.Nome, StringComparer.Create(PtBr, true)).ToList();
        var naTela = await ImprevistosNaTelaAsync(imprevistos.OrderByDescending(i => i.Situacao == SituacaoDoImprevisto.Aberto).ThenByDescending(i => i.RegistradoEm).ToList(), ct)
            .ConfigureAwait(false);
        var linha = Linha(grade, profissionais.Select(p => p.ProfissionalId).ToHashSet(), itens, horaDeAgora);
        var ultima = await UltimaPassagemAsync(data, ct).ConfigureAwait(false);
        return new MesaDoDia(data, ehHoje, grade.Feriado, profissionais, naoAtendem, naTela, linha, ultima, await _mensagem.LigadoAsync(ct).ConfigureAwait(false),
            preferencias.ToleranciaDeAtrasoEmMinutos);
    }

    /// <summary>A linha do tempo: os trechos de cada profissional do dia (atendimentos, livres com a lista de espera, fechados).</summary>
    private static LinhaDoTempo Linha(GradeDaAgenda grade, HashSet<Guid> doDia, List<AgendamentoNaTela> itens, TimeOnly? agora)
    {
        var linhas = new List<LinhaDoProfissional>();
        foreach (var c in grade.Colunas.Where(c => doDia.Contains(c.ProfissionalId)))
        {
            var trechos = new List<TrechoNaLinha>();
            trechos.AddRange(c.Fechados.Select(f => new TrechoNaLinha(f.Inicio, f.Fim, TipoDeTrecho.Fechado, Motivo: f.Motivo)));
            trechos.AddRange(c.Livres.Select(l => new TrechoNaLinha(l.Inicio, l.Fim, TipoDeTrecho.Livre, NaEspera: l.NaEspera)));
            trechos.AddRange(c.Blocos.Select(b => b.Agendamento).Concat(itens.Where(a => a.ProfissionalId == c.ProfissionalId && a.SemHorario))
                .DistinctBy(a => a.AgendamentoId)
                .Where(a => a.Situacao != SituacaoDoAgendamento.Cancelado)
                .Select(a => new TrechoNaLinha(a.Inicio, a.Fim, TipoDeTrecho.Agendamento, a.AgendamentoId, a.Paciente, a.Situacao, a.Encaixe,
                    Passou: agora is { } h && a.Fim <= h)));
            linhas.Add(new LinhaDoProfissional(c.ProfissionalId, c.Profissional, c.Especialidade, c.TurnoInicio, c.TurnoFim, c.BloqueioDoDia,
                trechos.OrderBy(t => t.Inicio).ThenBy(t => t.Tipo).ToList()));
        }

        var de = grade.De;
        var ate = grade.Ate;
        foreach (var t in linhas.SelectMany(l => l.Trechos))
        {
            if (t.Inicio < de) de = new TimeOnly(t.Inicio.Hour, 0);
            if (t.Fim > ate) ate = t.Fim.Minute == 0 ? t.Fim : new TimeOnly(Math.Min(23, t.Fim.Hour + 1), 0);
        }

        var proxima = new ProximaHora(0, 0, 0);
        if (agora is { } a)
        {
            var fim = a.AddMinutes(60) < a ? TimeOnly.MaxValue : a.AddMinutes(60);
            var trechos = linhas.SelectMany(l => l.Trechos).ToList();
            proxima = new ProximaHora(
                itens.Count(x => x.Aberto && x.Inicio >= a && x.Inicio < fim),
                trechos.Count(t => t.Tipo == TipoDeTrecho.Livre && t.Inicio >= a && t.Inicio < fim),
                trechos.Count(t => t.Tipo == TipoDeTrecho.Livre && t.Inicio >= a && t.Inicio < fim && t.NaEspera > 0));
        }

        return new LinhaDoTempo(de, ate, agora, linhas, proxima);
    }

    private async Task<List<ImprevistoNaTela>> ImprevistosNaTelaAsync(List<ImprevistoDoProfissional> imprevistos, CancellationToken ct)
    {
        if (imprevistos.Count == 0)
        {
            return [];
        }

        var profissionais = imprevistos.Select(i => i.ProfissionalId).Distinct().ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => profissionais.Contains(p.Id)).Select(p => new { p.Id, p.Nome, p.Especialidade }), ct)
            .ConfigureAwait(false)).ToDictionary(p => p.Id);
        var ids = imprevistos.SelectMany(i => i.Afetados).Select(a => a.AgendamentoId).Distinct().ToList();
        var agora = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.AgendamentoId);
        return imprevistos.Select(i =>
        {
            var p = nomes.GetValueOrDefault(i.ProfissionalId);
            return new ImprevistoNaTela(i.Id, i.ProfissionalId, p?.Nome ?? "Profissional", p?.Especialidade, i.Data, i.Tipo, i.Descricao(), i.Motivo, i.Situacao,
                i.RegistradoEm, i.RegistradoPorNome, i.BloqueioId is not null, i.EncerradoEm, i.EncerradoPorNome, i.MotivoDoEncerramento,
                i.Afetados.OrderBy(a => a.InicioOriginal).Select(a => AfetadoNaTela(a, i, agora.GetValueOrDefault(a.AgendamentoId))).ToList());
        }).ToList();
    }

    private static AfetadoNaTela AfetadoNaTela(PacienteAfetado a, ImprevistoDoProfissional i, AgendamentoNaTela? agora)
    {
        string? agoraEm = null;
        if (agora is not null && (agora.Data != i.Data || agora.Inicio != a.InicioOriginal || agora.ProfissionalId != i.ProfissionalId))
        {
            agoraEm = $"{agora.Data.ToString("ddd dd/MM", PtBr)} às {agora.Inicio:HH\\:mm} com {agora.Profissional}";
        }

        return new AfetadoNaTela(a.AgendamentoId, a.PacienteId, agora?.Paciente ?? "Paciente", agora?.Telefone, a.InicioOriginal, a.AtrasoPrevisto, a.JaNaClinica,
            agora?.Situacao ?? SituacaoDoAgendamento.Cancelado, agoraEm, a.MeioDoAviso, a.Falou, a.AvisadoEm, a.AvisadoPorNome, a.Decisao, a.DetalheDaDecisao, a.DecididoEm,
            a.DecididoPorNome);
    }

    // ═════════════ Presença do profissional ═════════════

    public Task<Resultado<Guid>> RegistrarPresencaAsync(Guid profissionalId, MovimentoDoProfissional movimento, TimeOnly? hora, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarPresencaDoProfissional, async () =>
        {
            var nome = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => p.Nome),
                "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            var hoje = Hoje;
            var agora = Agora;
            var em = hora is { } h ? new DateTimeOffset(hoje.ToDateTime(h), agora.Offset) : agora;
            var doDia = await Dados.ListarAsync(Dados.Ler<PresencaDoProfissional>().Where(p => p.ProfissionalId == profissionalId && p.Data == hoje), ct).ConfigureAwait(false);
            var p = PresencaDoProfissional.Registrar(profissionalId, hoje, movimento, em, observacao, doDia, Autor, agora);
            Dados.Adicionar(p);

            // Chegou: o aviso de atraso deixa de valer (encerrado no mesmo salvamento); os afetados ficam como a recepção deixou.
            if (movimento == MovimentoDoProfissional.Chegou)
            {
                foreach (var i in await Dados.ListarAsync(Dados.Consultar<ImprevistoDoProfissional>()
                             .Where(i => i.ProfissionalId == profissionalId && i.Data == hoje && i.Tipo == TipoDeImprevisto.Atraso && i.Situacao == SituacaoDoImprevisto.Aberto), ct)
                             .ConfigureAwait(false))
                {
                    i.Encerrar($"{nome} chegou às {em:HH\\:mm}", Autor, agora);
                    Auditar("recepcao.imprevisto-encerrado", nameof(ImprevistoDoProfissional), i.Id, $"Atraso de {nome} encerrado: chegou às {em:HH\\:mm}");
                }
            }

            Auditar("recepcao.presenca", nameof(PresencaDoProfissional), p.Id, $"{nome}: {PresencaDoProfissional.Rotulo(movimento).ToLowerInvariant()} às {em:HH\\:mm}"
                + (hora is null ? string.Empty : $" (registrado às {agora:HH\\:mm})"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return p.Id;
        }, ct);

    // ═════════════ Imprevisto ═════════════

    public Task<Resultado<PrevisaoDoImprevisto>> PreverImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarImprevisto, async () =>
        {
            var (nome, _, tipo, chegada, afetados, _) = await CalcularAsync(dados, ct).ConfigureAwait(false);
            var pacientes = await PacientesAsync(afetados.Select(a => a.PacienteId).ToList(), ct).ConfigureAwait(false);
            var descricao = tipo switch
            {
                TipoDeImprevisto.Atraso => $"Vai atrasar {dados.MinutosDeAtraso} min (chega às {chegada:HH\\:mm})",
                TipoDeImprevisto.NaoVem => "Não vem",
                _ => $"Precisa sair às {dados.SaiAs:HH\\:mm}",
            };
            return new PrevisaoDoImprevisto(nome, descricao, chegada, afetados.Select(a =>
            {
                var p = pacientes.GetValueOrDefault(a.PacienteId);
                return new AfetadoNaTela(a.AgendamentoId, a.PacienteId, p.Nome ?? "Paciente", p.Telefone, a.Inicio, a.AtrasoPrevisto,
                    a.Situacao == SituacaoDoAgendamento.Chegou, a.Situacao, null, null, null, null, null, null, null, null, null);
            }).ToList());
        }, ct);

    public Task<Resultado<Guid>> RegistrarImprevistoAsync(DadosDoImprevisto dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarImprevisto, async () =>
        {
            var (nome, data, tipo, chegada, afetados, turno) = await CalcularAsync(dados, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.ProfissionalId == dados.ProfissionalId && i.Data == data && i.Tipo == tipo
                    && i.Situacao == SituacaoDoImprevisto.Aberto), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"Já há um imprevisto \"{ImprevistoDoProfissional.Rotulo(tipo).ToLowerInvariant()}\" aberto para {nome} neste dia: "
                    + "encerre o anterior antes de registrar outro.", "tipo");
            }

            var imprevisto = ImprevistoDoProfissional.Registrar(dados.ProfissionalId, data, tipo, dados.MinutosDeAtraso, dados.SaiAs, dados.Motivo, chegada, afetados, Autor, Agora);
            Dados.Adicionar(imprevisto);
            var resumo = $"{nome}: {imprevisto.Descricao().ToLowerInvariant()} em {data:dd/MM/yyyy}; {imprevisto.Afetados.Count} paciente(s) afetado(s)";

            // Fechar a agenda no período (não vem: o dia; sai antes: da saída ao fim do turno), para ninguém marcar ali.
            if (dados.FecharAgenda && tipo != TipoDeImprevisto.Atraso)
            {
                Exigir(PermissoesDaRecepcao.ConfigurarAgenda);
                var de = tipo == TipoDeImprevisto.SaiAntes ? dados.SaiAs : null;
                var ate = tipo == TipoDeImprevisto.SaiAntes ? (turno?.Fim is { } f && f > de!.Value ? f : new TimeOnly(23, 59)) : (TimeOnly?)null;
                var bloqueio = BloqueioDaAgenda.Criar(dados.ProfissionalId, data, data, de, ate, $"Imprevisto: {imprevisto.Descricao()}", Autor, Agora);
                Dados.Adicionar(bloqueio);
                imprevisto.LigarBloqueio(bloqueio.Id);
                Auditar("agenda.bloqueio", nameof(BloqueioDaAgenda), bloqueio.Id, $"Agenda de {nome} fechada em {data:dd/MM/yyyy} pelo imprevisto: {bloqueio.Motivo}");
                resumo += "; agenda fechada no período";
            }

            Auditar("recepcao.imprevisto", nameof(ImprevistoDoProfissional), imprevisto.Id, resumo, imprevisto.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return imprevisto.Id;
        }, ct);

    public Task<Resultado> EncerrarImprevistoAsync(Guid imprevistoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarImprevisto, async () =>
        {
            var i = await ImprevistoAsync(imprevistoId, ct).ConfigureAwait(false);
            i.Encerrar(motivo, Autor, Agora);
            Auditar("recepcao.imprevisto-encerrado", nameof(ImprevistoDoProfissional), i.Id, $"Imprevisto encerrado ({i.Descricao()}); {i.Pendentes} sem decisão", i.MotivoDoEncerramento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>O que o registro e a previsão calculam igual: o profissional, o dia, a chegada prevista e quem é alcançado.</summary>
    private async Task<(string Nome, DateOnly Data, TipoDeImprevisto Tipo, TimeOnly? Chegada, IReadOnlyList<AfetadoPrevisto> Afetados, TurnoDaAgenda? Turno)> CalcularAsync(
        DadosDoImprevisto dados, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var nome = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == dados.ProfissionalId).Select(p => p.Nome),
            "Escolha o profissional.", "profissional", ct).ConfigureAwait(false);
        if (dados.Tipo is not { } tipo)
        {
            throw new RegraVioladaException("Escolha o que aconteceu: vai atrasar, não vem ou precisa sair mais cedo.", "tipo");
        }

        var hoje = Hoje;
        var data = dados.Data ?? hoje;
        if (data < hoje)
        {
            throw new RegraVioladaException("O imprevisto é de hoje em diante.", "data");
        }

        if (tipo == TipoDeImprevisto.Atraso && data != hoje)
        {
            throw new RegraVioladaException("Atraso se registra no dia: para outro dia, registre que não vem ou que sai mais cedo.", "data");
        }

        RegrasDoImprevisto.Conferir(tipo, dados.MinutosDeAtraso, dados.SaiAs);
        var ag = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(a => a.Id == dados.ProfissionalId), ct).ConfigureAwait(false);
        var turno = ag?.TurnoDo(data);
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == dados.ProfissionalId && a.Data == data), ct).ConfigureAwait(false);
        var horarios = doDia.Select(a => new HorarioDoProfissionalNoDia(a.Id, a.PacienteId, a.Inicio, a.DuracaoEmMinutos, a.Situacao, a.SemHorario)).ToList();
        TimeOnly? chegada = null;
        if (tipo == TipoDeImprevisto.Atraso)
        {
            var inicio = RegrasDaPresenca.Inicio(turno, doDia.Where(a => a.Ocupa).Select(a => a.Inicio))
                ?? throw new RegraVioladaException($"{nome} não tem horário hoje: não há atraso a registrar.", "profissional");
            var presencas = await Dados.ListarAsync(Dados.Ler<PresencaDoProfissional>().Where(p => p.ProfissionalId == dados.ProfissionalId && p.Data == data), ct)
                .ConfigureAwait(false);
            if (RegrasDaPresenca.Ultimo(presencas) is MovimentoDoProfissional.Chegou or MovimentoDoProfissional.VoltouDaPausa)
            {
                throw new RegraVioladaException($"{nome} já está na clínica: o atraso é da fila, não do profissional.", "tipo");
            }

            chegada = RegrasDoImprevisto.ChegadaPrevista(inicio, TimeOnly.FromDateTime(AgoraNaClinica), dados.MinutosDeAtraso!.Value);
        }

        if (tipo == TipoDeImprevisto.SaiAntes && turno is not null && dados.SaiAs >= turno.Fim)
        {
            throw new RegraVioladaException($"O turno de {nome} termina às {turno.Fim:HH\\:mm}: a saída precisa ser antes disso.", "saiAs");
        }

        return (nome, data, tipo, chegada, RegrasDoImprevisto.Afetados(tipo, dados.MinutosDeAtraso, dados.SaiAs, chegada, horarios), turno);
    }

    // ═════════════ Ações em lote ═════════════

    public Task<Resultado<DesfechoDoLote>> AvisarAsync(AvisoEmLote aviso, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarImprevisto, async () =>
        {
            ArgumentNullException.ThrowIfNull(aviso);
            if (!Enum.IsDefined(aviso.Meio))
            {
                throw new RegraVioladaException("Escolha por onde avisou.", "meio");
            }

            var (i, escolhidos) = await EscolhidosAsync(aviso.ImprevistoId, aviso.Agendamentos, ct).ConfigureAwait(false);
            var profissional = await NomeAsync(i.ProfissionalId, ct).ConfigureAwait(false);
            var avisos = new List<string>();
            var porMensagem = aviso.PorMensagem && await _mensagem.LigadoAsync(ct).ConfigureAwait(false);
            if (aviso.PorMensagem && !porMensagem)
            {
                throw new RegraVioladaException("O envio de mensagem não está ligado: avise por telefone e registre.", "meio");
            }

            var feitos = 0;
            foreach (var (afetado, a) in escolhidos)
            {
                var falou = aviso.Falou;
                if (porMensagem)
                {
                    // Uma mensagem por paciente, quando a pessoa pede; nunca repetida sozinha. "Não sei" fica dito, nunca vira recusa.
                    var r = await _mensagem.AvisarAsync(new AvisoDeImprevisto(a.PacienteId, a.Id, i.ProfissionalId, a.Data, a.Inicio, i.Descricao()), ct).ConfigureAwait(false);
                    falou = r == RespostaDoAvisoDeImprevisto.Enviado;
                    if (r == RespostaDoAvisoDeImprevisto.Recusado) avisos.Add($"Mensagem para o horário das {a.Inicio:HH\\:mm} recusada: ligue para o paciente.");
                    if (r == RespostaDoAvisoDeImprevisto.NaoSei) avisos.Add($"Mensagem para o horário das {a.Inicio:HH\\:mm} sem confirmação: pode ter saído. Não reenvie; ligue se precisar.");
                }

                afetado.RegistrarAviso(aviso.Meio, falou, Autor, Agora);
                if (a.Aberto)
                {
                    Dados.Adicionar(ContatoDoAgendamento.Registrar(a, aviso.Meio, falou ? ResultadoDoContato.Avisado : ResultadoDoContato.NaoAtendeu,
                        Limitar($"{profissional}: {i.Descricao()}", ContatoDoAgendamento.ObservacaoMaxima), Autor, Agora));
                }

                if (aviso.Manter && falou && afetado.Pendente)
                {
                    afetado.Decidir(DecisaoSobreAfetado.Mantido, "Avisado; fica no horário", Autor, Agora);
                }

                feitos++;
            }

            Auditar("recepcao.imprevisto-aviso", nameof(ImprevistoDoProfissional), i.Id,
                $"{feitos} paciente(s) {(aviso.Falou || porMensagem ? "avisado(s)" : "sem resposta")} por {ContatoDoAgendamento.Rotulo(aviso.Meio).ToLowerInvariant()}"
                + (aviso.Manter ? "; ficam no horário" : string.Empty) + $" ({i.Descricao()} de {profissional})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new DesfechoDoLote(feitos, avisos);
        }, ct);

    public Task<Resultado<DesfechoDoLote>> ManterAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarImprevisto, async () =>
        {
            var (i, escolhidos) = await EscolhidosAsync(imprevistoId, agendamentos, ct).ConfigureAwait(false);
            foreach (var (afetado, _) in escolhidos)
            {
                afetado.Decidir(DecisaoSobreAfetado.Mantido, "Fica no horário", Autor, Agora);
            }

            Auditar("recepcao.imprevisto-mantido", nameof(ImprevistoDoProfissional), i.Id, $"{escolhidos.Count} paciente(s) ficam no horário ({i.Descricao()})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new DesfechoDoLote(escolhidos.Count, []);
        }, ct);

    public Task<Resultado<IReadOnlyList<RemarcacaoNaTela>>> ProporRemarcacaoAsync(PedidoDeRemarcacao pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ResolverEmLote, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var (i, escolhidos) = await EscolhidosAsync(pedido.ImprevistoId, pedido.Agendamentos, ct).ConfigureAwait(false);
            if (escolhidos.Any(e => e.Agendamento.SemHorario))
            {
                throw new RegraVioladaException("Quem chegou sem horário não se remarca: tire da seleção e combine no balcão.", "afetados");
            }

            var candidatos = await CandidatosAsync(i, pedido.Destino, pedido.ProfissionalId, ct).ConfigureAwait(false);
            var hoje = Hoje;
            var ids = candidatos.Select(c => c.Agenda.Id).ToList();
            var ate = hoje.AddDays(RegrasDoImprevisto.DiasDeProcura + 1);
            var doLote = escolhidos.Select(e => e.Agendamento.PacienteId).Distinct().ToList();
            var agendamentos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= hoje && a.Data <= ate
                && (ids.Contains(a.ProfissionalId) || doLote.Contains(a.PacienteId))), ct).ConfigureAwait(false);
            var bloqueios = await BloqueiosAtivosAsync(hoje, ate, ct).ConfigureAwait(false);
            var nomes = candidatos.ToDictionary(c => c.Agenda.Id, c => c.Nome);
            var chegada = i.ChegadaPrevista;
            bool Aceita(HorarioAchado h) => h.ProfissionalId != i.ProfissionalId || h.Data != i.Data || i.Tipo switch
            {
                TipoDeImprevisto.NaoVem => false,
                TipoDeImprevisto.SaiAntes => h.Fim <= i.SaiAs!.Value,
                _ => chegada is null || h.Inicio >= chegada.Value,
            };
            var propostas = RegrasDoImprevisto.Propor(escolhidos.Select(e => (e.Agendamento.Id, e.Agendamento.PacienteId, e.Agendamento.DuracaoEmMinutos)).ToList(),
                candidatos.Select(c => c.Agenda).ToList(), i.Data, Feriado, agendamentos, bloqueios, AgoraNaClinica, Aceita, Autor, Agora);
            var pacientes = await PacientesAsync(escolhidos.Select(e => e.Agendamento.PacienteId).ToList(), ct).ConfigureAwait(false);
            return (IReadOnlyList<RemarcacaoNaTela>)escolhidos.Zip(propostas, (e, p) => new RemarcacaoNaTela(e.Agendamento.Id,
                pacientes.GetValueOrDefault(e.Agendamento.PacienteId).Nome ?? "Paciente", e.Afetado.InicioOriginal, p.Horario?.ProfissionalId,
                p.Horario is { } h ? nomes.GetValueOrDefault(h.ProfissionalId) : null, p.Horario?.Data, p.Horario?.Inicio, p.SemHorario)).ToList();
        }, ct);

    public Task<Resultado<DesfechoDoLote>> RemarcarEmLoteAsync(Guid imprevistoId, IReadOnlyList<RemarcacaoConfirmada> remarcacoes, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ResolverEmLote, async () =>
        {
            ArgumentNullException.ThrowIfNull(remarcacoes);
            Exigir(PermissoesDaRecepcao.Agendar);
            var (i, escolhidos) = await EscolhidosAsync(imprevistoId, remarcacoes.Select(r => r.AgendamentoId).ToList(), ct).ConfigureAwait(false);
            var porId = remarcacoes.ToDictionary(r => r.AgendamentoId);
            var destinos = remarcacoes.Select(r => r.ProfissionalId).Distinct().ToList();
            var agendas = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(a => destinos.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
            var profissionais = (await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => destinos.Contains(p.Id)).Select(p => new { p.Id, p.Nome, p.Ativo }), ct)
                .ConfigureAwait(false)).ToDictionary(p => p.Id);
            var dias = remarcacoes.Select(r => r.Data).Distinct().ToList();
            var ocupados = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => destinos.Contains(a.ProfissionalId) && dias.Contains(a.Data)), ct).ConfigureAwait(false);
            var bloqueios = dias.Count == 0 ? [] : await BloqueiosAtivosAsync(dias.Min(), dias.Max(), ct).ConfigureAwait(false);
            var pacientes = await PacientesAsync(escolhidos.Select(e => e.Agendamento.PacienteId).ToList(), ct).ConfigureAwait(false);
            var feitos = new List<(Agendamento A, string Antes)>();
            foreach (var (afetado, a) in escolhidos)
            {
                var r = porId[a.Id];
                var quem = pacientes.GetValueOrDefault(a.PacienteId).Nome ?? "Paciente";
                if (!profissionais.TryGetValue(r.ProfissionalId, out var p) || !p.Ativo)
                {
                    throw new RegraVioladaException($"{quem}: o profissional escolhido não atende mais. Nada foi remarcado.", "afetados");
                }

                if (r.ProfissionalId != a.ProfissionalId && r.ProfissionalId != i.ProfissionalId
                    && !string.Equals(await EspecialidadeAsync(r.ProfissionalId, ct).ConfigureAwait(false), await EspecialidadeAsync(i.ProfissionalId, ct).ConfigureAwait(false),
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new RegraVioladaException($"{quem}: {p.Nome} é de outra especialidade. Nada foi remarcado.", "afetados");
                }

                // A mesma regra da agenda, contando os que este lote já remarcou (dois pacientes no mesmo horário: recusa tudo).
                var doDia = ocupados.Where(x => x.ProfissionalId == r.ProfissionalId && x.Data == r.Data && x.Id != a.Id).ToList();
                try
                {
                    RegrasDaAgenda.Conferir(new HorarioPedido(r.ProfissionalId, r.Data, r.Inicio, a.DuracaoEmMinutos, false, a.Id), agendas.GetValueOrDefault(r.ProfissionalId),
                        doDia, bloqueios, Feriado(r.Data), AgoraNaClinica);
                }
                catch (RegraVioladaException e)
                {
                    throw new RegraVioladaException($"{quem} ({r.Data:dd/MM} às {r.Inicio:HH\\:mm} com {p.Nome}): {e.Message} Nada foi remarcado.", "afetados");
                }

                var antes = $"{a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}";
                if (r.ProfissionalId == a.ProfissionalId)
                {
                    a.Remarcar(r.Data, r.Inicio, a.DuracaoEmMinutos, false);
                }
                else
                {
                    a.RemarcarCom(r.ProfissionalId, r.Data, r.Inicio, a.DuracaoEmMinutos, false);
                }

                ocupados.RemoveAll(x => x.Id == a.Id);
                ocupados.Add(a);
                afetado.Decidir(DecisaoSobreAfetado.Remarcado, $"Para {r.Data.ToString("ddd dd/MM", PtBr)} às {r.Inicio:HH\\:mm} com {p.Nome}", Autor, Agora);
                Auditar("agenda.remarcado", nameof(Agendamento), a.Id, $"Remarcado de {antes} para {r.Data:dd/MM/yyyy} às {r.Inicio:HH\\:mm} com {p.Nome} (imprevisto: {i.Descricao()})");
                feitos.Add((a, antes));
            }

            Auditar("recepcao.imprevisto-remarcados", nameof(ImprevistoDoProfissional), i.Id, $"{feitos.Count} paciente(s) remarcado(s) em lote ({i.Descricao()})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new DesfechoDoLote(feitos.Count, ["Avise cada paciente do horário novo (registre o aviso aqui)."]);
        }, ct);

    public Task<Resultado<DesfechoDoLote>> CancelarEmLoteAsync(Guid imprevistoId, IReadOnlyList<Guid> agendamentos, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ResolverEmLote, async () =>
        {
            Exigir(PermissoesDaRecepcao.Agendar);
            var (i, escolhidos) = await EscolhidosAsync(imprevistoId, agendamentos, ct).ConfigureAwait(false);
            if (escolhidos.Any(e => !e.Agendamento.Aberto))
            {
                throw new RegraVioladaException("Quem já está na sala de espera não se cancela daqui: converse no balcão e registre na fila. Nada foi cancelado.", "afetados");
            }

            foreach (var (afetado, a) in escolhidos)
            {
                a.Cancelar(motivo ?? string.Empty, Autor, Agora);
                afetado.Decidir(DecisaoSobreAfetado.Cancelado, a.MotivoDoCancelamento, Autor, Agora);
                Auditar("agenda.cancelado", nameof(Agendamento), a.Id, $"Horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} cancelado (imprevisto: {i.Descricao()})",
                    a.MotivoDoCancelamento);
            }

            Auditar("recepcao.imprevisto-cancelados", nameof(ImprevistoDoProfissional), i.Id, $"{escolhidos.Count} horário(s) cancelado(s) em lote ({i.Descricao()})",
                escolhidos[0].Agendamento.MotivoDoCancelamento);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new DesfechoDoLote(escolhidos.Count, []);
        }, ct);

    /// <summary>O imprevisto aberto e os afetados escolhidos (com o agendamento, para alterar), na ordem do horário original.</summary>
    private async Task<(ImprevistoDoProfissional Imprevisto, List<(PacienteAfetado Afetado, Agendamento Agendamento)> Escolhidos)> EscolhidosAsync(Guid imprevistoId,
        IReadOnlyList<Guid> agendamentos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(agendamentos);
        if (agendamentos.Count == 0)
        {
            throw new RegraVioladaException("Escolha pelo menos um paciente.", "afetados");
        }

        var i = await ImprevistoAsync(imprevistoId, ct).ConfigureAwait(false);
        i.ConferirAberto();
        var ids = agendamentos.Distinct().ToList();
        var afetados = ids.Select(i.Afetado).ToList();
        var lidos = (await Dados.ListarAsync(Dados.Consultar<Agendamento>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var lista = new List<(PacienteAfetado, Agendamento)>();
        foreach (var afetado in afetados.OrderBy(a => a.InicioOriginal))
        {
            var a = lidos.GetValueOrDefault(afetado.AgendamentoId) ?? throw new RegraVioladaException("Um dos horários não foi encontrado: recarregue a tela.", "afetados");
            lista.Add((afetado, a));
        }

        return (i, lista);
    }

    private Task<ImprevistoDoProfissional> ImprevistoAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<ImprevistoDoProfissional>().Where(i => i.Id == id), "Imprevisto não encontrado: recarregue a tela.", null, ct);

    /// <summary>As agendas candidatas, na ordem de procurar: o mesmo profissional, a mesma especialidade (ele primeiro) ou o escolhido.</summary>
    private async Task<List<(AgendaDoProfissional Agenda, string Nome)>> CandidatosAsync(ImprevistoDoProfissional i, DestinoDaRemarcacao destino, Guid? escolhido,
        CancellationToken ct)
    {
        var especialidade = await EspecialidadeAsync(i.ProfissionalId, ct).ConfigureAwait(false);
        var ativos = await Dados.ListarAsync(
            from p in Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo)
            join a in Dados.Ler<AgendaDoProfissional>() on p.Id equals a.Id
            select new { Agenda = a, p.Nome, p.Especialidade }, ct).ConfigureAwait(false);
        var lista = destino switch
        {
            DestinoDaRemarcacao.MesmoProfissional => ativos.Where(x => x.Agenda.Id == i.ProfissionalId).ToList(),
            DestinoDaRemarcacao.MesmaEspecialidade => ativos.Where(x => x.Agenda.Id != i.ProfissionalId && especialidade is not null
                    && string.Equals(x.Especialidade, especialidade, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.Nome, StringComparer.Create(PtBr, true)).ToList(),
            DestinoDaRemarcacao.Profissional => ativos.Where(x => x.Agenda.Id == escolhido).ToList(),
            _ => throw new RegraVioladaException("Escolha para onde remarcar.", "destino"),
        };
        if (destino == DestinoDaRemarcacao.Profissional && lista.Count == 1 && lista[0].Agenda.Id != i.ProfissionalId
            && !string.Equals(lista[0].Especialidade, especialidade, StringComparison.OrdinalIgnoreCase))
        {
            throw new RegraVioladaException($"{lista[0].Nome} é de outra especialidade: escolha alguém de {especialidade ?? "a mesma especialidade"}.", "destino");
        }

        return lista.Count == 0
            ? throw new RegraVioladaException(destino == DestinoDaRemarcacao.MesmaEspecialidade
                ? $"Nenhum outro profissional de {especialidade ?? "a mesma especialidade"} tem grade: remarque com o mesmo profissional."
                : "Este profissional não tem grade de atendimento: escolha outro destino.", "destino")
            : lista.Select(x => (x.Agenda, x.Nome)).ToList();
    }

    private async Task<string?> EspecialidadeAsync(Guid profissionalId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => p.Especialidade), ct).ConfigureAwait(false);

    private async Task<string> NomeAsync(Guid profissionalId, CancellationToken ct) =>
        await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId).Select(p => p.Nome), ct).ConfigureAwait(false) ?? "Profissional";

    private async Task<Dictionary<Guid, (string? Nome, string? Telefone)>> PacientesAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var lidos = await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => ids.Contains(c.Id))
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Id, c.Nome, NomeSocial = f == null ? null : f.NomeSocial, c.Telefone }, ct).ConfigureAwait(false);
        return lidos.ToDictionary(p => p.Id, p => ((string?)Paciente.NomeParaChamar(p.Nome, p.NomeSocial), (string?)p.Telefone));
    }

    // ═════════════ Passagem de turno ═════════════

    public async Task<ResumoDaPassagem> ResumoDaPassagemAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var (numeros, pendencias, naClinica) = await CalcularPassagemAsync(ct).ConfigureAwait(false);
        return new ResumoDaPassagem(Hoje, numeros, pendencias, naClinica, await UltimaPassagemAsync(Hoje, ct).ConfigureAwait(false));
    }

    public Task<Resultado<Guid>> PassarTurnoAsync(string? observacao, Guid? substitui, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.PassarTurno, async () =>
        {
            if (substitui is { } id && !await Dados.ExisteAsync(Dados.Ler<PassagemDeTurno>().Where(p => p.Id == id && p.Data == Hoje), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Só se corrige a passagem de hoje: recarregue a tela.", "substitui");
            }

            var (numeros, pendencias, _) = await CalcularPassagemAsync(ct).ConfigureAwait(false);
            var passagem = PassagemDeTurno.Registrar(Hoje, numeros, pendencias, observacao, substitui, Autor, Agora);
            Dados.Adicionar(passagem);
            Auditar("recepcao.passagem-de-turno", nameof(PassagemDeTurno), passagem.Id,
                $"Passagem de turno: {numeros.Atendidos} atendidos, {numeros.Faltas} faltas, {numeros.NaClinica} na clínica, {numeros.PendenciasAbertas} pendência(s)"
                + (substitui is null ? string.Empty : " (corrige a anterior)"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return passagem.Id;
        }, ct);

    private async Task<(NumerosDaPassagem Numeros, List<string> Pendencias, List<string> NaClinica)> CalcularPassagemAsync(CancellationToken ct)
    {
        var hoje = Hoje;
        var agora = Agora;
        var itens = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.Data == hoje), ct).ConfigureAwait(false);
        var pendencias = new List<string>();
        var naClinica = itens.Where(a => a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento).OrderBy(a => a.ChegouEm)
            .Select(a => $"{a.Paciente} · {a.Profissional} · " + (a.Situacao == SituacaoDoAgendamento.EmAtendimento ? "em atendimento"
                : $"espera há {(int)RegrasDaFila.Espera(a.ChegouEm ?? agora, agora).TotalMinutes} min"))
            .ToList();
        if (naClinica.Count > 0) pendencias.Add($"{naClinica.Count} paciente(s) ainda na clínica");
        var aChegar = itens.Count(a => a.Aberto);
        var atrasados = itens.Count(a => a.Aberto && RegrasDaFila.MinutosDeAtraso(a.Data, a.Inicio, a.Aberto, a.SemHorario, AgoraNaClinica, 0) is > 0);
        if (atrasados > 0) pendencias.Add($"{atrasados} horário(s) já passaram sem chegada nem falta registrada");

        var imprevistos = await Dados.ListarAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.Data >= hoje && i.Situacao == SituacaoDoImprevisto.Aberto), ct)
            .ConfigureAwait(false);
        var semDecisao = imprevistos.Sum(i => i.Pendentes);
        if (semDecisao > 0)
        {
            var nomes = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Select(p => new { p.Id, p.Nome }), ct).ConfigureAwait(false);
            foreach (var i in imprevistos.Where(i => i.Pendentes > 0))
            {
                pendencias.Add($"Imprevisto de {nomes.FirstOrDefault(n => n.Id == i.ProfissionalId)?.Nome ?? "profissional"} ({i.Descricao().ToLowerInvariant()}"
                    + (i.Data == hoje ? string.Empty : $", {i.Data:dd/MM}") + $"): {i.Pendentes} paciente(s) sem decisão");
            }
        }

        var amanha = Calendario.ProximoDiaUtil(hoje.AddDays(1));
        var semConfirmar = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.Data == amanha && a.Situacao == SituacaoDoAgendamento.Agendado), ct).ConfigureAwait(false);
        if (semConfirmar > 0) pendencias.Add($"{semConfirmar} horário(s) de {amanha.ToString("ddd dd/MM", PtBr)} sem confirmação");

        // O balcão: só o que a recepção já vê (os PRÓPRIOS recebimentos de hoje, contados por forma, nunca somados: o caixa fecha às cegas).
        var eu = Usuario.Id;
        var recebimentos = eu is null ? [] : await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.RecebidoPorId == eu && r.Data == hoje), ct).ConfigureAwait(false);
        var validos = recebimentos.Where(r => !r.Estornado).ToList();
        var porForma = validos.SelectMany(r => r.Partes.Select(p => p.Forma).Distinct()).GroupBy(f => f).OrderBy(g => g.Key)
            .Select(g => $"{Maiuscula(RegrasDoBalcao.Nome(g.Key))}: {g.Count()}").ToList();
        var caixaAberto = eu is not null && await Dados.ExisteAsync(Dados.Ler<CaixaDoBalcao>().Where(c => c.OperadorId == eu && c.FechadoEm == null), ct).ConfigureAwait(false);
        if (caixaAberto) pendencias.Add("Seu caixa do balcão está aberto: feche antes de sair");

        var numeros = new NumerosDaPassagem(itens.Count(a => a.Situacao != SituacaoDoAgendamento.Cancelado), itens.Count(a => a.Situacao == SituacaoDoAgendamento.Atendido),
            itens.Count(a => a.Situacao == SituacaoDoAgendamento.Faltou), itens.Count(a => a.Situacao == SituacaoDoAgendamento.Cancelado), naClinica.Count, aChegar,
            pendencias.Count, validos.Count, porForma.Count == 0 ? null : string.Join(" · ", porForma), caixaAberto);
        return (numeros, pendencias, naClinica);
    }

    private async Task<PassagemNaTela?> UltimaPassagemAsync(DateOnly data, CancellationToken ct)
    {
        // A que vale é a mais nova que ninguém corrigiu (a correção aponta a anterior; nada se apaga).
        static PassagemDeTurno? Vigente(List<PassagemDeTurno> lista) =>
            lista.Where(x => !lista.Any(y => y.SubstituiId == x.Id)).OrderByDescending(x => x.RegistradaEm).FirstOrDefault();
        var p = Vigente(await Dados.ListarAsync(Dados.Ler<PassagemDeTurno>().Where(x => x.Data == data), ct).ConfigureAwait(false));
        if (p is null && data == Hoje)
        {
            // Ao abrir o dia, o turno de hoje lê a última passagem (a do último dia que teve, quando hoje ainda não houve).
            var anterior = await Dados.PrimeiroAsync(Dados.Ler<PassagemDeTurno>().Where(x => x.Data < data).OrderByDescending(x => x.Data).Select(x => (DateOnly?)x.Data), ct)
                .ConfigureAwait(false);
            if (anterior is { } dia)
            {
                p = Vigente(await Dados.ListarAsync(Dados.Ler<PassagemDeTurno>().Where(x => x.Data == dia), ct).ConfigureAwait(false));
            }
        }

        return p is null ? null : new PassagemNaTela(p.Id, p.Data, p.RegistradaEm, p.RegistradaPorNome,
            new NumerosDaPassagem(p.Agendados, p.Atendidos, p.Faltas, p.Cancelados, p.NaClinica, p.AChegar, p.PendenciasAbertas, p.Recebimentos, p.RecebimentosPorForma,
                p.CaixaAberto), p.ListaDePendencias(), p.Observacao, p.SubstituiId is not null);
    }

    private static string Maiuscula(string s) => s.Length == 0 ? s : char.ToUpper(s[0], CultureInfo.GetCultureInfo("pt-BR")) + s[1..];

    private static string Limitar(string s, int maximo) => s.Length <= maximo ? s : s[..(maximo - 1)] + "…";
}
