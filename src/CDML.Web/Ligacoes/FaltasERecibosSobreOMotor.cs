using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao.Faltas;
using CDML.Aplicacao.Recepcao.Recibos;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O paciente faltoso sobre o serviço da recepção: só repasse.</summary>
public sealed class FaltasSobreOMotor(IServicoDasFaltas servico) : IFaltasNaTela
{
    public Task<FaltasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) => servico.DoPacienteAsync(pacienteId, ct);

    public Task<IReadOnlyDictionary<Guid, FaltasDoPaciente>> DosPacientesAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default) =>
        servico.DosPacientesAsync(pacientes, ct);

    public Task<RegraDoFaltosoNaTela> RegraAsync(CancellationToken ct = default) => servico.RegraAsync(ct);

    public Task<Resultado> DefinirRegraAsync(int minimo, int meses, CancellationToken ct = default) => servico.DefinirRegraAsync(minimo, meses, ct);
}

/// <summary>O recibo anual do particular sobre o serviço da recepção: só repasse.</summary>
public sealed class ReciboAnualSobreOMotor(IServicoDoReciboAnual servico) : IReciboAnualNaTela
{
    public Task<IReadOnlyList<int>> AnosComPagamentoAsync(Guid pacienteId, CancellationToken ct = default) => servico.AnosComPagamentoAsync(pacienteId, ct);

    public Task<Resultado<ReciboAnualDoParticular>> EmitirAsync(Guid pacienteId, int ano, CancellationToken ct = default) => servico.EmitirAsync(pacienteId, ano, ct);
}
