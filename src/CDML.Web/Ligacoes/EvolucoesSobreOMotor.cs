using CDML.Aplicacao.Consultorio;
using CDML.Web.Telas.Consultorio.Evolucoes;

namespace CDML.Web.Ligacoes;

/// <summary>As evoluções anteriores sobre o motor (ServicoDasEvolucoes): só traduz o resultado para a tela.</summary>
public sealed class EvolucoesSobreOMotor(IServicoDasEvolucoes servico) : IEvolucoesNaTela
{
    public async Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var r = await servico.DoPacienteAsync(pacienteId, ct);
        return new EvolucoesNaTela(Traducao.Acao(r, "Evoluções lidas"), r.Sucesso ? r.Valor : null);
    }

    public async Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default)
    {
        var r = await servico.ImprimirAsync(pacienteId, escolhidas, de, ate, ct);
        return new ImpressaoNaTela(Traducao.Acao(r, "Evoluções prontas para imprimir"), r.Sucesso ? r.Valor : null);
    }

    public async Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        var r = await servico.CopiarUltimaAsync(atendimentoId, ct);
        return new UltimaNaTela(Traducao.Acao(r, r.Sucesso ? r.Valor!.Aviso : "Copiada"), r.Sucesso ? r.Valor : null);
    }

    public Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default) => servico.ModelosAsync(ct);

    public async Task<ModeloSalvoNaTela> SalvarComoModeloAsync(Guid atendimentoId, ModeloDaEvolucaoInformado modelo, CancellationToken ct = default)
    {
        var r = await servico.SalvarComoModeloAsync(atendimentoId, modelo, ct);
        return new ModeloSalvoNaTela(Traducao.Acao(r, r.Sucesso && r.Valor!.Atualizado ? "Modelo atualizado" : "Modelo salvo"), r.Sucesso ? r.Valor : null);
    }

    public async Task<ModeloProntoNaTela> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default)
    {
        var r = await servico.UsarModeloAsync(atendimentoId, modeloId, ct);
        return new ModeloProntoNaTela(Traducao.Acao(r, "Modelo no texto"), r.Sucesso ? r.Valor : null);
    }
}
