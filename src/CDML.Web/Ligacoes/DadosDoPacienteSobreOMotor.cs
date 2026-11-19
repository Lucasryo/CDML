using CDML.Aplicacao.Implantacao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Os dados de um paciente sobre o serviço. Só traduz.</summary>
public sealed class DadosDoPacienteSobreOMotor(IServicoDosDadosDoPaciente servico) : IDadosDoPacienteNaTela
{
    public async Task<ExportacaoGerada> GerarAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var r = await servico.GerarAsync(pacienteId, ct);
        return new ExportacaoGerada(Traducao.Acao(r, "Os dados do paciente foram baixados: entregue o ZIP só ao titular."), r.Sucesso ? r.Valor : null);
    }
}
