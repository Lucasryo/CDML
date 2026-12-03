using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// A agenda do próprio médico, pela Minha agenda: fechar horários (bloqueio), avisar ausência (o imprevisto que a recepção vê
/// na Mesa, com os pacientes afetados) e o resumo do dia. Só sobre a agenda do profissional ligado ao usuário: ninguém fecha a
/// agenda de outro por aqui (isso é da recepção, em Agenda). As regras são as mesmas da recepção (BloqueioDaAgenda,
/// RegrasDoImprevisto): uma regra, um lugar.
/// </summary>
public sealed class ServicoDaAgendaDoMedico(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : BaseDoConsultorio(dados, usuario, relogio), IAgendaDoMedico
{
    public async Task<IReadOnlyList<BloqueioNaMinhaAgenda>> BloqueiosAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return [];
        }

        var hoje = Hoje;
        var lista = await Dados.ListarAsync(Dados.Ler<BloqueioDaAgenda>()
            .Where(b => b.Ativo && b.Ate >= hoje && (b.ProfissionalId == eu.Id || b.ProfissionalId == null))
            .OrderBy(b => b.De).ThenBy(b => b.HoraDe), ct).ConfigureAwait(false);
        return lista.Select(b => new BloqueioNaMinhaAgenda(b.Id, b.De, b.Ate, b.HoraDe, b.HoraAte, b.Motivo, b.ProfissionalId is null, b.CriadoPorNome, b.CriadoEm)).ToList();
    }

    public Task<Resultado<Guid>> BloquearAsync(BloqueioInformado bloqueio, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            ArgumentNullException.ThrowIfNull(bloqueio);
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var de = bloqueio.De ?? throw new RegraVioladaException("Diga o primeiro dia do bloqueio.", "de");
            if (de < Hoje)
            {
                throw new RegraVioladaException("O bloqueio é de hoje em diante.", "de");
            }

            var b = BloqueioDaAgenda.Criar(eu.Id, de, bloqueio.Ate ?? de, bloqueio.HoraDe, bloqueio.HoraAte, bloqueio.Motivo ?? string.Empty, Autor, Agora);
            Dados.Adicionar(b);
            Auditar("agenda.bloqueio", nameof(BloqueioDaAgenda), b.Id, $"Agenda de {eu.Nome} fechada pelo próprio profissional: {Periodo(b)}", b.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return b.Id;
        }, ct);

    public Task<Resultado> TirarBloqueioAsync(Guid bloqueioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var b = await ObterAsync(Dados.Consultar<BloqueioDaAgenda>().Where(x => x.Id == bloqueioId), "Bloqueio não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
            if (b.ProfissionalId != eu.Id)
            {
                throw new SemPermissaoException(b.ProfissionalId is null
                    ? "Este bloqueio é da clínica toda: só a recepção tira (Agenda › Bloqueios)."
                    : "Este bloqueio é da agenda de outro profissional.");
            }

            b.Remover(Autor, Agora);
            Auditar("agenda.bloqueio-removido", nameof(BloqueioDaAgenda), b.Id, $"Bloqueio de {eu.Nome} tirado pelo próprio profissional: {Periodo(b)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<PrevisaoDaAusencia>> PreverAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var c = await CalcularAsync(ausencia, ct).ConfigureAwait(false);
            var nomes = await NomesAsync(c.Afetados.Select(a => a.PacienteId).ToList(), ct).ConfigureAwait(false);
            return new PrevisaoDaAusencia(c.Descricao, c.Afetados.Select(a => new PacienteDaAusencia(a.AgendamentoId, nomes.GetValueOrDefault(a.PacienteId) ?? "Paciente", a.Inicio)).ToList());
        }, ct);

    public Task<Resultado<Guid>> AvisarAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var c = await CalcularAsync(ausencia, ct).ConfigureAwait(false);
            if (await Dados.ExisteAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.ProfissionalId == c.Eu.Id && i.Data == c.Data && i.Tipo == c.Tipo
                    && i.Situacao == SituacaoDoImprevisto.Aberto), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Você já avisou esta ausência para este dia: a recepção está cuidando dos pacientes.", "tipo");
            }

            var imprevisto = ImprevistoDoProfissional.Registrar(c.Eu.Id, c.Data, c.Tipo, null, ausencia.SaiAs, ausencia.Motivo, null, c.Afetados, Autor, Agora);
            Dados.Adicionar(imprevisto);

            // Fecha a agenda no período, no mesmo salvamento: não vem, o dia; sai antes, da saída ao fim do turno.
            var de = c.Tipo == TipoDeImprevisto.SaiAntes ? ausencia.SaiAs : null;
            var ate = c.Tipo == TipoDeImprevisto.SaiAntes ? (c.FimDoTurno is { } f && f > de!.Value ? f : new TimeOnly(23, 59)) : (TimeOnly?)null;
            var bloqueio = BloqueioDaAgenda.Criar(c.Eu.Id, c.Data, c.Data, de, ate, $"Ausência: {Descricao(c.Tipo, c.Data, ausencia.SaiAs)}", Autor, Agora);
            Dados.Adicionar(bloqueio);
            imprevisto.LigarBloqueio(bloqueio.Id);
            Auditar("agenda.bloqueio", nameof(BloqueioDaAgenda), bloqueio.Id, $"Agenda de {c.Eu.Nome} fechada em {c.Data:dd/MM/yyyy} pela ausência avisada pelo próprio profissional");
            Auditar("recepcao.imprevisto", nameof(ImprevistoDoProfissional), imprevisto.Id,
                $"{c.Eu.Nome} avisou: {imprevisto.Descricao().ToLowerInvariant()} em {c.Data:dd/MM/yyyy}; {imprevisto.Afetados.Count} paciente(s) afetado(s); agenda fechada no período",
                imprevisto.Motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return imprevisto.Id;
        }, ct);

    public async Task<IReadOnlyList<AusenciaNaMinhaAgenda>> AusenciasAsync(CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoConsultorio.Atender);
        if (await ProfissionalDoUsuarioAsync(ct).ConfigureAwait(false) is not { } eu)
        {
            return [];
        }

        var hoje = Hoje;
        var lista = await Dados.ListarAsync(Dados.Ler<ImprevistoDoProfissional>().Where(i => i.ProfissionalId == eu.Id && i.Data >= hoje && i.Tipo != TipoDeImprevisto.Atraso)
            .OrderBy(i => i.Data), ct).ConfigureAwait(false);
        return lista.Select(i => new AusenciaNaMinhaAgenda(i.Id, i.Data, Descricao(i.Tipo, i.Data, i.SaiAs), i.Motivo, i.Afetados.Count, i.Pendentes, i.Situacao == SituacaoDoImprevisto.Aberto,
            i.RegistradoPorNome, i.RegistradoEm)).ToList();
    }

    public Task<Resultado<ResumoDoDia>> ResumoDoDiaAsync(DateOnly? data = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Atender, async () =>
        {
            var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
            var dia = data ?? Hoje;
            var ags = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == eu.Id && a.Data == dia)
                .Select(a => new { a.Id, a.Situacao }), ct).ConfigureAwait(false);
            var ids = ags.Select(a => a.Id).ToList();
            var atendimentos = await Dados.ListarAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.ProfissionalId == eu.Id && ids.Contains(a.AgendamentoId))
                .Select(a => a.Id), ct).ConfigureAwait(false);
            var receitas = await Dados.ContarAsync(Dados.Ler<Prescricao>().Where(p => p.AtendimentoId != null && atendimentos.Contains(p.AtendimentoId.Value)), ct).ConfigureAwait(false);
            var atestados = await Dados.ContarAsync(Dados.Ler<Atestado>().Where(p => p.AtendimentoId != null && atendimentos.Contains(p.AtendimentoId.Value)), ct).ConfigureAwait(false);
            var exames = await Dados.ContarAsync(Dados.Ler<PedidoDeExame>().Where(p => p.AtendimentoId != null && atendimentos.Contains(p.AtendimentoId.Value)), ct).ConfigureAwait(false);
            var procedimentos = await Dados.ContarAsync(Dados.Ler<ProcedimentoNoAtendimento>().Where(p => p.AtendimentoId != null && atendimentos.Contains(p.AtendimentoId.Value) && p.Ativo), ct).ConfigureAwait(false);
            var retornos = await Dados.ContarAsync(Dados.Ler<RetornoDevido>().Where(r => r.AgendamentoDeOrigemId != null && ids.Contains(r.AgendamentoDeOrigemId.Value)
                && r.PedidoPorProfissionalId == eu.Id), ct).ConfigureAwait(false);
            int Conta(params SituacaoDoAgendamento[] s) => ags.Count(a => s.Contains(a.Situacao));
            return new ResumoDoDia(dia, ags.Count, Conta(SituacaoDoAgendamento.Atendido), Conta(SituacaoDoAgendamento.Faltou), Conta(SituacaoDoAgendamento.Cancelado),
                Conta(SituacaoDoAgendamento.Agendado, SituacaoDoAgendamento.Confirmado, SituacaoDoAgendamento.Chegou, SituacaoDoAgendamento.EmAtendimento),
                receitas, atestados, exames, procedimentos, retornos);
        }, ct);

    private sealed record Calculo((Guid Id, string Nome) Eu, DateOnly Data, TipoDeImprevisto Tipo, TimeOnly? FimDoTurno, IReadOnlyList<AfetadoPrevisto> Afetados, string Descricao);

    /// <summary>A mesma conta da Mesa da recepção (RegrasDoImprevisto.Afetados), sobre a agenda do próprio médico.</summary>
    private async Task<Calculo> CalcularAsync(AusenciaInformada ausencia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ausencia);
        var eu = await ExigirProfissionalAsync(ct).ConfigureAwait(false);
        if (ausencia.Tipo is not ({ } tipo and (TipoDeImprevisto.NaoVem or TipoDeImprevisto.SaiAntes)))
        {
            throw new RegraVioladaException("Escolha: não venho no dia, ou saio mais cedo. Atraso de hoje a recepção registra na chegada.", "tipo");
        }

        var data = ausencia.Data ?? Hoje;
        if (data < Hoje)
        {
            throw new RegraVioladaException("A ausência é de hoje em diante.", "data");
        }

        RegrasDoImprevisto.Conferir(tipo, null, ausencia.SaiAs);
        var agenda = await CDML.Aplicacao.Recepcao.GradeDaClinica.DoProfissionalAsync(Dados, eu.Id, ct).ConfigureAwait(false); // v91: o horário da clínica
        var turno = agenda?.TurnoDo(data);
        if (tipo == TipoDeImprevisto.SaiAntes && turno is not null && ausencia.SaiAs >= turno.Fim)
        {
            throw new RegraVioladaException($"A clínica fecha às {turno.Fim:HH\\:mm}: a saída precisa ser antes disso.", "saiAs");
        }

        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == eu.Id && a.Data == data), ct).ConfigureAwait(false);
        var horarios = doDia.Select(a => new HorarioDoProfissionalNoDia(a.Id, a.PacienteId, a.Inicio, a.DuracaoEmMinutos, a.Situacao, a.SemHorario)).ToList();
        var afetados = RegrasDoImprevisto.Afetados(tipo, null, ausencia.SaiAs, null, horarios);
        return new Calculo(eu, data, tipo, turno?.Fim, afetados, Descricao(tipo, data, ausencia.SaiAs));
    }

    private async Task<Dictionary<Guid, string>> NomesAsync(List<Guid> ids, CancellationToken ct)
    {
        var nomes = new Dictionary<Guid, string>();
        foreach (var id in ids.Distinct())
        {
            nomes[id] = (await PacienteAsync(id, ct).ConfigureAwait(false)).Nome;
        }

        return nomes;
    }

    /// <summary>"Não venho em 13/11/2026", "Saio às 14:00 em 13/11/2026" (com a data: o aviso pode ser de outro dia).</summary>
    private static string Descricao(TipoDeImprevisto tipo, DateOnly data, TimeOnly? saiAs) =>
        tipo == TipoDeImprevisto.NaoVem ? $"Não venho em {data:dd/MM/yyyy}" : $"Saio às {saiAs:HH\\:mm} em {data:dd/MM/yyyy}";

    private static string Periodo(BloqueioDaAgenda b) =>
        (b.De == b.Ate ? $"{b.De:dd/MM/yyyy}" : $"{b.De:dd/MM/yyyy} a {b.Ate:dd/MM/yyyy}")
        + (b.HoraDe is { } hd && b.HoraAte is { } ha ? $", das {hd:HH\\:mm} às {ha:HH\\:mm}" : ", o dia todo");
}
