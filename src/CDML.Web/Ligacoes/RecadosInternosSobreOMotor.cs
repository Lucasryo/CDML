using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Os recados internos sobre o serviço da recepção: só repasse.</summary>
public sealed class RecadosInternosSobreOMotor(IServicoDosRecadosInternos servico) : IRecadosInternosNaTela
{
    public Task<IReadOnlyList<PessoaDaEquipe>> PessoasAsync(CancellationToken ct = default) => servico.PessoasAsync(ct);

    public Task<Resultado<Guid>> EnviarAsync(DadosDoRecadoInterno dados, CancellationToken ct = default) => servico.EnviarAsync(dados, ct);

    public Task<IReadOnlyList<RecadoInternoNaTela>> RecebidosAsync(CancellationToken ct = default) => servico.RecebidosAsync(ct);

    public Task<IReadOnlyList<RecadoInternoNaTela>> EnviadosAsync(CancellationToken ct = default) => servico.EnviadosAsync(ct);

    public Task<Resultado> MarcarComoLidoAsync(Guid recadoId, CancellationToken ct = default) => servico.MarcarComoLidoAsync(recadoId, ct);

    public Task<RecadosInternosNovos> NovosAsync(CancellationToken ct = default) => servico.NovosAsync(ct);
}
