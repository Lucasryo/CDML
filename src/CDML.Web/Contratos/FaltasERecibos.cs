using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao.Faltas;
using CDML.Aplicacao.Recepcao.Recibos;

namespace CDML.Web.Contratos;

// Recepção v8 (parte B): o que as telas pedem do paciente faltoso e do recibo anual do particular. Os registros são os da
// aplicação (Aplicacao/Recepcao/Faltas e Recibos); aqui só o contrato que a tela injeta (um escopo por chamada, PorOperacao).

/// <summary>As faltas do paciente e a regra do faltoso, como as telas leem e alteram.</summary>
public interface IFaltasNaTela
{
    Task<FaltasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, FaltasDoPaciente>> DosPacientesAsync(IReadOnlyCollection<Guid> pacientes, CancellationToken ct = default);

    Task<RegraDoFaltosoNaTela> RegraAsync(CancellationToken ct = default);

    Task<Resultado> DefinirRegraAsync(int minimo, int meses, CancellationToken ct = default);
}

/// <summary>O recibo anual do particular, para o Imposto de Renda.</summary>
public interface IReciboAnualNaTela
{
    Task<IReadOnlyList<int>> AnosComPagamentoAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<ReciboAnualDoParticular>> EmitirAsync(Guid pacienteId, int ano, CancellationToken ct = default);
}
