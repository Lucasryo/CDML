using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// v120 (dono, 15/12/2026): o que está pendurado num atendimento aberto, num lugar só (documento, receita, adendo, mapa...).
/// "Devolver à espera" só vale com a lista vazia; o texto da evolução NÃO entra (fica como rascunho, decisão do dono). A mesma
/// leitura decide o atalho da recusa do B22 e a linha do Meu dia. Uma leitura depois da outra (nada em paralelo no mesmo
/// contexto); para no primeiro achado de cada tipo (<c>Any</c>), sem ler conteúdo clínico.
/// </summary>
public static class OQueTemNoAtendimento
{
    /// <summary>A frase da recusa: o que há e a saída.</summary>
    public static string Frase(IReadOnlyList<string> tem) =>
        $"Não dá para devolver à espera: o atendimento já tem {Juntar(tem)}. Apague ou cancele o que foi lançado, ou finalize o atendimento.";

    /// <summary>O que há pendurado no atendimento (vazio: pode voltar à espera), em palavras de clínica e na ordem da tela.</summary>
    public static async Task<IReadOnlyList<string>> LerAsync(IDadosDoFinanceiro dados, AtendimentoClinico at, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(at);
        var id = at.Id;
        var tem = new List<string>();

        async Task Se(string rotulo, Func<Task<bool>> existe)
        {
            if (!tem.Contains(rotulo) && await existe().ConfigureAwait(false)) tem.Add(rotulo);
        }

        // O documento cancelado na central (receita, atestado, pedido, documento: a central guarda a origem) não pendura mais nada.
        var cancelados = dados.Ler<DocumentoNaCentralDeDocumentos>().Where(c => c.AtendimentoId == id && c.CanceladoEm != null).Select(c => c.OrigemId);
        await Se("adendo", () => dados.ExisteAsync(dados.Ler<AdendoDaEvolucao>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("receita", () => dados.ExisteAsync(dados.Ler<Prescricao>().Where(x => x.AtendimentoId == id && !cancelados.Contains(x.Id)), ct)).ConfigureAwait(false);
        await Se("atestado", () => dados.ExisteAsync(dados.Ler<Atestado>().Where(x => x.AtendimentoId == id && !cancelados.Contains(x.Id)), ct)).ConfigureAwait(false);
        await Se("pedido de exame", () => dados.ExisteAsync(dados.Ler<PedidoDeExame>().Where(x => x.AtendimentoId == id && !cancelados.Contains(x.Id)), ct)).ConfigureAwait(false);
        await Se("documento", () => dados.ExisteAsync(dados.Ler<DocumentoClinico>().Where(x => x.AtendimentoId == id && !cancelados.Contains(x.Id)), ct)).ConfigureAwait(false);
        // A central espelha a receita, o atestado, o pedido e o documento já contados acima: aqui só o que nasceu só nela.
        var espelhados = dados.Ler<Prescricao>().Where(x => x.AtendimentoId == id).Select(x => x.Id)
            .Concat(dados.Ler<Atestado>().Where(x => x.AtendimentoId == id).Select(x => x.Id))
            .Concat(dados.Ler<PedidoDeExame>().Where(x => x.AtendimentoId == id).Select(x => x.Id))
            .Concat(dados.Ler<DocumentoClinico>().Where(x => x.AtendimentoId == id).Select(x => x.Id));
        await Se("documento", () => dados.ExisteAsync(dados.Ler<DocumentoNaCentralDeDocumentos>()
            .Where(x => x.AtendimentoId == id && x.CanceladoEm == null && !espelhados.Contains(x.OrigemId)), ct)).ConfigureAwait(false);
        await Se("documento", () => dados.ExisteAsync(dados.Ler<DocumentoImportado>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("anexo", () => dados.ExisteAsync(dados.Ler<AnexoDoPaciente>().Where(x => x.AtendimentoId == id && x.ApagadoEm == null), ct)).ConfigureAwait(false);
        await Se("exame de imagem", () => dados.ExisteAsync(dados.Ler<ExameDicom>().Where(x => x.AtendimentoId == id && x.RemovidoEm == null), ct)).ConfigureAwait(false);
        await Se("achado no mapa do corpo", () => dados.ExisteAsync(dados.Ler<AchadoPorRegiao>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("achado no mapa do corpo", () => dados.ExisteAsync(dados.Ler<AdendoAoExamePorRegiao>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("resultado de exame", () => dados.ExisteAsync(dados.Ler<ResultadoDeExame>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("ficha preenchida", () => dados.ExisteAsync(dados.Ler<FichaPreenchida>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        await Se("procedimento", () => dados.ExisteAsync(dados.Ler<ProcedimentoNoAtendimento>().Where(x => x.AtendimentoId == id && x.RemovidoEm == null), ct)).ConfigureAwait(false);
        await Se("glicemia", () => dados.ExisteAsync(dados.Ler<GlicemiaNoAtendimento>().Where(x => x.AtendimentoId == id), ct)).ConfigureAwait(false);
        return tem;
    }

    private static string Juntar(IReadOnlyList<string> partes) => partes.Count switch
    {
        0 => "registro",
        1 => partes[0],
        _ => string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1],
    };
}
