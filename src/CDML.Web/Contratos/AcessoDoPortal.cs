using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portal;

namespace CDML.Web.Contratos;

// O acesso do paciente ao portal, como a recepção o gera e consulta (decisão do dono, 19/11/2026). Os registros são os da
// aplicação (Aplicacao/Portal); aqui só o contrato que a tela injeta (um escopo por chamada, PorOperacao).

/// <summary>Gerar o acesso, gerar nova senha e ler a situação do acesso de um paciente.</summary>
public interface IAcessoDoPortalNaTela
{
    Task<Resultado<AcessoGerado>> GerarAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<AcessoGerado>> NovaSenhaAsync(Guid pacienteId, CancellationToken ct = default);

    Task<SituacaoDoAcessoDoPaciente> SituacaoAsync(Guid pacienteId, CancellationToken ct = default);
}
