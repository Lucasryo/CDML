using CDML.Aplicacao.Recepcao.RiscoDeFalta;

namespace CDML.Web.Ligacoes;

/// <summary>v111, "Confirmar primeiro": o que o bloco da Rodada do dia lê (os horários em aberto do dia, na ordem do contato).</summary>
public interface IRiscoDeFaltaNaTela
{
    Task<RiscosDeFaltaDoDia> DoDiaAsync(DateOnly data, CancellationToken ct = default);
}

/// <summary>O risco de falta das telas sobre <see cref="IServicoDoRiscoDeFalta"/>: só repassa.</summary>
public sealed class RiscoDeFaltaSobreOMotor(IServicoDoRiscoDeFalta servico) : IRiscoDeFaltaNaTela
{
    public Task<RiscosDeFaltaDoDia> DoDiaAsync(DateOnly data, CancellationToken ct = default) => servico.DoDiaAsync(data, ct);
}
