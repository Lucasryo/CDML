using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v112 (dono, 04/12/2026): desfazer o "atendido", o "cancelado" e o "remarcado" por engano, pela correção do gerente (motivo e trilha).
/// O atendido que o profissional já finalizou com a evolução não se desfaz. O cancelado só volta com o horário ainda livre.
/// </summary>
public sealed partial class ServicoDoAtendimento
{
    public const string MotivoDaSessaoDevolvida = "Atendido desfeito (marcado por engano)";

    public const string FraseDaEvolucao = "O profissional já finalizou este atendimento, com a evolução: o atendido não se desfaz.";

    /// <summary>v118 (A3, "errei, e agora?"): o motivo que a trilha guarda quando a recepção desfaz o atendido no próprio dia.</summary>
    public const string MotivoDoAtendidoDesfeitoNoDia = "Marcado como atendido por engano (desfeito pela recepção no mesmo dia)";

    public const string FraseDeOutroDia = "Só se desfaz pela recepção o atendido de hoje. O de outro dia vai pela correção do gerente.";

    /// <summary>
    /// v118 (A3): a recepção desfaz o "Marcar atendido" do paciente errado, no mesmo dia, como já faz com a falta. A regra é a mesma
    /// da correção do gerente (evolução finalizada, guia criada e mês fechado recusam; a sessão do pacote e o retorno voltam); o
    /// motivo fixo vai à trilha.
    /// </summary>
    public Task<Resultado<string>> DesfazerAtendidoNoDiaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.RegistrarChegada, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            if (a.Situacao == SituacaoDoAgendamento.Atendido && (a.Data != Hoje || a.AtendidoEm is not { } em || DateOnly.FromDateTime(em.ToOffset(Agora.Offset).DateTime) != Hoje))
            {
                throw new RegraVioladaException(FraseDeOutroDia, "situacao");
            }

