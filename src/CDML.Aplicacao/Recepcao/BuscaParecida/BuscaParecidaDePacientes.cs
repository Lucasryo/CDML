namespace CDML.Aplicacao.Recepcao.BuscaParecida;

/// <summary>
/// O pedido de nomes parecidos: as palavras já normalizadas (<see cref="RegraDaBuscaParecida.Palavras"/>), quantos trazer e,
/// para o aviso de possível duplicado do cadastro, a data de nascimento que tem de bater e o cadastro que não conta (o próprio).
/// </summary>
public sealed record PedidoDeParecidos(IReadOnlyList<string> Palavras, int Limite, bool SoAtivos = true, DateOnly? Nascimento = null, Guid? Ignorar = null);

/// <summary>
/// v113 (dono, 04/12/2026): a busca que perdoa erro de digitação ("catia sousa" acha "Kátia Souza"). A semelhança é do banco
/// (extensões pg_trgm e unaccent do PostgreSQL). Sem as extensões, ou com o banco recusando, devolve vazio: a busca de sempre
/// continua, sem erro. Devolve os pacientes do mais parecido para o menos.
/// </summary>
public interface IBuscaParecidaDePacientes
{
    Task<IReadOnlyList<Guid>> ParecidosAsync(PedidoDeParecidos pedido, CancellationToken ct = default);
}

/// <summary>A regra pura da busca parecida: o que entra na comparação e com que rigor.</summary>
public static class RegraDaBuscaParecida
{
    /// <summary>
    /// Quanto cada palavra digitada tem de se parecer com um trecho do nome, na conta do PostgreSQL (word_similarity, 0 a 1). Baixo
    /// de propósito: uma letra trocada numa palavra de cinco letras ("bemta" por "Benta") dá 0,33. Quem decide o que aparece é a
    /// ORDEM (do mais parecido para o menos) e o teto de <see cref="MaximoDeParecidos"/>. Medido com 4 mil nomes fictícios.
    /// </summary>
    public const double Limiar = 0.3;

    /// <summary>O rigor da conta em memória da prévia (parte dos trigramas da palavra achada numa palavra do nome).</summary>
    public const double LimiarEmMemoria = 0.5;

    /// <summary>Só há busca parecida com ao menos uma palavra deste tamanho: "ana" e "lu" já são achados pelo trecho exato.</summary>
    public const int LetrasDaPalavraQueVale = 4;

    public const int MaximoDePalavras = 5;

    /// <summary>Quantos parecidos, no máximo, entram depois dos exatos.</summary>
    public const int MaximoDeParecidos = 10;

    /// <summary>As letras que soam igual no português escrito de nomes: Kátia/Cátia, Yasmin/Iasmin, Wagner/Vagner, Souza/Sousa.</summary>
    public const string LetrasTrocadas = "kywz";

    public const string LetrasNoLugar = "civs";

    /// <summary>Sem acento, em minúsculas e com as letras que soam igual trocadas. O banco faz a MESMA conta no nome gravado.</summary>
    public static string Normalizar(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var limpo = BuscaSemAcento.SemAcento(texto).ToCharArray();
        for (var i = 0; i < limpo.Length; i++)
        {
            var onde = LetrasTrocadas.IndexOf(limpo[i], StringComparison.Ordinal);
            if (onde >= 0) limpo[i] = LetrasNoLugar[onde];
        }

        return new string(limpo);
    }

    /// <summary>
    /// As palavras que entram na comparação: só letras, com 3 ou mais, no máximo cinco. Vazio (não há busca parecida) quando o
    /// termo tem número (CPF, telefone, data, carteirinha) ou nenhuma palavra de 4 letras.
    /// </summary>
    public static IReadOnlyList<string> Palavras(string? termo)
    {
        var t = (termo ?? string.Empty).Trim();
        if (t.Length == 0 || t.Any(char.IsDigit)) return [];
        var palavras = Normalizar(t).Split([' ', '-', '.', ',', '\''], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.Length >= 3 && p.All(char.IsLetter)).Distinct(StringComparer.Ordinal).Take(MaximoDePalavras).ToList();
        return palavras.Any(p => p.Length >= LetrasDaPalavraQueVale) ? palavras : [];
    }
}
