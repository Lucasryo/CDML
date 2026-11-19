using CDML.Aplicacao.Implantacao;

namespace CDML.Web.Contratos;

/// <summary>
/// A primeira configuração da clínica: lê o que já está cadastrado e devolve o roteiro avaliado
/// (<see cref="RoteiroDaPrimeiraConfiguracao"/>). Serve a tela do roteiro e o cartão "pronto para abrir" do Início.
/// </summary>
public interface IPrimeiraConfiguracao
{
    Task<RoteiroAvaliado> AvaliarAsync(CancellationToken ct = default);
}
