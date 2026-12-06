using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O balcão a cada minuto: chamar o paciente para a sala (e o painel da sala de espera), a prioridade legal, a chegada sem
/// horário (atendimento por ordem de chegada), a saída, e a configuração da chamada (salas, sala padrão de cada profissional,
/// limites da fila). As regras moram no domínio (<see cref="RegrasDaFila"/>, <see cref="Agendamento"/>,
/// <see cref="ChamadaDoPaciente"/>); aqui se lê o que elas precisam e se grava com a trilha, num salvamento só.
/// </summary>
public sealed class ServicoDaFila(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDaFila
{
    public Task<Resultado<ChamadaFeita>> ChamarAsync(Guid agendamentoId, Guid? salaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Chamar, async () =>
        {
            var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == agendamentoId), "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            var agenda = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == a.ProfissionalId), ct).ConfigureAwait(false);

            // Quem não vê a recepção (o profissional, pela "Minha agenda") só chama os próprios pacientes.
            if (!Usuario.Pode(PermissoesDaRecepcao.Ver) && (agenda?.UsuarioId is null || agenda.UsuarioId != Usuario.Id))
            {
                throw new SemPermissaoException("Você só chama os seus próprios pacientes.");
            }

            // Rodada v13: o particular que ainda não pagou não é chamado (salvo "Liberar sem pagamento").

            if (a.Data != Hoje)
            {
                throw new RegraVioladaException("Só se chama quem está na fila de hoje.", "situacao");
            }

            var escolhida = salaId ?? agenda?.SalaPadraoId
                ?? throw new RegraVioladaException("Escolha a sala: este profissional ainda não tem sala padrão (Recepção › Salas e painel).", "sala");
            var sala = await ObterAsync(Dados.Ler<SalaDeAtendimento>().Where(s => s.Id == escolhida), "Sala não encontrada: recarregue a tela.", "sala", ct).ConfigureAwait(false);
            var nome = await NomeParaChamarAsync(a.PacienteId, ct).ConfigureAwait(false);
            var chamada = ChamadaDoPaciente.Registrar(a, nome, sala, Autor, Agora);
            Dados.Adicionar(chamada);
            Auditar("recepcao.chamada", nameof(Agendamento), a.Id,
                $"Chamado para {sala.Nome} às {Agora:HH\\:mm}" + (a.Chamadas > 1 ? $" ({a.Chamadas}ª vez)" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ChamadaFeita(chamada.NomeNoPainel, sala.Nome, a.Chamadas);
        }, ct);

    public Task<Resultado> MarcarPrioridadeAsync(Guid agendamentoId, CondicaoDePrioridade condicoes, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == agendamentoId), "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            a.MarcarPrioridade(condicoes);
            var texto = condicoes == CondicaoDePrioridade.Nenhuma ? "sem condição marcada"
                : string.Join(", ", RegrasDaFila.Todas.Where(c => condicoes.HasFlag(c)).Select(RegrasDaFila.Rotulo));
            Auditar("recepcao.prioridade", nameof(Agendamento), a.Id, $"Prioridade: {texto}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> ChegadaSemHorarioAsync(DadosDaChegadaSemHorario dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var paciente = await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId && c.Tipo == TipoDeContraparte.Paciente && c.Ativa),
                "Escolha o paciente (busque pelo nome, CPF ou telefone, ou faça o pré-cadastro).", "paciente", ct).ConfigureAwait(false);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == dados.ProfissionalId && p.Ativo),
                "Escolha o profissional.", "profissional", ct).ConfigureAwait(false);
            var agenda = await Dados.PrimeiroAsync(Dados.Ler<AgendaDoProfissional>().Where(x => x.Id == dados.ProfissionalId), ct).ConfigureAwait(false);
            if (agenda is not { PorOrdemDeChegada: true })
            {
                throw new RegraVioladaException($"{profissional.Nome} atende com horário marcado: encaixe o paciente na agenda.", "profissional");
            }

            if (Feriado(Hoje) is { } feriado)
            {
                throw new RegraVioladaException($"Hoje é feriado ({feriado}): a clínica não atende.", "profissional");
            }

            if (dados.ConvenioId is { } convenio)
            {
                await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenio && c.Situacao == SituacaoDoConvenio.Ativo),
                    "Este convênio não está ativo: escolha outro, ou particular.", "convenio", ct).ConfigureAwait(false);
            }

            if (await Dados.ExisteAsync(Dados.Ler<Agendamento>().Where(x => x.PacienteId == dados.PacienteId && x.ProfissionalId == dados.ProfissionalId && x.Data == Hoje
                    && (x.Situacao == SituacaoDoAgendamento.Chegou || x.Situacao == SituacaoDoAgendamento.EmAtendimento)), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException($"{paciente.Nome} já está na fila de hoje com este profissional.", "paciente");
            }

            // v114: o cartão ou a assistência sem ANS é particular pela tabela dele (como no Agendar e na chegada com horário): sem guia.
            var (convenioDaGuia, tabela) = await ConvenioSemTiss.SepararAsync(Dados, dados.ConvenioId, ct).ConfigureAwait(false);
            await TravasDoConvenio.ConferirAsync(Dados, dados.PacienteId, convenioDaGuia, Hoje, dados.Tipo, null, null, ct).ConfigureAwait(false);
            var duracao = (await GradeDaClinica.HorarioAsync(Dados, ct).ConfigureAwait(false)).DuracaoPadraoEmMinutos; // v91: a duração padrão da clínica
            var a = Agendamento.ChegadaSemHorario(dados.PacienteId, dados.ProfissionalId, Hoje, duracao, dados.Tipo, convenioDaGuia,
                dados.Prioridade, dados.Observacao, Autor, Agora, tabela);
            Dados.Adicionar(a);
            Auditar("recepcao.chegada", nameof(Agendamento), a.Id, $"Chegada sem horário de {paciente.Nome} às {Agora:HH\\:mm}, por ordem de chegada com {profissional.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return a.Id;
        }, ct);

    public Task<Resultado> RegistrarSaidaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await ObterAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == agendamentoId), "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            a.RegistrarSaida(Autor, Agora);
            Auditar("recepcao.saida", nameof(Agendamento), a.Id, $"Saída às {Agora:HH\\:mm}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<IReadOnlyList<SalaNaRecepcao>> SalasAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.Chamar))
        {
            ExigirLeitura(PermissoesDaRecepcao.Ver);
        }

        return await SalasLidasAsync(soAtivas: true, ct).ConfigureAwait(false);
    }

    public async Task<ConfiguracaoDaChamada> ConfiguracaoAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var salas = await SalasLidasAsync(soAtivas: false, ct).ConfigureAwait(false);
        var nomes = salas.ToDictionary(s => s.SalaId, s => s.Nome);
        var profissionais = await Dados.ListarAsync(
            from p in Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo)
            join a in Dados.Ler<AgendaDoProfissional>() on p.Id equals a.Id into agendas
            from a in agendas.DefaultIfEmpty()
            select new { p.Id, p.Nome, p.Especialidade, PorOrdem = a != null && a.PorOrdemDeChegada, Sala = a == null ? null : a.SalaPadraoId }, ct).ConfigureAwait(false);
        var preferencias = await PreferenciasAsync(ct).ConfigureAwait(false);
        return new ConfiguracaoDaChamada(salas,
            profissionais.OrderBy(p => p.Nome, StringComparer.Create(PtBr, true))
                .Select(p => new AtendimentoDoProfissional(p.Id, p.Nome, p.Especialidade, p.PorOrdem, p.Sala, p.Sala is { } s ? nomes.GetValueOrDefault(s) : null))
                .ToList(),
            preferencias.LimiteDeEsperaEmMinutos, preferencias.ToleranciaDeAtrasoEmMinutos);
    }

    public Task<Resultado<Guid>> CriarSalaAsync(string? nome, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var sala = SalaDeAtendimento.Criar(nome, Autor, Agora);
            await ConferirNomeAsync(sala.Nome, null, ct).ConfigureAwait(false);
            Dados.Adicionar(sala);
            Auditar("recepcao.sala", nameof(SalaDeAtendimento), sala.Id, $"Sala {sala.Nome} cadastrada");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return sala.Id;
        }, ct);

    public Task<Resultado> RenomearSalaAsync(Guid salaId, string? nome, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var sala = await ObterAsync(Dados.Consultar<SalaDeAtendimento>().Where(s => s.Id == salaId), "Sala não encontrada: recarregue a tela.", null, ct).ConfigureAwait(false);
            var antes = sala.Nome;
            var limpo = SalaDeAtendimento.Limpo(nome);
            await ConferirNomeAsync(limpo, salaId, ct).ConfigureAwait(false);
            sala.Renomear(limpo);
            Auditar("recepcao.sala", nameof(SalaDeAtendimento), sala.Id, $"Sala {antes} passa a se chamar {sala.Nome}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AtivarSalaAsync(Guid salaId, bool ativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var sala = await ObterAsync(Dados.Consultar<SalaDeAtendimento>().Where(s => s.Id == salaId), "Sala não encontrada: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (ativa)
            {
                sala.Ativar();
            }
            else
            {
                sala.Desativar();

                // A sala desativada deixa de ser a padrão de quem a tinha (o "Chamar" pede outra).
                foreach (var agenda in await Dados.ListarAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.SalaPadraoId == salaId), ct).ConfigureAwait(false))
                {
                    agenda.DefinirAtendimento(agenda.PorOrdemDeChegada, null, Autor, Agora);
                }
            }

            Auditar("recepcao.sala", nameof(SalaDeAtendimento), sala.Id, $"Sala {sala.Nome} {(ativa ? "reativada" : "desativada")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirAtendimentoAsync(Guid profissionalId, bool porOrdemDeChegada, Guid? salaPadraoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId), "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
            // v91: sem grade, a linha nasce aqui (ela guarda só o "como atende"; os horários vêm do horário da clínica).
            var agenda = await Dados.PrimeiroAsync(Dados.Consultar<AgendaDoProfissional>().Where(a => a.Id == profissionalId), ct).ConfigureAwait(false);
            if (agenda is null)
            {
                agenda = AgendaDoProfissional.SemGrade(profissionalId);
                Dados.Adicionar(agenda);
            }
            string? sala = null;
            if (salaPadraoId is { } id)
            {
                sala = (await ObterAsync(Dados.Ler<SalaDeAtendimento>().Where(s => s.Id == id && s.Ativa), "Esta sala não está ativa: escolha outra.", "sala", ct).ConfigureAwait(false)).Nome;
            }

            agenda.DefinirAtendimento(porOrdemDeChegada, salaPadraoId, Autor, Agora);
            Auditar("agenda.atendimento", nameof(AgendaDoProfissional), profissionalId,
                $"{profissional.Nome}: {(porOrdemDeChegada ? "atende por ordem de chegada" : "atende com horário marcado")}; sala padrão {sala ?? "nenhuma"}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<HorarioDaClinicaNaTela> HorarioDaClinicaAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        return HorarioDaClinicaNaTela.De(await PreferenciasAsync(ct).ConfigureAwait(false));
    }

    public Task<Resultado> DefinirHorarioDaClinicaAsync(HorarioDaClinicaNaTela horario, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            ArgumentNullException.ThrowIfNull(horario);
            var preferencias = await Dados.PrimeiroAsync(Dados.Consultar<PreferenciasDaRecepcao>().Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false);
            var nova = preferencias is null;
            preferencias ??= PreferenciasDaRecepcao.Padrao();
            preferencias.DefinirHorario(horario.Dias, horario.Abre, horario.Fecha, horario.DuracaoPadrao, Autor, Agora);
            if (nova) Dados.Adicionar(preferencias);
            var dias = string.Join(", ", preferencias.Dias().Select(d => TurnoDaAgenda.NomeDoDia(d)[..3].ToLowerInvariant()));
            Auditar("recepcao.horario-da-clinica", nameof(PreferenciasDaRecepcao), preferencias.Id,
                $"Horário da clínica: {dias}, das {horario.Abre:HH\\:mm} às {horario.Fecha:HH\\:mm}; horários de {horario.DuracaoPadrao} min");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirLimitesAsync(int limiteDeEspera, int toleranciaDeAtraso, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ConfigurarAgenda, async () =>
        {
            var preferencias = await Dados.PrimeiroAsync(Dados.Consultar<PreferenciasDaRecepcao>().Where(p => p.Id == PreferenciasDaRecepcao.Unica), ct).ConfigureAwait(false);
            if (preferencias is null)
            {
                preferencias = PreferenciasDaRecepcao.Padrao();
                preferencias.Definir(limiteDeEspera, toleranciaDeAtraso, Autor, Agora);
                Dados.Adicionar(preferencias);
            }
            else
            {
                preferencias.Definir(limiteDeEspera, toleranciaDeAtraso, Autor, Agora);
            }

            Auditar("recepcao.limites", nameof(PreferenciasDaRecepcao), preferencias.Id, $"Alerta de espera em {limiteDeEspera} min; atrasado depois de {toleranciaDeAtraso} min");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<PainelDeChamada> PainelAsync(int quantas = 7, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.VerPainel);
        var hoje = Hoje;
        var inicio = new DateTimeOffset(hoje.ToDateTime(TimeOnly.MinValue), Agora.Offset);
        var fim = inicio.AddDays(1);
        var agora = Agora;

        // LGPD: o painel só lê da chamada o nome do painel e a sala (nada do paciente, do profissional ou do agendamento).
        // Chamada com hora depois de agora (relógio adiantado, carga de dados, a prévia aberta de manhã cedo) não conta: se
        // contasse, ficaria no topo e toda chamada de verdade, mais antiga que ela, entraria por baixo; o painel pararia nela.
        var chamadas = await Dados.ListarAsync(Dados.Ler<ChamadaDoPaciente>()
            .Where(c => c.ChamadaEm >= inicio && c.ChamadaEm < fim && c.ChamadaEm <= agora)
            .OrderByDescending(c => c.ChamadaEm)
            .Take(Math.Clamp(quantas, 1, 20))
            .Select(c => new ChamadaNoPainel(c.Id, c.NomeNoPainel, c.Sala, c.ChamadaEm)), ct).ConfigureAwait(false);
        return new PainelDeChamada(hoje, chamadas);
    }

    public async Task<IReadOnlyList<ChamadaRecente>> ChamadasRecentesAsync(int minutos = 30, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.Ver);
        var agora = Agora;
        var desde = agora.AddMinutes(-Math.Clamp(minutos, 1, 240));
        var chamadas = await Dados.ListarAsync(Dados.Ler<ChamadaDoPaciente>()
            .Where(c => c.ChamadaEm >= desde && c.ChamadaEm <= agora)
            .OrderByDescending(c => c.ChamadaEm).Take(10), ct).ConfigureAwait(false);
        if (chamadas.Count == 0) return [];
        var ids = chamadas.Select(c => c.AgendamentoId).Distinct().ToList();
        var agendamentos = (await NaTelaAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.AgendamentoId);
        return chamadas.Where(c => agendamentos.ContainsKey(c.AgendamentoId)).Select(c =>
        {
            var a = agendamentos[c.AgendamentoId];
            return new ChamadaRecente(c.Id, c.ChamadaEm, c.ChamadaPorNome, c.AgendamentoId, a.Paciente, a.Profissional, c.Sala, a.AReceber);
        }).ToList();
    }

    private async Task<List<SalaNaRecepcao>> SalasLidasAsync(bool soAtivas, CancellationToken ct)
    {
        var salas = await Dados.ListarAsync(Dados.Ler<SalaDeAtendimento>().Where(s => !soAtivas || s.Ativa).Select(s => new SalaNaRecepcao(s.Id, s.Nome, s.Ativa)), ct).ConfigureAwait(false);
        return salas.OrderByDescending(s => s.Ativa).ThenBy(s => s.Nome, StringComparer.Create(PtBr, true)).ToList();
    }

    private async Task ConferirNomeAsync(string nome, Guid? propria, CancellationToken ct)
    {
        var termo = nome.ToUpper(PtBr);
#pragma warning disable CA1304, CA1311, CA1862 // ToUpper dentro de expressão traduzida para SQL (upper do PostgreSQL).
        var repetida = await Dados.ExisteAsync(Dados.Ler<SalaDeAtendimento>().Where(s => s.Nome.ToUpper() == termo && (propria == null || s.Id != propria)), ct).ConfigureAwait(false);
#pragma warning restore CA1304, CA1311, CA1862
        if (repetida)
        {
            throw new RegraVioladaException($"Já há uma sala chamada {nome}: use outro nome (o painel precisa distinguir as salas).", "nome");
        }
    }

    private async Task<string> NomeParaChamarAsync(Guid pacienteId, CancellationToken ct)
    {
        var p = await Dados.PrimeiroAsync(
            from c in Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId)
            join f in Dados.Ler<Paciente>() on c.Id equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { c.Nome, NomeSocial = f == null ? null : f.NomeSocial }, ct).ConfigureAwait(false);
        return p is null ? "Paciente" : Paciente.NomeParaChamar(p.Nome, p.NomeSocial);
    }
}
