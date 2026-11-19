using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A triagem sobre o motor (IServicoDaTriagem). Só traduz.</summary>
public sealed class TriagemSobreOMotor(IServicoDaTriagem servico) : ITriagemNaTela
{
    public Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default) => servico.FilaAsync(ct);

    public Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default) => servico.TriagemAsync(agendamentoId, ct);

    public async Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default)
    {
        var r = await servico.TriarAsync(agendamentoId, triagem, ct);
        return r.Sucesso
            ? new TriagemGravada(ResultadoDaAcao.Feito($"Triagem gravada: {RegrasDaTriagem.Rotulo(r.Valor!.Classificacao)}.", r.Valor.Id), r.Valor)
            : new TriagemGravada(Traducao.Acao(r, string.Empty), null);
    }

    public ClassificacaoDeRisco Sugerir(TriagemInformada triagem) => servico.Sugerir(triagem);
}
