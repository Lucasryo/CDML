using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CDML.Dominio.Acesso;

namespace CDML.Dominio.Portal;

/// <summary>
/// As regras do acesso do paciente ao portal (decisão do dono, 19/11/2026):
/// - o usuário é o e-mail do paciente quando a ficha tem e-mail; sem e-mail, é "primeiro.ultimo" do nome, sem acento,
///   com um número no fim quando já existe (maria.souza, maria.souza2…);
/// - a senha provisória é aleatória e forte (16 caracteres, com maiúscula, minúscula, número e símbolo, sem os caracteres
///   que se confundem no papel: 0/O, 1/l/I) e passa pela mesma <see cref="PoliticaDeSenha"/> da equipe.
/// </summary>
public static class RegrasDoAcessoDoPaciente
{
    public const int TamanhoMaximoDoUsuario = 120;
    public const int TamanhoDaSenhaGerada = 16;

    private const string Maiusculas = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Minusculas = "abcdefghijkmnopqrstuvwxyz";
    private const string Numeros = "23456789";
    private const string Simbolos = "!@#$%&*?+-";

    private static readonly HashSet<string> Particulas = new(StringComparer.Ordinal) { "da", "de", "do", "das", "dos", "e", "di", "du" };

    public static string Normalizar(string usuario) => (usuario ?? string.Empty).Trim().ToLowerInvariant();

    /// <summary>O usuário de partida: o e-mail, se houver; senão "primeiro.ultimo" do nome. Nunca vazio.</summary>
    public static string Sugerir(string nome, string? email)
    {
        if (!string.IsNullOrWhiteSpace(email) && email.Contains('@', StringComparison.Ordinal))
        {
            return Normalizar(email);
        }

        var partes = SemAcento(nome ?? string.Empty).ToLowerInvariant()
            .Split([' ', '\t', '-', '\''], StringSplitOptions.RemoveEmptyEntries)
            .Select(p => new string(p.Where(char.IsAsciiLetterOrDigit).ToArray()))
            .Where(p => p.Length > 0 && !Particulas.Contains(p))
            .ToList();
        var base_ = partes.Count switch
        {
            0 => "paciente",
            1 => partes[0],
            _ => $"{partes[0]}.{partes[^1]}",
        };
        return base_.Length > 60 ? base_[..60] : base_;
    }

    /// <summary>
    /// O primeiro usuário livre a partir da sugestão: a própria sugestão ou ela com 2, 3… No e-mail, o número entra antes do @
    /// ("ana2@exemplo.com"), só como nome de entrada: o e-mail do cadastro não muda.
    /// </summary>
    public static string Livre(string sugestao, IReadOnlyCollection<string> existentes)
    {
        ArgumentNullException.ThrowIfNull(existentes);
        var usados = new HashSet<string>(existentes.Select(Normalizar), StringComparer.Ordinal);
        var s = Normalizar(sugestao);
        if (!usados.Contains(s)) return s;
        var arroba = s.IndexOf('@', StringComparison.Ordinal);
        for (var n = 2; ; n++)
        {
            var candidato = arroba < 0 ? $"{s}{n}" : $"{s[..arroba]}{n}{s[arroba..]}";
            if (!usados.Contains(candidato)) return candidato;
        }
    }

    /// <summary>Uma senha provisória forte, aleatória de verdade (gerador criptográfico), que passa na política de senha.</summary>
    public static string GerarSenha(string usuario)
    {
        while (true)
        {
            var c = new char[TamanhoDaSenhaGerada];
            c[0] = Sortear(Maiusculas);
            c[1] = Sortear(Minusculas);
            c[2] = Sortear(Numeros);
            c[3] = Sortear(Simbolos);
            const string todos = Maiusculas + Minusculas + Numeros + Simbolos;
            for (var i = 4; i < c.Length; i++) c[i] = Sortear(todos);
            // Embaralha (Fisher–Yates) para os quatro obrigatórios não ficarem sempre no começo.
            for (var i = c.Length - 1; i > 0; i--)
            {
                var j = RandomNumberGenerator.GetInt32(i + 1);
                (c[i], c[j]) = (c[j], c[i]);
            }

            var senha = new string(c);
            if (PoliticaDeSenha.Conferir(senha, usuario) is null) return senha;
        }
    }

    private static char Sortear(string alfabeto) => alfabeto[RandomNumberGenerator.GetInt32(alfabeto.Length)];

    private static string SemAcento(string texto)
    {
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var ch in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
