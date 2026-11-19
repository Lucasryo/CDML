using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O acesso do paciente ao portal sobre o serviço da aplicação: só repasse.</summary>
public sealed class AcessoDoPortalSobreOMotor(IServicoDeAcessoDoPaciente servico) : IAcessoDoPortalNaTela
{
    public Task<Resultado<AcessoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default) => servico.GerarAsync(pacienteId, ct);

    public Task<Resultado<AcessoGerado>> NovaSenhaAsync(Guid pacienteId, CancellationToken ct = default) => servico.NovaSenhaAsync(pacienteId, ct);

    public Task<SituacaoDoAcessoDoPaciente> SituacaoAsync(Guid pacienteId, CancellationToken ct = default) => servico.SituacaoAsync(pacienteId, ct);
}
