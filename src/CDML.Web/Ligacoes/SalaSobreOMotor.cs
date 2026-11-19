using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A sala de procedimentos sobre o motor (IServicoDaSala). Só traduz.</summary>
public sealed class SalaSobreOMotor(IServicoDaSala servico) : ISalaNaTela
{
    public Task<FilaDaSala> FilaAsync(CancellationToken ct = default) => servico.FilaAsync(ct);

    public async Task<ResultadoDaAcao> RegistrarAsync(Guid procedimentoId, DesfechoNaSala desfecho, string? observacao, CancellationToken ct = default) =>
        Traducao.Acao(await servico.RegistrarAsync(procedimentoId, desfecho, observacao, ct), $"Registrado: {ExecucaoNaSala.Rotulo(desfecho).ToLowerInvariant()}.");
}
