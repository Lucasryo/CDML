using CDML.Aplicacao.Financeiro.Dmed;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>Financeiro › DMED sobre o serviço da Dmed. Só traduz.</summary>
public sealed class DmedSobreOMotor(IServicoDaDmed servico) : IDmedNaTela
{
    public Task<ConferenciaDaDmed> ConferirAsync(int ano, CancellationToken ct = default) => servico.ConferirAsync(ano, ct);

    public async Task<DmedGerada> GerarAsync(int ano, DeclaranteDaDmed declarante, CancellationToken ct = default)
    {
        var r = await servico.GerarAsync(ano, declarante, ct);
        return new DmedGerada(Traducao.Acao(r, r.Sucesso && r.Valor is { } a
            ? $"Arquivo gerado: {a.Responsaveis} responsáveis pelo pagamento. Entregue ao contador para importar no PGD Dmed e transmitir."
            : string.Empty), r.Sucesso ? r.Valor : null);
    }
}
