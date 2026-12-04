using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Consultorio.Copiloto;

/// <summary>
/// "Antes de entrar" (v111). Só para quem lê o prontuário (a mesma regra de <see cref="BaseDoConsultorio"/>); para os demais, e com
/// o recurso desligado, volta nulo e a tela não mostra nada. A leitura do histórico entra em "Quem leu o prontuário" como as outras.
/// </summary>
public interface IServicoDoAntesDeEntrar
{
    Task<AntesDeEntrar?> LerAsync(PedidoDoAntesDeEntrar pedido, CancellationToken ct = default);
}

/// <summary>
/// De onde o resumo lê: as leituras que JÁ existem (o histórico, os sinais no tempo, as alergias e problemas, os retornos devidos e
/// os exames trazidos para o horário). O sistema real liga os serviços do motor; a prévia, os contratos das telas dela.
/// </summary>
public sealed record FontesDoAntesDeEntrar(
    Func<Guid, CancellationToken, Task<HistoricoDoPaciente?>> Historico,
    Func<Guid, CancellationToken, Task<SinaisNoTempo?>> Sinais,
    Func<Guid, CancellationToken, Task<IReadOnlyList<AlergiaOuProblemaNaTela>>> Problemas,
    Func<bool, CancellationToken, Task<IReadOnlyList<RetornoNaTela>>> Retornos,
    Func<Guid, CancellationToken, Task<IReadOnlyList<AnexoNaTela>>> ExamesDoHorario);

/// <summary>A ordem das leituras num lugar só (uma por vez, nunca em paralelo): sem histórico de prontuário, nada mais é lido.</summary>
public static class LeituraDoAntesDeEntrar
{
    public static async Task<AntesDeEntrar?> LerAsync(FontesDoAntesDeEntrar fontes, PedidoDoAntesDeEntrar pedido, DateOnly hoje, bool todosOsRetornos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fontes);
        ArgumentNullException.ThrowIfNull(pedido);
        var historico = pedido.HistoricoJaLido is { } lido && lido.PacienteId == pedido.PacienteId
            ? lido
            : await fontes.Historico(pedido.PacienteId, ct).ConfigureAwait(false);
        if (historico is not { Prontuario: true }) return null;

        var incompleto = false;
        var problemas = await fontes.Problemas(pedido.PacienteId, ct).ConfigureAwait(false);
        var sinais = await ApoioAsync<SinaisNoTempo?>(() => fontes.Sinais(pedido.PacienteId, ct), null, () => incompleto = true).ConfigureAwait(false);
        // O médico não tem a lista inteira da recepção: pede os retornos dele (a mesma regra do "O que mudou", v105).
        var retornos = await ApoioAsync<IReadOnlyList<RetornoNaTela>>(() => fontes.Retornos(!todosOsRetornos, ct), [], () => incompleto = true).ConfigureAwait(false);
        IReadOnlyList<AnexoNaTela> exames = pedido.AgendamentoId is { } horario
            ? await ApoioAsync<IReadOnlyList<AnexoNaTela>>(() => fontes.ExamesDoHorario(horario, ct), [], () => incompleto = true).ConfigureAwait(false)
            : [];
        return RegrasDoAntesDeEntrar.Montar(historico, pedido, hoje, sinais, problemas, retornos, exames, incompleto);
    }

    /// <summary>Leitura de apoio: se falha (permissão ou banco), o resto do resumo segue e o cartão diz que está incompleto.</summary>
    private static async Task<T> ApoioAsync<T>(Func<Task<T>> ler, T padrao, Action falhou)
    {
        try
        {
            return await ler().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // a leitura de apoio nunca derruba o resumo: o que falhou fica de fora e o cartão avisa
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            falhou();
            return padrao;
        }
#pragma warning restore CA1031
    }
}

public sealed class ServicoDoAntesDeEntrar(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IConsultasDoConsultorio consultas,
    IServicoDoAtendimentoV8 atendimentos, IConsultasDoClinico clinico, IServicoDasPendencias pendencias, IServicoDosExamesTrazidos exames,
    IServicoDeRecursos? recursos = null) : BaseDoConsultorio(dados, usuario, relogio), IServicoDoAntesDeEntrar
{
    public async Task<AntesDeEntrar?> LerAsync(PedidoDoAntesDeEntrar pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        // A permissão antes de tudo: quem não lê o prontuário não recebe nem o horário, e nenhuma leitura é feita.
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false)) return null;
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDoConsultorioCopiloto.AntesDeEntrar, ct).ConfigureAwait(false)) return null;

        // O horário de hoje vem do agendamento (o tipo e a observação de quem marcou), não do que a tela mandou.
        // Horário que não é deste paciente não entra: nem o tipo, nem os exames anexados a ele.
        if (pedido.AgendamentoId is { } horarioId)
        {
            var marcado = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(a => a.Id == horarioId && a.PacienteId == pedido.PacienteId)
                .Select(a => new { a.Tipo, a.Observacao }), ct).ConfigureAwait(false);
            pedido = marcado is null
                ? pedido with { AgendamentoId = null, Horario = null }
                : pedido with { Horario = new HorarioDeHoje(Agendamento.Rotulo(marcado.Tipo), marcado.Observacao) };
        }

        var fontes = new FontesDoAntesDeEntrar(consultas.HistoricoAsync, atendimentos.SinaisNoTempoAsync, clinico.ProblemasAsync, pendencias.RetornosAsync,
            async (horario, c) => (await exames.DoAgendamentoAsync(horario, c).ConfigureAwait(false)).Itens);
        return await LeituraDoAntesDeEntrar.LerAsync(fontes, pedido, Hoje, Usuario.Pode(PermissoesDasPendencias.RetornosDevidos), ct).ConfigureAwait(false);
    }
}
