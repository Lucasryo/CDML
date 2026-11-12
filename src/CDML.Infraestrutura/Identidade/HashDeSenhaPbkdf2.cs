using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CDML.Aplicacao.Acesso;

namespace CDML.Infraestrutura.Identidade;

/// <summary>
/// Hash de senha com PBKDF2-HMAC-SHA256, 600 000 iterações (recomendação OWASP de 2023), sal de
/// 16 bytes e chave de 32. O texto gravado diz o algoritmo e as iterações
/// (<c>pbkdf2-sha256$600000$sal$hash</c>): quando o número subir, a senha é recalculada na
/// próxima entrada certa, sem pedir nada à pessoa. Por que PBKDF2 e não Argon2id: ver
/// docs/decisoes/acesso-01-senha-e-segundo-fator.md.
/// </summary>
public sealed class HashDeSenhaPbkdf2 : IHashDeSenha
{
    public const int IteracoesAtuais = 600_000;
    private const string Prefixo = "pbkdf2-sha256";
    private const int TamanhoDoSal = 16;
    private const int TamanhoDaChave = 32;

    private readonly int _iteracoes;
    private readonly string _hashEmVao;

    public HashDeSenhaPbkdf2() : this(IteracoesAtuais) { }

    /// <summary>Iterações menores só para os testes (que calculam centenas de hashes).</summary>
    public HashDeSenhaPbkdf2(int iteracoes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iteracoes, 1);
        _iteracoes = iteracoes;
        _hashEmVao = Calcular("conferência-em-vão-" + Guid.NewGuid());
    }

    public string Calcular(string senha)
    {
        ArgumentNullException.ThrowIfNull(senha);
        var sal = RandomNumberGenerator.GetBytes(TamanhoDoSal);
        var chave = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(senha), sal, _iteracoes, HashAlgorithmName.SHA256, TamanhoDaChave);
        return string.Join('$', Prefixo, _iteracoes.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(sal), Convert.ToBase64String(chave));
    }

    public ConferenciaDeSenha Conferir(string senha, string hashGravado)
    {
        ArgumentNullException.ThrowIfNull(senha);
        var partes = (hashGravado ?? string.Empty).Split('$');
        if (partes.Length != 4 || partes[0] != Prefixo ||
            !int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iteracoes) || iteracoes < 1)
        {
            return ConferenciaDeSenha.Errada;
        }

        byte[] sal, esperada;
        try
        {
            sal = Convert.FromBase64String(partes[2]);
            esperada = Convert.FromBase64String(partes[3]);
        }
        catch (FormatException)
        {
            return ConferenciaDeSenha.Errada;
        }

        var calculada = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(senha), sal, iteracoes, HashAlgorithmName.SHA256, esperada.Length);
        if (!CryptographicOperations.FixedTimeEquals(calculada, esperada))
        {
            return ConferenciaDeSenha.Errada;
        }

        return iteracoes < _iteracoes ? ConferenciaDeSenha.CertaPrecisaRecalcular : ConferenciaDeSenha.Certa;
    }

    public void ConferirEmVao(string senha) => _ = Conferir(senha ?? string.Empty, _hashEmVao);
}
