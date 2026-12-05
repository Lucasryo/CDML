using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O consultório v8 sobre o núcleo (IServicoDoAtendimentoV8 e IAgendaDoMedico). Só traduz o Resultado para a tela.</summary>
public sealed class ConsultorioV8SobreOMotor(IServicoDoAtendimentoV8 atendimento, IAgendaDoMedico agenda) : IConsultorioV8NaTela
{
    public Task<IReadOnlyList<ProcedimentoDaTabela>> ProcedimentosDaTabelaAsync(Guid? atendimentoId = null, CancellationToken ct = default) => atendimento.ProcedimentosDaTabelaAsync(atendimentoId, ct);

    public Task<ContaDoAtendimento?> ContaAsync(Guid atendimentoId, CancellationToken ct = default) => atendimento.ContaAsync(atendimentoId, ct);

    public async Task<ResultadoDaAcao> MarcarProcedimentoAsync(Guid atendimentoId, Guid precoId, int quantidade, CancellationToken ct = default) =>
        Traducao.Acao(await atendimento.MarcarProcedimentoAsync(atendimentoId, precoId, quantidade, ct), "Procedimento marcado: entra na conta do balcão.");

    public async Task<ResultadoDaAcao> RemoverProcedimentoAsync(Guid atendimentoId, Guid procedimentoId, CancellationToken ct = default) =>
        Traducao.Acao(await atendimento.RemoverProcedimentoAsync(atendimentoId, procedimentoId, ct), "Procedimento tirado da conta.");

    public async Task<ResultadoDaAcao> PedirRetornoAsync(Guid atendimentoId, RetornoInformado retorno, CancellationToken ct = default) =>
        Traducao.Acao(await atendimento.PedirRetornoAsync(atendimentoId, retorno, ct), "Retorno pedido: a recepção agenda.");

    public Task<RetornoPedido?> RetornoAsync(Guid atendimentoId, CancellationToken ct = default) => atendimento.RetornoAsync(atendimentoId, ct);

    public async Task<ResultadoDaAcao> RegistrarGlicemiaAsync(Guid atendimentoId, int? valor, bool jejum, CancellationToken ct = default) =>
        Traducao.Acao(await atendimento.RegistrarGlicemiaAsync(atendimentoId, valor, jejum, ct), "Glicemia registrada.");

    public Task<SinaisNoTempo?> SinaisNoTempoAsync(Guid pacienteId, CancellationToken ct = default) => atendimento.SinaisNoTempoAsync(pacienteId, ct);

    public Task<IReadOnlyList<BloqueioNaMinhaAgenda>> BloqueiosAsync(CancellationToken ct = default) => agenda.BloqueiosAsync(ct);

    public async Task<ResultadoDaAcao> BloquearAsync(BloqueioInformado bloqueio, CancellationToken ct = default) =>
        Traducao.Acao(await agenda.BloquearAsync(bloqueio, ct), "Horário fechado: ninguém marca ali.");

    public async Task<ResultadoDaAcao> TirarBloqueioAsync(Guid bloqueioId, CancellationToken ct = default) =>
        Traducao.Acao(await agenda.TirarBloqueioAsync(bloqueioId, ct), "Bloqueio tirado: o horário volta a aceitar pacientes.");

    public async Task<PrevisaoDaAusenciaNaTela> PreverAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default)
    {
        var r = await agenda.PreverAusenciaAsync(ausencia, ct);
        return new PrevisaoDaAusenciaNaTela(Traducao.Acao(r, string.Empty), r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> AvisarAusenciaAsync(AusenciaInformada ausencia, CancellationToken ct = default) =>
        Traducao.Acao(await agenda.AvisarAusenciaAsync(ausencia, ct), "Ausência avisada: a recepção vê os pacientes na Mesa e cuida deles.");

    public Task<IReadOnlyList<AusenciaNaMinhaAgenda>> AusenciasAsync(CancellationToken ct = default) => agenda.AusenciasAsync(ct);

    public async Task<ResumoNaTela> ResumoDoDiaAsync(CancellationToken ct = default)
    {
        var r = await agenda.ResumoDoDiaAsync(null, ct);
        return new ResumoNaTela(Traducao.Acao(r, string.Empty), r.Sucesso ? r.Valor : null);
    }
}
