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
    public const string FraseDaEvolucao = "O profissional já finalizou este atendimento, com a evolução: o atendido não se desfaz.";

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
        // O direito a retorno que nasceu deste "atendido" sai junto (dispensado, com o porquê): nasce de novo quando for atendido de verdade.
        var retornos = await Dados.ListarAsync(Dados.Consultar<RetornoDevido>().Where(r => r.AgendamentoDeOrigemId == a.Id && r.Situacao == SituacaoDoRetorno.Aberto), ct).ConfigureAwait(false);
        foreach (var r in retornos)
        {
            r.Dispensar("O atendimento de origem foi desfeito (marcado como atendido por engano)", Autor, Agora);
        }

        Auditar("recepcao.atendido-desfeito", nameof(Agendamento), a.Id,
            $"Atendido desfeito (marcado em {em:dd/MM} às {em:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}); o paciente volta a chegou", motivo);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return "Atendido desfeito: o paciente voltou para a sala de espera. A conta e o recebimento ficam como estavam.";
    }

    private async Task<string> DesfazerCancelamentoAsync(Guid agendamentoId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        if (a.Situacao == SituacaoDoAgendamento.Cancelado && await SobreposicaoAsync(a, ct).ConfigureAwait(false) is { } ocupado)
        {
            throw new RegraVioladaException($"O cancelamento não foi desfeito: {ocupado}. Marque outro horário para o paciente.", "horario");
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
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return $"Cancelamento desfeito: o horário de {a.Data:dd/MM} às {a.Inicio:HH\\:mm} voltou a {volta}.";
    }

    private async Task<string> DesfazerRemarcacaoAsync(Guid agendamentoId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        var agora = $"{a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}";
        a.DesfazerRemarcacao(Hoje);
        // Já no horário de antes: se alguém o ocupou, recusa (a exceção descarta a mudança; nada é gravado).
        if (await SobreposicaoAsync(a, ct).ConfigureAwait(false) is { } ocupado)
        {
            throw new RegraVioladaException($"A remarcação não foi desfeita: {ocupado}. O paciente continua em {agora}.", "horario");
        }

        Auditar("recepcao.remarcacao-desfeita", nameof(Agendamento), a.Id, $"Remarcação desfeita: de {agora} de volta para {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm}", motivo);
        await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false); // a conta prevista acompanha o dia, uma só (como no remarcar)
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return $"Remarcação desfeita: o horário voltou para {a.Data:dd/MM} às {a.Inicio:HH\\:mm}. A presença precisa ser confirmada de novo.";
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
