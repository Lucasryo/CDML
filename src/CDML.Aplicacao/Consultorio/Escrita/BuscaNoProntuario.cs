using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Escrita;

/// <summary>O que a busca no prontuário acha: a evolução (com os adendos), o documento emitido aqui e o que veio de outro sistema.</summary>
public enum TipoDoAchado
{
    Evolucao = 1,
    Documento = 2,
    DocumentoImportado = 3,
}

/// <summary>
/// Um registro achado: quando, quem, o título e o trecho com o termo no meio (<paramref name="Antes"/>, <paramref name="Termo"/>
/// como está escrito no registro, <paramref name="Depois"/>). <paramref name="Id"/>: o atendimento (evolução), o documento na
/// central ou o importado. <paramref name="OrigemId"/> e <paramref name="TipoNaCentral"/>: para abrir a folha do documento.
/// <paramref name="Selo"/>: "Importado da …" no que veio de outro sistema.
/// </summary>
public sealed record AchadoNoProntuario(TipoDoAchado Tipo, Guid Id, Guid? AtendimentoId, Guid? OrigemId, TipoNaCentral? TipoNaCentral, DateTimeOffset Em,
    string Profissional, string Titulo, string Antes, string Termo, string Depois, string? Selo = null, bool Cancelado = false);

/// <summary>
/// A página da busca. <paramref name="Total"/>: os registros que têm o termo ("5 registros"). <paramref name="Limitado"/>: há
/// mais que <see cref="RegrasDaBuscaNoProntuario.Limite"/>, e a lista para nos mais novos. <paramref name="SoEvolucoes"/>: quem
/// buscou lê só as evoluções (a recepção com "Ver e imprimir evoluções"); os documentos ficaram de fora.
/// </summary>
public sealed record ResultadoDaBuscaNoProntuario(string Termo, int Total, int Pagina, IReadOnlyList<AchadoNoProntuario> Itens, bool TemMais, bool Limitado, bool SoEvolucoes);

/// <summary>As regras da busca que não dependem do banco: o termo aceito, o trecho em volta do termo e a paginação.</summary>
public static class RegrasDaBuscaNoProntuario
{
    public const int TermoMinimo = 3;
    public const int TermoMaximo = 60;
    public const int Limite = 50;
    public const int PorPagina = 10;
    public const int Raio = 70;

    /// <summary>O termo limpo, ou nulo quando é curto demais para buscar.</summary>
    public static string? Termo(string? termo)
    {
        var t = string.Join(' ', (termo ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (t.Length > TermoMaximo) t = t[..TermoMaximo];
        return t.Length < TermoMinimo ? null : t;
    }

    /// <summary>
    /// O trecho com o termo no meio, sem acento nem caixa na comparação e com o texto de verdade na resposta. Nulo quando o
    /// texto não tem o termo. As quebras de linha viram espaço; o corte ganha reticências.
    /// </summary>
    public static (string Antes, string Termo, string Depois)? Trecho(string? texto, string termo)
    {
        ArgumentNullException.ThrowIfNull(termo);
        if (string.IsNullOrEmpty(texto) || termo.Length == 0) return null;
        var i = ConferenciaAntesDeAssinar.Plano(texto).IndexOf(ConferenciaAntesDeAssinar.Plano(termo), StringComparison.Ordinal);
        if (i < 0) return null;
        var ini = Math.Max(0, i - Raio);
        var fim = Math.Min(texto.Length, i + termo.Length + Raio);
        var antes = (ini > 0 ? "…" : string.Empty) + EmLinha(texto[ini..i]).TrimStart();
        var depois = EmLinha(texto[(i + termo.Length)..fim]).TrimEnd() + (fim < texto.Length ? "…" : string.Empty);
        return (antes, texto.Substring(i, termo.Length), depois);
    }

    /// <summary>A página pedida dos achados já em ordem (do mais novo ao mais antigo), dentro do limite.</summary>
    public static ResultadoDaBuscaNoProntuario Paginar(string termo, IReadOnlyList<AchadoNoProntuario> achados, int total, int pagina, bool soEvolucoes)
    {
        ArgumentNullException.ThrowIfNull(achados);
        var dentro = achados.OrderByDescending(a => a.Em).ThenBy(a => a.Id).Take(Limite).ToList();
        var p = Math.Max(1, pagina);
        var itens = dentro.Skip((p - 1) * PorPagina).Take(PorPagina).ToList();
        return new ResultadoDaBuscaNoProntuario(termo, Math.Max(total, dentro.Count), p, itens, p * PorPagina < dentro.Count, total > Limite, soEvolucoes);
    }

    /// <summary>"5 registros", "1 registro", "Nenhum registro"; com o limite, diz que mostra os mais novos.</summary>
    public static string Contagem(ResultadoDaBuscaNoProntuario r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var n = r.Total switch { 0 => "Nenhum registro", 1 => "1 registro", _ => $"{r.Total} registros" };
        return r.Limitado ? $"{n}; aqui, os {Limite} mais novos" : n;
    }

    /// <summary>Numa linha só, guardando o espaço das pontas (o termo não cola na palavra vizinha).</summary>
    private static string EmLinha(string s)
    {
        if (s.Length == 0) return s;
        var junto = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (junto.Length == 0) return " ";
        return (char.IsWhiteSpace(s[0]) ? " " : string.Empty) + junto + (char.IsWhiteSpace(s[^1]) ? " " : string.Empty);
    }
}
