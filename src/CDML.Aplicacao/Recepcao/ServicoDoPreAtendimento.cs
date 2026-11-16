using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O pré-atendimento: a autorização prévia do convênio (a regra é a do cadastro do convênio; a senha segue para a guia) e a
/// ligação recebida. A confirmação de presença é só pelo WhatsApp (decisão do dono, 15/11/2026): a fila de ligações de
/// confirmação saiu inteira; as confirmações e os pedidos dos pacientes moram em <see cref="WhatsApp.IServicoDoWhatsApp"/>. A regra da
/// autorização mora em <see cref="RegrasDaAutorizacaoPrevia"/>; aqui se lê o que ela precisa e se grava com a trilha, num
/// salvamento só.
/// </summary>
public sealed class ServicoDoPreAtendimento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoPreAtendimento, IConsultasDoPreAtendimento
{
    // ───────────── Autorização prévia ─────────────

    public Task<Resultado> PedirAutorizacaoAsync(Guid agendamentoId, string? protocolo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AutorizacaoPrevia, async () =>
        {
            var (a, codigo, registro) = await ParaAutorizarAsync(agendamentoId, ct).ConfigureAwait(false);
            if (registro is null)
            {
                registro = AutorizacaoDoAgendamento.Pedir(a, codigo, protocolo, Autor, Agora);
                Dados.Adicionar(registro);
            }
            else
            {
                registro.PedirDeNovo(a, protocolo, Autor, Agora);
            }

            Auditar("autorizacao.pedida", nameof(Agendamento), a.Id,
                $"Autorização pedida ao convênio para o horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}" + (registro.Pedidos > 1 ? $" ({registro.Pedidos}º pedido)" : string.Empty)
                + (registro.Protocolo is { } p ? $"; protocolo {p}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarAutorizadaAsync(Guid agendamentoId, DadosDaAutorizacaoPrevia dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AutorizacaoPrevia, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var (a, codigo, registro) = await ParaAutorizarAsync(agendamentoId, ct).ConfigureAwait(false);
            if (registro is null)
            {
                // A resposta chegou sem pedido registrado (o paciente trouxe a senha): o pedido e a resposta entram juntos.
                registro = AutorizacaoDoAgendamento.Pedir(a, codigo, null, Autor, Agora);
                Dados.Adicionar(registro);
            }

            registro.Autorizar(a, dados.Senha, dados.Data, dados.Validade, Autor, Agora);
            Auditar("autorizacao.autorizada", nameof(Agendamento), a.Id,
                $"Convênio autorizou o horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}: senha registrada" + (registro.ValidadeDaSenha is { } v ? $", válida até {v:dd/MM/yyyy}" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarNegadaAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AutorizacaoPrevia, async () =>
        {
            var (a, codigo, registro) = await ParaAutorizarAsync(agendamentoId, ct).ConfigureAwait(false);
            if (registro is null)
            {
                registro = AutorizacaoDoAgendamento.Pedir(a, codigo, null, Autor, Agora);
                Dados.Adicionar(registro);
            }

            registro.Negar(a, motivo, Autor, Agora);
            Auditar("autorizacao.negada", nameof(Agendamento), a.Id, $"Convênio negou a autorização do horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", registro.MotivoDaNegativa);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(FiltroDasAutorizacoes filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var todas = await AutorizacoesAsync(ct).ConfigureAwait(false);
        var hoje = Hoje;
        return new FilaDeAutorizacoesPrevias(todas.Itens.Where(l => filtro.Aceita(l, hoje)).ToList(), todas.Itens.Count);
    }

    public async Task<FilaDeAutorizacoesPrevias> AutorizacoesAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && !Usuario.Pode(PermissoesDaRecepcao.AutorizacaoPrevia))
        {
            ExigirLeitura(PermissoesDaRecepcao.AutorizacaoPrevia);
        }

        var hoje = Hoje;
        var ate = hoje.AddDays(RegrasDaAutorizacaoPrevia.DiasAFrente);
        var brutos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= hoje && a.Data <= ate && a.ConvenioId != null
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false);
        var autorizacoes = await AutorizacoesDosHorariosAsync(brutos, ct).ConfigureAwait(false);
        if (autorizacoes.Count == 0)
        {
            return new FilaDeAutorizacoesPrevias([]);
        }

        var ids = autorizacoes.Keys.ToList();
        var naTela = await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false);
        var tipos = await TiposAsync(brutos, ct).ConfigureAwait(false);
        var porId = brutos.ToDictionary(a => a.Id);
        var veSenha = Usuario.Pode(PermissoesDoFaturamento.Ver);
        var itens = naTela.Select(a =>
            {
                var au = autorizacoes[a.AgendamentoId];
                var r = au.Registro is { } x && x.ConvenioId == a.ConvenioId ? x : null;
                var bruto = porId[a.AgendamentoId];
                var tipo = bruto.TipoDeAtendimentoId is { } t && tipos.TryGetValue(t, out var tp) ? tp.Nome : Agendamento.Rotulo(a.Tipo);
                return new LinhaDeAutorizacaoPrevia(a, tipo, au.Codigo, au.Estado, RegrasDaAutorizacaoPrevia.Urgente(au.Estado, a.Data, hoje),
                    RegrasDaAutorizacaoPrevia.Prazo(a.Data, hoje), r?.Protocolo, r?.PedidaEm, r?.PedidaPorNome, r?.Pedidos ?? 0, r?.Senha is not null,
                    veSenha ? r?.Senha : null, r?.DataDaAutorizacao, r?.ValidadeDaSenha, r?.MotivoDaNegativa, r?.RespondidaEm, r?.RespondidaPorNome);
            })
            .OrderBy(l => l.Estado == EstadoDaAutorizacaoPrevia.Autorizada).ThenBy(l => l.Agendamento.Data).ThenBy(l => l.Estado).ThenBy(l => l.Agendamento.Inicio)
            .ToList();
        return new FilaDeAutorizacoesPrevias(itens);
    }

    public async Task<AvisosDoPreAtendimento> AvisosAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.AutorizacaoPrevia))
        {
            return new AvisosDoPreAtendimento(0, null);
        }

        var hoje = Hoje;
        var ate = hoje.AddDays(RegrasDaAutorizacaoPrevia.DiasDeAlerta);
        var brutos = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.Data >= hoje && a.Data <= ate && a.ConvenioId != null
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false);
        var autorizacoes = await AutorizacoesDosHorariosAsync(brutos, ct).ConfigureAwait(false);
        var urgentes = brutos.Where(a => autorizacoes.TryGetValue(a.Id, out var au) && RegrasDaAutorizacaoPrevia.Urgente(au.Estado, a.Data, hoje)).ToList();
        return new AvisosDoPreAtendimento(urgentes.Count, urgentes.Count == 0 ? null : urgentes.Min(a => a.Data));
    }

    // ───────────── Ligação recebida ─────────────

    public Task<Resultado<Guid>> RegistrarLigacaoAsync(DadosDaLigacao dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarLigacao, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            string? nome = null;
            if (dados.PacienteId is { } pacienteId && pacienteId != Guid.Empty)
            {
                nome = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Nome),
                    "Paciente não encontrado: busque de novo.", "paciente", ct).ConfigureAwait(false);
                if (dados.AgendamentoId is { } agId && !await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(a => a.Id == agId && a.PacienteId == pacienteId), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException("Este horário não é deste paciente: escolha de novo.", "agendamento");
                }
            }

            var ligacao = LigacaoRecebida.Registrar(dados.PacienteId, dados.Motivo, dados.PacienteId is null ? null : dados.AgendamentoId, dados.Observacao, Autor, Agora);
            Dados.Adicionar(ligacao);
            Auditar("ligacao.recebida", nameof(LigacaoRecebida), ligacao.Id, $"Ligação recebida ({LigacaoRecebida.Rotulo(ligacao.Motivo)}){(nome is null ? string.Empty : $" de {nome}")}",
                ligacao.Observacao);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return ligacao.Id;
        }, ct);

    /// <summary>O período mais longo que a lista de ligações lê de uma vez.</summary>
    public const int DiasNoPeriodoDasLigacoes = 92;

    public async Task<LigacoesDoPeriodo> LigacoesAsync(FiltroDasLigacoes filtro, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        ArgumentNullException.ThrowIfNull(filtro);
        var hoje = Hoje;
        var ateDia = filtro.Periodo.Ate ?? hoje;
        var deDia = filtro.Periodo.De ?? (filtro.Periodo.Ate is null ? hoje : ateDia);
        if (ateDia.DayNumber - deDia.DayNumber >= DiasNoPeriodoDasLigacoes)
        {
            deDia = ateDia.AddDays(-(DiasNoPeriodoDasLigacoes - 1));
        }

        var de = new DateTimeOffset(deDia.ToDateTime(TimeOnly.MinValue), DiaEmBrasilia.Deslocamento).ToUniversalTime();
        var ate = new DateTimeOffset(ateDia.ToDateTime(TimeOnly.MinValue), DiaEmBrasilia.Deslocamento).ToUniversalTime().AddDays(1);
        var todas = await LigacoesAsync(Dados.Ler<LigacaoRecebida>().Where(l => l.RecebidaEm >= de && l.RecebidaEm < ate), ct).ConfigureAwait(false);
        var ligacoes = todas.Where(filtro.Aceita).ToList();
        var porMotivo = ligacoes.GroupBy(l => l.Motivo).Select(g => new ContagemPorMotivo(g.Key, g.Count())).OrderByDescending(c => c.Quantas).ThenBy(c => c.Motivo).ToList();
        var porHora = ligacoes.GroupBy(l => l.Em.ToOffset(DiaEmBrasilia.Deslocamento).Hour).Select(g => new ContagemPorHora(g.Key, g.Count())).OrderBy(c => c.Hora).ToList();
        var atendentes = todas.Select(l => l.Por).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.Create(PtBr, true)).ToList();
        return new LigacoesDoPeriodo(deDia, ateDia, ligacoes, todas.Count, porMotivo, porHora, atendentes);
    }

    public async Task<LigacoesDoDia> LigacoesDoDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var de = new DateTimeOffset(dia.ToDateTime(TimeOnly.MinValue), DiaEmBrasilia.Deslocamento).ToUniversalTime();
        var ate = de.AddDays(1);
        var ligacoes = await LigacoesAsync(Dados.Ler<LigacaoRecebida>().Where(l => l.RecebidaEm >= de && l.RecebidaEm < ate), ct).ConfigureAwait(false);
        var porMotivo = ligacoes.GroupBy(l => l.Motivo).Select(g => new ContagemPorMotivo(g.Key, g.Count())).OrderByDescending(c => c.Quantas).ThenBy(c => c.Motivo).ToList();
        var porHora = ligacoes.GroupBy(l => l.Em.ToOffset(DiaEmBrasilia.Deslocamento).Hour).Select(g => new ContagemPorHora(g.Key, g.Count())).OrderBy(c => c.Hora).ToList();
        return new LigacoesDoDia(dia, ligacoes, porMotivo, porHora);
    }

    public async Task<PacienteAoTelefone?> PacienteAoTelefoneAsync(Guid pacienteId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var pessoa = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente)
            .Select(c => new { c.Nome, c.Telefone }), ct).ConfigureAwait(false);
        if (pessoa is null)
        {
            return null;
        }

        var hoje = Hoje;
        var fichas = await FichasAsync([pacienteId], ct).ConfigureAwait(false);
        var ficha = fichas.GetValueOrDefault(pacienteId);
        var proximos = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Data >= hoje
            && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado)), ct).ConfigureAwait(false)).Take(10).ToList();
        var ids = proximos.Select(p => p.AgendamentoId).ToList();
        var brutos = ids.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false);
        var autorizacoes = await AutorizacoesDosHorariosAsync(brutos, ct).ConfigureAwait(false);
        var pendencias = new List<string>();
        pendencias.AddRange(proximos.Where(p => p.AvisoDeCarteirinha is not null).Select(p => p.AvisoDeCarteirinha!).Distinct());
        pendencias.AddRange(proximos.Where(p => autorizacoes.TryGetValue(p.AgendamentoId, out var au) && RegrasDaAutorizacaoPrevia.PedeAcao(au.Estado))
            .Select(p => $"Autorização do convênio para {p.Data:dd/MM} às {p.Inicio:HH\\:mm}: {RegrasDaAutorizacaoPrevia.Rotulo(autorizacoes[p.AgendamentoId].Estado).ToLower(PtBr)}"));
        var faltas = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Situacao == SituacaoDoAgendamento.Faltou), ct).ConfigureAwait(false);
        var ultima = (await LigacoesAsync(Dados.Ler<LigacaoRecebida>().Where(l => l.PacienteId == pacienteId).OrderByDescending(l => l.RecebidaEm).Take(1), ct).ConfigureAwait(false))
            .FirstOrDefault();
        var aCompletar = ficha is null ? RegrasDaConfirmacao.ACompletar(false, false, pessoa.Telefone, null, false)
            : RegrasDaConfirmacao.ACompletar(ficha.TemCpf, ficha.TemNascimento, pessoa.Telefone, ficha.OutroTelefone, ficha.ConsenteWhatsApp);
        return new PacienteAoTelefone(pacienteId, Paciente.NomeParaChamar(pessoa.Nome, ficha?.NomeSocial), pessoa.Telefone, ficha?.OutroTelefone, ficha?.Responsavel, faltas,
            proximos, pendencias, aCompletar, ultima);
    }

    // ───────────── Apoio ─────────────

    private Task<Agendamento> AgendamentoParaAlterarAsync(Guid id, CancellationToken ct) =>
        ObterAsync(Dados.Consultar<Agendamento>().Where(a => a.Id == id), "Agendamento não encontrado: recarregue a tela.", null, ct);

    /// <summary>
    /// O horário, o código pedido e o registro (para alterar). Recusa quando o horário não precisa de autorização pelo cadastro
    /// do convênio: a tela só oferece o que a regra pede.
    /// </summary>
    private async Task<(Agendamento Agendamento, string? Codigo, AutorizacaoDoAgendamento? Registro)> ParaAutorizarAsync(Guid agendamentoId, CancellationToken ct)
    {
        var a = await AgendamentoParaAlterarAsync(agendamentoId, ct).ConfigureAwait(false);
        if (a.ConvenioId is not { } convenioId)
        {
            throw new RegraVioladaException("Este horário é particular: não há autorização de convênio a pedir.", "convenio");
        }

        var convenio = await Dados.PrimeiroAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenioId), ct).ConfigureAwait(false);
        var agenda = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == a.ProfissionalId).Select(x => x.ProcedimentoDaConsulta), ct).ConfigureAwait(false);
        var codigo = RegrasDaAutorizacaoPrevia.CodigoDoHorario(a.Tipo, a.CodigoDoProcedimento, agenda);
        if (!RegrasDaAutorizacaoPrevia.Exige(convenio, codigo))
        {
            throw new RegraVioladaException("Pelo cadastro do convênio, este atendimento não precisa de autorização prévia.", "convenio");
        }

        var registro = await Dados.PrimeiroAsync(Dados.Consultar<AutorizacaoDoAgendamento>().Where(r => r.AgendamentoId == agendamentoId), ct).ConfigureAwait(false);
        return (a, codigo, registro);
    }

    /// <summary>
    /// Para cada horário de convênio que precisa de autorização (pela regra do cadastro do convênio), o código, o registro e o
    /// estado. Os que não precisam ficam de fora.
    /// </summary>
    private async Task<Dictionary<Guid, (string? Codigo, AutorizacaoDoAgendamento? Registro, EstadoDaAutorizacaoPrevia Estado)>> AutorizacoesDosHorariosAsync(
        IReadOnlyCollection<Agendamento> horarios, CancellationToken ct)
    {
        var resultado = new Dictionary<Guid, (string?, AutorizacaoDoAgendamento?, EstadoDaAutorizacaoPrevia)>();
        var deConvenio = horarios.Where(a => a.ConvenioId is not null).ToList();
        if (deConvenio.Count == 0)
        {
            return resultado;
        }

        var convenioIds = deConvenio.Select(a => a.ConvenioId!.Value).Distinct().ToList();
        var convenios = (await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => convenioIds.Contains(c.Id)), ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        if (!convenios.Values.Any(c => c.ExigeAutorizacao != ExigenciaDeAutorizacao.Nunca))
        {
            return resultado;
        }

        var profissionais = deConvenio.Select(a => a.ProfissionalId).Distinct().ToList();
        var consultas = (await Dados.ListarAsync(Dados.Ler<AgendaDoProfissional>().Where(x => profissionais.Contains(x.Id)).Select(x => new { x.Id, x.ProcedimentoDaConsulta }), ct)
            .ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.ProcedimentoDaConsulta);
        var ids = deConvenio.Select(a => a.Id).ToList();
        var registros = (await Dados.ListarAsync(Dados.Ler<AutorizacaoDoAgendamento>().Where(r => ids.Contains(r.AgendamentoId)), ct).ConfigureAwait(false))
            .ToDictionary(r => r.AgendamentoId);
        foreach (var a in deConvenio)
        {
            var codigo = RegrasDaAutorizacaoPrevia.CodigoDoHorario(a.Tipo, a.CodigoDoProcedimento, consultas.GetValueOrDefault(a.ProfissionalId));
            if (!RegrasDaAutorizacaoPrevia.Exige(convenios.GetValueOrDefault(a.ConvenioId!.Value), codigo))
            {
                continue;
            }

            var registro = registros.GetValueOrDefault(a.Id);
            resultado[a.Id] = (codigo, registro, RegrasDaAutorizacaoPrevia.Estado(registro, a.ConvenioId, a.Data));
        }

        return resultado;
    }

    private sealed record FichaParaLigar(string? NomeSocial, string? OutroTelefone, string? Responsavel, bool TemCpf, bool TemNascimento, bool ConsenteWhatsApp);

    private async Task<Dictionary<Guid, FichaParaLigar>> FichasAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct)
    {
        if (pacientes.Count == 0)
        {
            return [];
        }

        var linhas = await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id))
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fs
            from f in fs.DefaultIfEmpty()
            select new
            {
                c.Id, c.Documento, ConsenteWhatsApp = c.Consentimento.WhatsApp, NomeSocial = f == null ? null : f.NomeSocial,
                Outro = f == null ? null : f.TelefoneSecundario, Responsavel = f == null ? null : f.ResponsavelNome, Nascimento = f == null ? null : f.DataDeNascimento,
            }, ct).ConfigureAwait(false);
        return linhas.ToDictionary(l => l.Id, l => new FichaParaLigar(l.NomeSocial, string.IsNullOrWhiteSpace(l.Outro) ? null : l.Outro, l.Responsavel,
            !string.IsNullOrWhiteSpace(l.Documento), l.Nascimento is not null, l.ConsenteWhatsApp));
    }

    private async Task<Dictionary<Guid, (string Nome, string? Preparo)>> TiposAsync(IReadOnlyCollection<Agendamento> horarios, CancellationToken ct)
    {
        var ids = horarios.Where(a => a.TipoDeAtendimentoId is not null).Select(a => a.TipoDeAtendimentoId!.Value).Distinct().ToList();
        return ids.Count == 0
            ? []
            : (await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Nome, t.InstrucoesDePreparo }), ct)
                .ConfigureAwait(false)).ToDictionary(t => t.Id, t => (t.Nome, t.InstrucoesDePreparo));
    }

    private async Task<List<LigacaoNaTela>> LigacoesAsync(IQueryable<LigacaoRecebida> consulta, CancellationToken ct)
    {
        var lidas = await Dados.ListarAsync(consulta, ct).ConfigureAwait(false);
        var pacientes = lidas.Where(l => l.PacienteId is not null).Select(l => l.PacienteId!.Value).Distinct().ToList();
        var nomes = pacientes.Count == 0 ? [] : (await Dados.ListarAsync(
            from c in Dados.Ler<Contraparte>().Where(c => pacientes.Contains(c.Id))
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fs
            from f in fs.DefaultIfEmpty()
            select new { c.Id, c.Nome, NomeSocial = f == null ? null : f.NomeSocial }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => Paciente.NomeParaChamar(x.Nome, x.NomeSocial));
        return lidas.OrderByDescending(l => l.RecebidaEm)
            .Select(l => new LigacaoNaTela(l.Id, l.RecebidaEm, l.PacienteId, l.PacienteId is { } p ? nomes.GetValueOrDefault(p) : null, l.Motivo, l.Observacao, l.RegistradaPorNome))
            .ToList();
    }
}
