using CDML.Aplicacao.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>O seletor "Profissional" sobre o serviço do consultório: só repasse.</summary>
public sealed class VisaoDoConsultorioSobreOMotor(IVisaoDoConsultorio servico) : IVisaoDoConsultorioNaTela
{
    public Task<VisaoDoConsultorio> LerAsync(CancellationToken ct = default) => servico.LerAsync(ct);

    public Task EscolherAsync(Guid? profissionalId, CancellationToken ct = default) => servico.EscolherAsync(profissionalId, ct);
}