            return await DesfazerAtendidoAsync(agendamentoId, MotivoDoAtendidoDesfeitoNoDia, ct).ConfigureAwait(false);
        }, ct);

    /// <summary>v118 (M1, "errei, e agora?"): o motivo que a trilha guarda quando a recepção reativa o horário cancelado no próprio dia.</summary>
    public const string MotivoDaReativacaoNoDia = "Cancelado por engano (reativado pela recepção no mesmo dia)";

    public const string FraseDoCanceladoEmOutroDia = "Só se reativa pela recepção o horário cancelado hoje. O cancelado em outro dia vai pela correção do gerente.";

    /// <summary>
    /// v118 (M1, B2): a recepção reativa o horário que cancelou por engano, no mesmo dia, pago ou não. A regra é a da correção do gerente
    /// (horário livre e sem bloqueio, dia que não passou; a conta e o "a devolver" voltam como estavam); o motivo fixo vai à trilha.
    /// </summary>
    public Task<Resultado<string>> ReativarNoDiaAsync(Guid agendamentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, async () =>
        {
            var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
            if (a.Situacao == SituacaoDoAgendamento.Cancelado && (a.CanceladoEm is not { } em || DateOnly.FromDateTime(em.ToOffset(Agora.Offset).DateTime) != Hoje))
            {
                throw new RegraVioladaException(FraseDoCanceladoEmOutroDia, "situacao");
            }

            if (a.SemHorario)
            {
                throw new RegraVioladaException("O atendimento sem horário cancelado não se reativa: registre a chegada de novo.", "situacao");
            }

            // O horário de hoje que já passou volta também: o paciente cancelado por engano às 9h pode estar na sala às 9h20.
            return await DesfazerCancelamentoAsync(agendamentoId, MotivoDaReativacaoNoDia, ct, horaDeHojeQuePassouVale: true).ConfigureAwait(false);
        }, ct);

    private async Task<string> DesfazerAtendidoAsync(Guid agendamentoId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        if (await Dados.ExisteAsync(Dados.Ler<AtendimentoClinico>().Where(x => x.AgendamentoId == a.Id && x.FinalizadoEm != null), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(FraseDaEvolucao, "situacao");
        }

        await ExigirMesERepasseAbertosAsync(a, "desfazer", ct).ConfigureAwait(false);
        var em = a.AtendidoEm?.ToOffset(Agora.Offset);
        var porQuem = a.AtendidoPorNome;
        a.DesfazerAtendido();
        // A sessão do pacote que este "atendido" baixou volta ao pacote, com o motivo e a trilha, no mesmo salvar. Fica só a que a
        // chegada baixa (profissional que não usa o sistema): o paciente continua como chegou, e é a chegada que gasta essa sessão.
        var daChegada = a.ChegouEm is not null && !await ProfissionalUsaOSistemaAsync(a.ProfissionalId, ct).ConfigureAwait(false);
        var devolveu = !daChegada && await SessaoNoAtendimento.DevolverSemSalvarAsync(Dados, a.Id, MotivoDaSessaoDevolvida, Autor, Agora, Trilha, ct).ConfigureAwait(false);
        var volta = a.Situacao == SituacaoDoAgendamento.Chegou ? "chegou" : "marcado";
        // O direito a retorno que nasceu deste "atendido" sai junto (dispensado, com o porquê): nasce de novo quando for atendido de verdade.
        var retornos = await Dados.ListarAsync(Dados.Consultar<RetornoDevido>().Where(r => r.AgendamentoDeOrigemId == a.Id && r.Situacao == SituacaoDoRetorno.Aberto), ct).ConfigureAwait(false);
        foreach (var r in retornos)
        {
            r.Dispensar("O atendimento de origem foi desfeito (marcado como atendido por engano)", Autor, Agora);
        }

        Auditar("recepcao.atendido-desfeito", nameof(Agendamento), a.Id,
            $"Atendido desfeito (marcado em {em:dd/MM} às {em:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}); o paciente volta a {volta}{(devolveu ? "; a sessão do pacote foi devolvida" : null)}", motivo);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return $"Atendido desfeito: o paciente voltou para {(volta == "chegou" ? "a sala de espera" : "marcado")}. A conta e o recebimento ficam como estavam."
            + (devolveu ? " A sessão do pacote voltou para o pacote." : null);
    }

    private async Task<string> DesfazerCancelamentoAsync(Guid agendamentoId, string motivo, CancellationToken ct, bool horaDeHojeQuePassouVale = false)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        if (a.Situacao == SituacaoDoAgendamento.Cancelado && a.Data >= Hoje) // o dia que passou tem a frase própria, no domínio
        {
            await ExigirHorarioDeVoltaAsync(a, "O cancelamento não foi desfeito", "Marque outro horário para o paciente.", ct, horaDeHojeQuePassouVale).ConfigureAwait(false);
        }

        var em = a.CanceladoEm?.ToOffset(Agora.Offset);
        var (porQuem, porQue) = (a.CanceladoPorNome, a.MotivoDoCancelamento);
        a.DesfazerCancelamento(Hoje);
        var volta = a.Situacao == SituacaoDoAgendamento.Confirmado ? "confirmado" : "agendado";
        Auditar("recepcao.cancelamento-desfeito", nameof(Agendamento), a.Id,
            $"Cancelamento desfeito (cancelado em {em:dd/MM} às {em:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}: {porQue}); o horário de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} volta a {volta}",
            motivo);
        // A conta que o cancelamento cancelou volta como estava (o valor combinado e a cortesia também), uma só, no mesmo salvar.
        await ContaDoAgendamento.VoltarDaFaltaSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, motivo, ct, ContaDoAgendamento.MotivoDoCancelamento, "no cancelamento desfeito")
            .ConfigureAwait(false);
        // Q5 (v117, Qualidade): o cancelamento do horário pago deixou todo o recebido para devolver; desfeito, a pendência volta ao
        // que a conta vale (o paciente vai ser atendido: nada a devolver por causa do cancelamento).
        var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
        if (await Dados.PrimeiroAsync(Dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null && t.ADevolver > 0m), ct).ConfigureAwait(false) is { } paga)
        {
            await ServicoDasDevolucoesPendentes.MarcarSemSalvarAsync(Dados, paga, a.Id, paga.ValorTotal, ct).ConfigureAwait(false);
            Auditar("titulo.a-devolver", nameof(Titulo), paga.Id, $"Cancelamento desfeito: a devolver {paga.ADevolver ?? 0m:N2}", motivo);
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return $"Cancelamento desfeito: o horário de {a.Data:dd/MM} às {a.Inicio:HH\\:mm} voltou a {volta}.";
    }

    private async Task<string> DesfazerRemarcacaoAsync(Guid agendamentoId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        var agora = $"{a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}";
        a.DesfazerRemarcacao(Hoje);
        // Já no horário de antes: conferido como no remarcar (a exceção descarta a mudança; nada é gravado).
        await ExigirHorarioDeVoltaAsync(a, "A remarcação não foi desfeita", $"O paciente continua em {agora}.", ct).ConfigureAwait(false);

        Auditar("recepcao.remarcacao-desfeita", nameof(Agendamento), a.Id, $"Remarcação desfeita: de {agora} de volta para {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", motivo);
        await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false); // a conta prevista acompanha o dia, uma só (como no remarcar)
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return $"Remarcação desfeita: o horário voltou para {a.Data:dd/MM} às {a.Inicio:HH\\:mm}. A presença precisa ser confirmada de novo.";
    }

    /// <summary>
    /// O horário para onde o desfazer volta passa pelas MESMAS regras do remarcar (Qualidade, v112): profissional ativo, outro paciente
    /// no horário (diz quem), feriado, bloqueio da agenda e reserva do portal, expediente da clínica, horário que já passou e as travas
    /// do convênio. O que nasceu como encaixe volta como encaixe (não confere expediente nem sobreposição, como ao marcar).
    /// </summary>
    private async Task ExigirHorarioDeVoltaAsync(Agendamento a, string recusa, string depois, CancellationToken ct, bool horaDeHojeQuePassouVale = false)
    {
        var p = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(x => x.Id == a.ProfissionalId).Select(x => new { x.Nome, x.Ativo }), ct).ConfigureAwait(false);
        if (p is null || !p.Ativo)
        {
            throw new RegraVioladaException($"{recusa}: {p?.Nome ?? "o profissional"} está desativado e não recebe agendamento. {depois}", "horario");
        }

        if (!a.Encaixe && await SobreposicaoAsync(a, ct).ConfigureAwait(false) is { } ocupado)
        {
            throw new RegraVioladaException($"{recusa}: {ocupado}. {depois}", "horario");
        }

        var (profissional, data) = (a.ProfissionalId, a.Data);
        var doDia = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(x => x.ProfissionalId == profissional && x.Data == data && x.Id != a.Id), ct).ConfigureAwait(false);
        var bloqueios = await BloqueiosAtivosAsync(data, data, ct).ConfigureAwait(false);
        var agenda = await GradeDaClinica.DoProfissionalAsync(Dados, profissional, ct).ConfigureAwait(false);
        try
        {
            RegrasDaAgenda.Conferir(new HorarioPedido(profissional, data, a.Inicio, a.DuracaoEmMinutos, a.Encaixe, a.Id), agenda, doDia, bloqueios, Feriado(data),
                horaDeHojeQuePassouVale ? Hoje.ToDateTime(TimeOnly.MinValue) : AgoraNaClinica);
            await TravasDoConvenio.ConferirAsync(Dados, a.PacienteId, a.ConvenioId, data, a.Tipo, a.TipoDeAtendimentoId, a.Id, ct).ConfigureAwait(false);
        }
        catch (RegraVioladaException e)
        {
            throw new RegraVioladaException($"{recusa}: {e.Message} {depois}", "horario");
        }
    }

    /// <summary>O mês fechado e o repasse já fechado deste atendimento seguram as correções que mexem no que já foi apurado.</summary>
    private async Task ExigirMesERepasseAbertosAsync(Agendamento a, string oQue, CancellationToken ct)
    {
        if (await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == a.Data.Year && f.Mes == a.Data.Month && f.ReabertoEm == null), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(ServicoDaTrocaDeAtendimento.FraseDoMesFechado(a.Data), "situacao");
        }

        if (await Dados.ExisteAsync(from item in Dados.Ler<ItemDaProducaoNoFechamento>()
                join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
                where item.AgendamentoId == a.Id && item.EstornadoEm == null && f.EstornadoEm == null
                select item.Id, ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException($"O repasse deste atendimento já foi fechado: estorne o fechamento em Repasses antes de {oQue}.", "situacao");
        }
    }
}
