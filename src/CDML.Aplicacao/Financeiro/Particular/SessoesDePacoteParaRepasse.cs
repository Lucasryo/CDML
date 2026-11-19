using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Particular;

/// <summary>
/// As sessões de pacote que o repasse lê. O valor de cada sessão é o preço do pacote dividido pelas sessões
/// (<see cref="Dinheiro.Dividir"/>: centavo para baixo, a sobra na primeira), na ordem em que as sessões foram usadas; a soma
/// das sessões de um pacote inteiro é o preço. "Pago" é a conta a receber do pacote quitada: o repasse nasce do dinheiro recebido.
/// Sessão devolvida e pacote cancelado não vêm.
/// </summary>
public sealed class SessoesDePacoteParaRepasse(IDadosDoFinanceiro dados) : ISessoesDePacoteParaRepasse
{
    public async Task<IReadOnlyList<SessaoDePacoteParaRepasse>> RealizadasAsync(DateOnly de, DateOnly ate, Guid? profissionalId, CancellationToken ct = default)
    {
        var noPeriodo = await dados.ListarAsync(
            from c in dados.Ler<ConsumoDePacote>()
            join a in dados.Ler<Agendamento>() on c.AgendamentoId equals a.Id
            join p in dados.Ler<PacoteDoPaciente>() on c.PacoteId equals p.Id
            where c.DevolvidoEm == null && p.CanceladoEm == null && c.Dia >= de && c.Dia <= ate && (profissionalId == null || a.ProfissionalId == profissionalId)
            select new { c.Id, c.PacoteId, c.AgendamentoId, a.ProfissionalId, p.PacienteId, c.Dia, p.Nome, p.CodigoDoProcedimento, p.Tipo, p.Preco, p.Sessoes, p.TituloId },
            ct).ConfigureAwait(false);
        if (noPeriodo.Count == 0) return [];

        // A posição de cada sessão no pacote (para o centavo que sobra ir sempre à mesma) conta todas as sessões vivas do pacote.
        var pacotes = noPeriodo.Select(s => s.PacoteId).Distinct().ToList();
        var ordem = (await dados.ListarAsync(dados.Ler<ConsumoDePacote>().Where(c => pacotes.Contains(c.PacoteId) && c.DevolvidoEm == null)
                .Select(c => new { c.Id, c.PacoteId, c.ConsumidoEm }), ct).ConfigureAwait(false))
            .GroupBy(c => c.PacoteId)
            .SelectMany(g => g.OrderBy(c => c.ConsumidoEm).ThenBy(c => c.Id).Select((c, i) => (c.Id, Posicao: i)))
            .ToDictionary(x => x.Id, x => x.Posicao);
        var titulos = noPeriodo.Select(s => s.TituloId).Distinct().ToList();
        var pagos = (await dados.ListarAsync(dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id)), ct).ConfigureAwait(false))
            .Where(t => !t.Cancelado && t.Parcelas.Sum(p => p.Saldo) == 0).Select(t => t.Id).ToHashSet();

        return noPeriodo.Select(s =>
        {
            var valores = Dinheiro.Dividir(s.Preco, s.Sessoes);
            var posicao = Math.Min(ordem.GetValueOrDefault(s.Id), valores.Count - 1);
            return new SessaoDePacoteParaRepasse(s.Id, s.AgendamentoId, s.ProfissionalId, s.PacienteId, s.Dia, s.Nome, s.CodigoDoProcedimento, s.Tipo,
                valores[posicao], pagos.Contains(s.TituloId));
        }).OrderBy(s => s.Data).ToList();
    }
}
