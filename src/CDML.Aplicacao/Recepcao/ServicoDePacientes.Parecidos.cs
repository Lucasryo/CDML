using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao.BuscaParecida;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v113 (dono, 04/12/2026): a busca que perdoa erro de digitação. O exato e o trecho continuam vindo primeiro, pela consulta de
/// sempre; os parecidos entram DEPOIS, marcados (<see cref="PacienteNaLista.Parecido"/>), só quando sobra lugar. Recurso
/// desligado, banco sem as extensões ou termo com número: a busca é a de sempre.
/// </summary>
public sealed partial class ServicoDePacientes
{
    private async Task<bool> BuscaParecidaLigadaAsync(CancellationToken ct) =>
        parecida is not null && await RecursoNoMotor.LigadoAsync(recursos, RecursosDaBuscaParecida.BuscaParecida, ct).ConfigureAwait(false);

    /// <summary>Acrescenta ao fim os pacientes de nome parecido que a busca exata não trouxe, do mais parecido para o menos.</summary>
    private async Task<IReadOnlyList<PacienteNaLista>> ComParecidosAsync(string? texto, IReadOnlyList<PacienteNaLista> exatos, int limite, CancellationToken ct)
    {
        var cabem = Math.Min(RegraDaBuscaParecida.MaximoDeParecidos, limite - exatos.Count);
        var palavras = RegraDaBuscaParecida.Palavras(texto);
        if (cabem <= 0 || palavras.Count == 0 || !await BuscaParecidaLigadaAsync(ct).ConfigureAwait(false))
        {
            return exatos;
        }

        var parecidos = await ParecidosNaListaAsync(palavras, exatos.Select(e => e.PacienteId).ToHashSet(), cabem, ct).ConfigureAwait(false);
        return parecidos.Count == 0 ? exatos : [.. exatos, .. parecidos];
    }

    private async Task<IReadOnlyList<PacienteNaLista>> ParecidosNaListaAsync(IReadOnlyList<string> palavras, HashSet<Guid> jaAchados, int cabem, CancellationToken ct)
    {
        var achados = await parecida!.ParecidosAsync(new PedidoDeParecidos(palavras, cabem + jaAchados.Count), ct).ConfigureAwait(false);
        var ids = achados.Where(id => !jaAchados.Contains(id)).Take(cabem).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var linhas = await Dados.ListarAsync(ConsultaDaBusca(null, FiltroDePacientes.Nenhum).Consulta.Where(l => ids.Contains(l.Id)), ct).ConfigureAwait(false);
        var naOrdem = linhas.OrderBy(l => ids.IndexOf(l.Id)).ToList();
        return (await NaListaAsync(naOrdem, ct).ConfigureAwait(false)).Select(p => p with { Parecido = true }).ToList();
    }

    /// <summary>
    /// A lista de Pacientes quando a busca exata não acha NINGUÉM: os de nome parecido, marcados, numa página só. Nulo: não há
    /// parecidos (ou não se aplica: filtro ligado, aba das fichas incompletas, termo com número, recurso desligado).
    /// </summary>
    private async Task<ListaDePacientes?> SoParecidosAsync(PedidoDaListaDePacientes pedido, FiltroDePacientes filtro, int tamanho, int cadastro, CancellationToken ct)
    {
        var palavras = RegraDaBuscaParecida.Palavras(pedido.Texto);
        if (palavras.Count == 0 || pedido.SoFichaIncompleta || filtro.Ativo || !await BuscaParecidaLigadaAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var itens = await ParecidosNaListaAsync(palavras, [], Math.Min(tamanho, RegraDaBuscaParecida.MaximoDeParecidos), ct).ConfigureAwait(false);
        if (itens.Count == 0)
        {
            return null;
        }

        var comHorario = itens.Count(i => i.ProximoAgendamento is not null);
        return new ListaDePacientes(new Pagina<PacienteNaLista>(itens, itens.Count, 1, tamanho), itens.Count, itens.Count(i => i.FichaIncompleta), comHorario, cadastro);
    }

    /// <summary>
    /// O aviso de possível duplicado do cadastro: além do mesmo nome, quem tem nome PARECIDO e a mesma data de nascimento
    /// ("Catia Sousa" com "Kátia Regina Souza", nascidas no mesmo dia). Avisa, não impede (a recepção confirma).
    /// </summary>
    private async Task<List<PossivelRepeticao>> RepeticoesParecidasAsync(string nome, DateOnly nascimento, Guid? ignorar, CancellationToken ct)
    {
        var palavras = RegraDaBuscaParecida.Palavras(nome);
        if (palavras.Count == 0 || !await BuscaParecidaLigadaAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var ids = await parecida!.ParecidosAsync(new PedidoDeParecidos(palavras, 3, SoAtivos: false, nascimento, ignorar), ct).ConfigureAwait(false);
        if (ids.Count == 0)
        {
            return [];
        }

        var achados = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Cadastros.Contraparte>().Where(c => ids.Contains(c.Id))
            .Select(c => new PossivelRepeticao(c.Id, c.Nome, nascimento)), ct).ConfigureAwait(false);
        var ordem = ids.ToList();
        return achados.OrderBy(a => ordem.IndexOf(a.PacienteId)).ToList();
    }
}
