using System.Text.RegularExpressions;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Modelos;

/// <summary>
/// As regras do modelo da evolução (dono, 06/12/2026: "crie também a opção de criar modelo de evolução, para assim os médicos
/// conseguirem replicar as evoluções"), num lugar só: o motor e a prévia usam estas. Decisão em docs/decisoes/modelos-de-evolucao.md.
/// <list type="bullet">
/// <item>O modelo é texto puro (dono, 27/11/2026: nenhuma chave em tela). O que o médico completa a cada paciente é a
/// <see cref="Lacuna"/> "___"; ao assinar, a conferência avisa a que sobrou (<see cref="ConferenciaAntesDeAssinar.Lacunas"/>).</item>
/// <item>Salvar como modelo tira o nome do paciente do texto (vira lacuna): o modelo serve a outros pacientes e pode ser
/// compartilhado com a clínica (LGPD).</item>
/// <item>Ao usar, a chave antiga conhecida ({nome}, {idade}…) vira o dado do paciente; sem o dado, vira lacuna (nunca palpite e
/// nunca chave crua na evolução). Chave desconhecida é texto do autor e fica.</item>
/// </list>
/// </summary>
public static partial class ModelosDaEvolucao
{
    /// <summary>A marca do que o médico completa a cada paciente: três sublinhados.</summary>
    public const string Lacuna = "___";

    /// <summary>A recusa do nome repetido: a tela a reconhece para oferecer "Atualizar o existente".</summary>
    public const string FraseNomeRepetido = "Já existe um modelo com esse nome: troque o nome ou atualize o existente.";

    /// <summary>O mesmo nome para o médico: sem diferença de maiúscula, acento e espaços.</summary>
    public static bool MesmoNome(string? a, string? b) => Normalizar(a) == Normalizar(b);

    /// <summary>
    /// O texto da evolução pronto para virar modelo: sem chave e sem o nome do paciente (cada nome COMPLETO informado, com duas
    /// palavras ou mais, vira <see cref="Lacuna"/>, sem diferença de maiúscula e acento). Devolve quantas vezes o nome saiu.
    /// </summary>
    public static (string Texto, int NomesTirados) SemOPaciente(string? texto, IEnumerable<string?> nomes)
    {
        ArgumentNullException.ThrowIfNull(nomes);
        var saida = MarcadoresDoDocumento.SemChaves(texto ?? string.Empty);
        var tirados = 0;
        foreach (var nome in nomes.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct(StringComparer.Ordinal).OrderByDescending(n => n.Length))
        {
            var palavras = ConferenciaAntesDeAssinar.Plano(nome).Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (palavras.Length < 2) continue;
            var padrao = new Regex(@"(?<![\p{L}\p{N}])" + string.Join(@"\s+", palavras.Select(Regex.Escape)) + @"(?![\p{L}\p{N}])",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            try
            {
                var achados = padrao.Matches(ConferenciaAntesDeAssinar.Plano(saida)).Cast<Match>().OrderByDescending(m => m.Index).ToList();
                foreach (var m in achados) saida = string.Concat(saida.AsSpan(0, m.Index), Lacuna, saida.AsSpan(m.Index + m.Length));
                tirados += achados.Count;
            }
            catch (RegexMatchTimeoutException)
            {
                // Texto colado enorme ou estranho: o modelo é gravado como está; o médico confere na lista de modelos.
            }
        }

        return (saida, tirados);
    }

    /// <summary>
    /// O texto do modelo pronto para a evolução de hoje. Chave antiga conhecida (a lista de <see cref="MarcadoresDoDocumento.Todos"/>,
    /// com os sinônimos: {paciente}, {nome}, {idade}, {sexo}, {convênio}, {data}, {profissional}…) vira o valor de
    /// <paramref name="valores"/>; sem valor, vira <see cref="Lacuna"/>. Chave desconhecida fica como está.
    /// </summary>
    public static string ParaUsar(string? texto, IReadOnlyDictionary<string, string?> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        if (string.IsNullOrEmpty(texto) || !texto.Contains('{', StringComparison.Ordinal)) return texto ?? string.Empty;
        var porChave = valores.ToDictionary(kv => MarcadoresDoDocumento.Chave(kv.Key), kv => kv.Value, StringComparer.Ordinal);
        try
        {
            return Chave().Replace(texto, m =>
            {
                var chave = MarcadoresDoDocumento.Chave(m.Groups[1].Value);
                if (!MarcadoresDoDocumento.Todos.Any(t => MarcadoresDoDocumento.Chave(t.Marcador) == chave)) return m.Value;
                return porChave.TryGetValue(chave, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : Lacuna;
            });
        }
        catch (RegexMatchTimeoutException)
        {
            // Texto enorme ou estranho: sem troca nenhuma, a chave conhecida sai do texto (nunca chave crua na evolução).
            return MarcadoresDoDocumento.SemChaves(texto);
        }
    }

    /// <summary>Quantas lacunas o texto tem (a mesma regra da conferência e do F2).</summary>
    public static int QuantasLacunas(string? texto) => ConferenciaAntesDeAssinar.Lacunas(texto).Count;

    /// <summary>"1 lacuna a completar", "3 lacunas a completar"; nulo sem nenhuma.</summary>
    public static string? FraseDasLacunas(int quantas) => quantas switch
    {
        <= 0 => null,
        1 => "1 lacuna a completar",
        _ => $"{quantas} lacunas a completar",
    };

    private static string Normalizar(string? nome) =>
        string.Join(' ', ConferenciaAntesDeAssinar.Plano(nome ?? string.Empty).Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"\{([^{}\r\n]{1,40})\}", RegexOptions.None, 200)]
    private static partial Regex Chave();
}
