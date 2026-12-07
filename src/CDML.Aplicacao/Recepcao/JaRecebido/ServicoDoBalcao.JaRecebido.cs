using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

public sealed partial class ServicoDoBalcao
{
    /// <summary>
    /// v117 (Qualidade, LQ5): duas sessões com o mesmo receber aberto: a segunda ouve quem recebeu e quando ("Já recebido por Ana às
    /// 10:42"), não um "já foi recebido" sem dono que fazia a recepção duvidar e tentar de novo.
    /// </summary>
    private async Task<string> JaRecebidoAsync(Guid agendamentoId, CancellationToken ct)
    {
        var ultimo = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == agendamentoId && r.EstornadoEm == null)
            .OrderByDescending(r => r.RecebidoEm).Select(r => new { r.RecebidoPorNome, r.RecebidoEm }), ct).ConfigureAwait(false);
        return ultimo is null ? "Este atendimento já foi recebido." : JaRecebidoNoBalcao.Frase(ultimo.RecebidoPorNome, ultimo.RecebidoEm);
    }
}
