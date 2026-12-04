using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Escrita;
using CDML.Web.Telas.Consultorio.Evolucoes;

namespace CDML.Web.Ligacoes;

/// <summary>A escrita no consultório sobre o motor (ServicoDaEscrita): só traduz o resultado para a tela.</summary>
public sealed class EscritaSobreOMotor(IServicoDaEscrita servico) : IEscritaNaTela
{
    public Task<IReadOnlyList<AtalhoNaTela>> AtalhosAsync(string? busca = null, CancellationToken ct = default) => servico.AtalhosAsync(busca, ct);

    public Task<bool> TemAtalhosAsync(CancellationToken ct = default) => servico.TemAtalhosAsync(ct);

    public async Task<ResultadoDaAcao> SalvarAtalhoAsync(Guid? id, string? atalho, string? texto, CancellationToken ct = default)
    {
        var r = await servico.SalvarAtalhoAsync(id, atalho, texto, ct);
        return IKitsNaTela.Traduzir(r, "Atalho salvo", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ApagarAtalhoAsync(Guid id, CancellationToken ct = default) =>
        Traducao.Acao(await servico.ApagarAtalhoAsync(id, ct), "Atalho apagado");

    public async Task<ResultadoDaAcao> RegistrarConferenciaAsync(ConferenciaFeita feita, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarConferenciaAsync(feita, ct), "Conferência registrada");

    public async Task<BuscaNaTela> BuscarNoProntuarioAsync(Guid pacienteId, string? termo, int pagina = 1, CancellationToken ct = default)
    {
        var r = await servico.BuscarNoProntuarioAsync(pacienteId, termo, pagina, ct);
        return new BuscaNaTela(Traducao.Acao(r, "Busca feita"), r.Sucesso ? r.Valor : null);
    }
}
