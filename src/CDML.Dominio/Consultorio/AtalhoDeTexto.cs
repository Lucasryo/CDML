using System.Text.RegularExpressions;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// Um atalho de texto do profissional (v111): ";normal" vira um parágrafo dele ao digitar (ou ditar) o atalho e dar espaço ou
/// Enter na evolução e no documento. Texto puro: sem chaves, sem variáveis. É de quem criou e de mais ninguém; o atalho é único
/// por profissional. Não é dado de paciente: pode ser apagado.
/// </summary>
public sealed partial class AtalhoDeTexto
{
    /// <summary>O atalho começa por este sinal: assim nenhuma palavra comum do texto vira atalho sem querer.</summary>
    public const char Sinal = ';';
    public const int AtalhoMinimo = 2;
    public const int AtalhoMaximo = 24;
    public const int TextoMaximo = 2000;
    public const int MaximoPorProfissional = 200;

    private AtalhoDeTexto()
    {
        Atalho = string.Empty;
        Texto = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o atalho passa para o cadastro que fica, se ele não tem um igual.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>Como se digita, em minúsculas, com o sinal na frente (";normal").</summary>
    public string Atalho { get; private set; }

    public string Texto { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    public static AtalhoDeTexto Criar(Guid profissionalId, string? atalho, string? texto, DateTimeOffset agora)
    {
        if (profissionalId == Guid.Empty) throw new RegraVioladaException("O atalho é de um profissional.", "atalho");
        var a = new AtalhoDeTexto { Id = Guid.NewGuid(), ProfissionalId = profissionalId };
        a.Alterar(atalho, texto, agora);
        return a;
    }

    public void Alterar(string? atalho, string? texto, DateTimeOffset agora)
    {
        var erros = new List<ErroDeCampo>();
        string? forma = null;
        try { forma = Normalizar(atalho); }
        catch (RegraVioladaException e) { erros.Add(new ErroDeCampo("atalho", e.Message)); }

        var t = (texto ?? string.Empty).ReplaceLineEndings("\n").Trim();
        if (t.Length == 0) erros.Add(new ErroDeCampo("texto", "Escreva o texto que o atalho vai trazer."));
        else if (t.Length > TextoMaximo) erros.Add(new ErroDeCampo("texto", $"O texto do atalho vai até {TextoMaximo} letras (este tem {t.Length})."));
        else if (t.Contains('{', StringComparison.Ordinal) || t.Contains('}', StringComparison.Ordinal))
        {
            erros.Add(new ErroDeCampo("texto", "O atalho é texto puro: tire as chaves."));
        }

        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        Atalho = forma!;
        Texto = t;
        AlteradoEm = agora;
    }

    /// <summary>
    /// A forma do atalho: minúsculas, o sinal na frente (quem escreve "normal" ganha ";normal") e depois só letras, números,
    /// hífen ou sublinhado, de <see cref="AtalhoMinimo"/> a <see cref="AtalhoMaximo"/> no total. Sem espaço: o espaço é o que dispara.
    /// </summary>
    public static string Normalizar(string? atalho)
    {
        var a = (atalho ?? string.Empty).Trim().ToLowerInvariant();
        if (a.Length == 0) throw new RegraVioladaException("Escreva o atalho (por exemplo ;normal).", "atalho");
        if (a[0] != Sinal) a = Sinal + a;
        if (a.Length < AtalhoMinimo || a.Length > AtalhoMaximo)
        {
            throw new RegraVioladaException($"O atalho tem de {AtalhoMinimo - 1} a {AtalhoMaximo - 1} letras depois do ponto e vírgula.", "atalho");
        }

        if (!Forma().IsMatch(a)) throw new RegraVioladaException("No atalho, só letras, números e hífen, sem espaço (por exemplo ;normal).", "atalho");
        return a;
    }

    [GeneratedRegex(@"^;[\p{L}\p{Nd}_-]+$")]
    private static partial Regex Forma();
}

/// <summary>
/// A regra da expansão (uma só, com teste de tabela): o atalho expande quando é a palavra INTEIRA logo antes do cursor, seguida
/// do espaço ou do Enter que a pessoa acabou de dar. Nunca dentro de palavra ("exame;normal "), nem com pontuação colada
/// (";normal."), nem atalho que não é do profissional. O ditado por voz escreve sem tecla: aí vale o atalho no fim do que entrou.
/// </summary>
public static class ExpansaoDeAtalho
{
    /// <summary>
    /// <paramref name="antes"/>: o texto do campo até o cursor. <paramref name="semTecla"/>: o texto entrou sem digitação (ditado),
    /// então o atalho no fim vale mesmo sem espaço depois. Devolve o novo texto até o cursor, ou nulo quando nada expande.
    /// </summary>
    public static string? Expandir(string? antes, IReadOnlyDictionary<string, string>? atalhos, bool semTecla = false)
    {
        if (string.IsNullOrEmpty(antes) || atalhos is null || atalhos.Count == 0) return null;
        var fim = antes.Length;
        var disparo = string.Empty;
        if (antes[^1] is ' ' or '\n')
        {
            disparo = antes[^1].ToString();
            fim--;
        }
        else if (!semTecla)
        {
            return null;
        }

        var inicio = fim;
        while (inicio > 0 && !char.IsWhiteSpace(antes[inicio - 1])) inicio--;
        if (fim - inicio < AtalhoDeTexto.AtalhoMinimo || antes[inicio] != AtalhoDeTexto.Sinal) return null;
        var palavra = antes[inicio..fim].ToLowerInvariant();
        return atalhos.TryGetValue(palavra, out var texto) && !string.IsNullOrEmpty(texto) ? string.Concat(antes.AsSpan(0, inicio), texto, disparo) : null;
    }
}
