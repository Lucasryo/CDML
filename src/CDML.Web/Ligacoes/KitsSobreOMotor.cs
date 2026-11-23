using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Evolucoes;

namespace CDML.Web.Ligacoes;

/// <summary>Os kits por diagnóstico sobre o motor (ServicoDosKits): só traduz o resultado para a tela.</summary>
public sealed class KitsSobreOMotor(IServicoDosKits servico) : IKitsNaTela
{
    public Task<IReadOnlyList<KitNaTela>> KitsAsync(string? busca = null, CancellationToken ct = default) => servico.KitsAsync(busca, ct);

    public async Task<ResultadoDaAcao> SalvarAsync(Guid? kitId, DadosDoKit dados, CancellationToken ct = default)
    {
        var r = await servico.SalvarAsync(kitId, dados, ct);
        return IKitsNaTela.Traduzir(r, "Kit salvo", r.Sucesso ? r.Valor : null);
    }

    public async Task<ResultadoDaAcao> ArquivarAsync(Guid kitId, CancellationToken ct = default) =>
        IKitsNaTela.Traduzir(await servico.ArquivarAsync(kitId, ct), "Kit arquivado");

    public async Task<ResultadoDaAcao> RegistrarAplicacaoAsync(Guid atendimentoId, Guid kitId, PartesDoKit partes, CancellationToken ct = default) =>
        IKitsNaTela.Traduzir(await servico.RegistrarAplicacaoAsync(atendimentoId, kitId, partes, ct), "Kit aplicado como rascunho: confira e ajuste");
}
