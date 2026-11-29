using System.Globalization;
using System.Text;
using CDML.Aplicacao.Implantacao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>
/// v95.1 (Chefe, 29/11/2026: a conversão da partida criou "Consulta de pediatria" ao lado da "Consulta Pediatria" que já existia, e
/// escreveu "Consulta de pEDIATRA"). Quando dois tipos de atendimento são o mesmo e como se escreve o nome. A comparação é a regra única
/// de nomes da casa, <see cref="NomesEquivalentes"/> (a mesma do importador): sem acento, sem caixa, sem pontuação, sem "de/da/do/com",
/// cada palavra pela raiz ("Pediatra" = "Pediatria", "Clínico geral" = "Clínica geral"). Palavra a palavra: "Psicologia infantil" não é
/// "Psicologia", nem "Neuropediatria" é "Pediatria".
/// </summary>
public static class NomeDoTipo
{
    private static readonly HashSet<string> Ligacoes = new(StringComparer.Ordinal) { "de", "da", "do", "das", "dos", "com", "e", "a", "o" };

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>A chave de comparação (<see cref="NomesEquivalentes.Chave"/>).</summary>
    public static string Chave(string? nome) => NomesEquivalentes.Chave(nome);

    /// <summary>O mesmo tipo, para a conversão e para a arrumação? (Duas chaves vazias não são o mesmo.)</summary>
    public static bool Semelhantes(string? a, string? b) => NomesEquivalentes.Iguais(a, b);

    /// <summary>A chave sem a palavra da natureza ("consulta", "retorno"): a mesma para "Consulta de angiologia" e para "ANGIOLOGISTA".</summary>
    public static string Assunto(string? nome) =>
        string.Join(' ', Chave(nome).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p != Chave("consulta") && p != Chave("retorno")));

    /// <summary>"Consulta de Pediatria" (de "Consulta de pEDIATRIA"): cada palavra com a primeira maiúscula, as ligações em minúscula.</summary>
    public static string Titulo(string? nome)
    {
        var palavras = (nome ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var saida = new StringBuilder();
        for (var i = 0; i < palavras.Length; i++)
        {
            var p = palavras[i].ToLower(Cultura);
            if (i > 0) saida.Append(' ');
            saida.Append(i > 0 && Ligacoes.Contains(p) ? p : char.ToUpper(p[0], Cultura) + p[1..]);
        }

        return saida.ToString();
    }
}
