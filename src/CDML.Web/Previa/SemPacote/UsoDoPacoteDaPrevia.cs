using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;

namespace CDML.Web.Previa;

/// <summary>A prévia não tem pacote para tirar: nada aparece.</summary>
public sealed class UsoDoPacoteDaPrevia : IUsoDoPacoteNoAtendimento
{
    public Task<UsoDoPacote> EstadoAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(new UsoDoPacote(null, false));

    public Task<Resultado> NaoUsarAsync(Guid agendamentoId, string? motivo, CancellationToken ct = default) => Task.FromResult(Resultado.Falha("A prévia não grava."));

    public Task<Resultado> UsarDeNovoAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(Resultado.Falha("A prévia não grava."));
}
