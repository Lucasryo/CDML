using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Consultorio.Assistente;

/// <summary>
/// O que identifica o paciente (e quem está em volta dele) e o servidor já sabe: o cadastro. O pseudonimizador troca cada um por um
/// marcador antes de o texto sair, e os padrões gerais (CPF, telefone, e-mail, CEP, número longo) pegam o que o cadastro não tem.
/// </summary>
public sealed record IdentificadoresDoPaciente(
    IReadOnlyList<string> Nomes,
    IReadOnlyList<string> Documentos,
    IReadOnlyList<string> Telefones,
    IReadOnlyList<string> Emails,
    IReadOnlyList<string> Enderecos,
    DateOnly? Nascimento)
{
    public static readonly IdentificadoresDoPaciente Nenhum = new([], [], [], [], [], null);

    /// <summary>Junta outra fonte (o nome que a tela do atendimento mostra, o do profissional).</summary>
    public IdentificadoresDoPaciente ComNomes(params string?[] nomes) =>
        this with { Nomes = [.. Nomes, .. nomes.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!)] };
}

/// <summary>
/// Minimização de dados (LGPD) do assistente da consulta, no servidor, sem rede: <see cref="Pseudonimizar"/> troca nome, CPF,
/// telefone, e-mail, endereço, data de nascimento e números de documento ou carteira por marcadores ([NOME_1], [CPF_1]…);
/// <see cref="Reidratar"/> devolve os valores à resposta, aqui dentro. O mapa dos marcadores vive só neste objeto, durante um pedido.
/// <see cref="RestaIdentificador"/> é a segunda trava: o que sai é conferido de novo, e se sobrou algo o pedido não sai.
/// Mascarar demais é o lado seguro: um sobrenome que também é palavra comum vira marcador e volta na reidratação.
/// </summary>
public sealed partial class Pseudonimizador
{
    private static readonly string[] FormasDaData = ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd"];
    /// <summary>Os meses já dobrados (minúsculas sem acento), como o texto fica depois de <see cref="Dobrar"/>.</summary>
    private static readonly string[] Meses = ["janeiro", "fevereiro", "marco", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"];

    private static readonly HashSet<string> Conectivos = new(StringComparer.Ordinal) { "da", "de", "do", "das", "dos", "e", "di", "du", "van", "von", "del", "la" };

    private readonly IdentificadoresDoPaciente _ids;
    private readonly List<string> _nomesInteiros;
    private readonly List<string> _partesDosNomes;
    private readonly List<string> _digitosConhecidos, _documentosConhecidos, _telefonesConhecidos;
    private readonly Dictionary<string, string> _marcadorPorChave = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _originalPorMarcador = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _contagem = new(StringComparer.Ordinal);

    public Pseudonimizador(IdentificadoresDoPaciente identificadores)
    {
        ArgumentNullException.ThrowIfNull(identificadores);
        _ids = identificadores;
        _nomesInteiros = identificadores.Nomes.Select(Dobrar).Select(Espacos).Where(n => n.Length >= 3).Distinct().OrderByDescending(n => n.Length).ToList();
        _partesDosNomes = _nomesInteiros.SelectMany(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(p => p.Trim('.', ',', '-'))
            .Where(p => p.Length >= 3 && !Conectivos.Contains(p) && p is not ("dra" or "sra" or "srta"))
            .Distinct().OrderByDescending(p => p.Length).ToList();
        _documentosConhecidos = Digitos(identificadores.Documentos);
        _telefonesConhecidos = Digitos(identificadores.Telefones);
        _digitosConhecidos = [.. _documentosConhecidos, .. _telefonesConhecidos];
    }

    /// <summary>Quantos marcadores este pedido criou (para a trilha: o tamanho, nunca o conteúdo).</summary>
    public int Marcadores => _originalPorMarcador.Count;

    /// <summary>O texto com cada identificador trocado por um marcador. O mesmo valor recebe sempre o mesmo marcador.</summary>
    public string Pseudonimizar(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        var dobrado = Dobrar(texto);
        var trechos = new List<(int Inicio, int Tamanho, string Tipo)>();

        void Achar(Regex padrao, string tipo, string onde)
        {
            foreach (Match m in padrao.Matches(onde)) trechos.Add((m.Index, m.Length, tipo));
        }

        foreach (var e in _ids.Enderecos.Select(Dobrar).Select(Espacos).Where(e => e.Length >= 6))
        {
            Achar(new Regex(Regex.Escape(e), RegexOptions.CultureInvariant), "ENDERECO", dobrado);
            var rua = e.Split(',')[0].Trim();
            if (rua.Length >= 8 && rua != e) Achar(new Regex(Regex.Escape(rua), RegexOptions.CultureInvariant), "ENDERECO", dobrado);
        }

        // O que o cadastro conhece vem primeiro (no empate, vence quem entrou antes): o documento e o telefone da ficha pelos dígitos,
        // com qualquer pontuação ("123 456 789 09", "9 8765 4321").
        foreach (Match m in SequenciaNumerica().Matches(dobrado))
        {
            var digitos = SoDigitos(m.Value);
            if (_telefonesConhecidos.Any(t => digitos.Contains(t, StringComparison.Ordinal))) trechos.Add((m.Index, m.Length, "TELEFONE"));
            else if (_documentosConhecidos.Any(d => digitos.Contains(d, StringComparison.Ordinal))) trechos.Add((m.Index, m.Length, digitos.Length == 11 ? "CPF" : "DOCUMENTO"));
        }

        foreach (var nome in _nomesInteiros.Concat(_partesDosNomes)) Achar(Palavra(nome), "NOME", dobrado);
        Achar(Email(), "EMAIL", dobrado);
        Achar(Cnpj(), "DOCUMENTO", dobrado);
        Achar(Telefone(), "TELEFONE", dobrado);   // antes do CPF: onze dígitos com DDD e 9 na frente são celular
        Achar(Cpf(), "CPF", dobrado);
        Achar(Rg(), "DOCUMENTO", dobrado);
        Achar(Cep(), "CEP", dobrado);
        Achar(NumeroLongo(), "DOCUMENTO", dobrado);
        foreach (var data in DatasDoNascimento()) Achar(data, "NASCIMENTO", dobrado);

        // Sobreposição: vence o que começa antes; no empate, o mais longo (o nome inteiro antes da parte, o CPF antes do número).
        var saida = new StringBuilder(texto.Length);
        var pos = 0;
        foreach (var (inicio, tamanho, tipo) in trechos.OrderBy(t => t.Inicio).ThenByDescending(t => t.Tamanho))
        {
            if (inicio < pos) continue;
            saida.Append(texto, pos, inicio - pos);
            saida.Append(Marcador(tipo, texto.Substring(inicio, tamanho), dobrado.Substring(inicio, tamanho)));
            pos = inicio + tamanho;
        }

        saida.Append(texto, pos, texto.Length - pos);
        return saida.ToString();
    }

    /// <summary>Devolve os valores aos marcadores que este pedido criou. Marcador desconhecido fica como veio.</summary>
    public string Reidratar(string? texto) =>
        string.IsNullOrEmpty(texto) ? string.Empty : MarcadorNoTexto().Replace(texto, m => _originalPorMarcador.TryGetValue(m.Value, out var o) ? o : m.Value);

    /// <summary>
    /// A segunda trava, sobre o que vai sair: um nome do cadastro (ou parte dele), um e-mail, um CPF, um telefone, um número longo ou um
    /// documento conhecido (pelos dígitos, com qualquer pontuação). Verdadeiro: o pedido NÃO sai.
    /// </summary>
    public bool RestaIdentificador(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return false;
        var semMarcadores = MarcadorNoTexto().Replace(texto, " ");
        var dobrado = Dobrar(semMarcadores);
        if (_nomesInteiros.Concat(_partesDosNomes).Any(n => Palavra(n).IsMatch(dobrado))) return true;
        if (Email().IsMatch(dobrado) || Cpf().IsMatch(dobrado) || Cnpj().IsMatch(dobrado) || Telefone().IsMatch(dobrado) || NumeroLongo().IsMatch(dobrado) || Cep().IsMatch(dobrado)
            || Rg().IsMatch(dobrado)) return true;
        if (DatasDoNascimento().Any(d => d.IsMatch(dobrado))) return true;
        var digitos = string.Concat(SequenciaNumerica().Matches(dobrado).Select(m => SoDigitos(m.Value) + "|"));
        return _digitosConhecidos.Any(d => digitos.Contains(d, StringComparison.Ordinal));
    }

    /// <summary>
    /// A data de nascimento do cadastro em cada forma que aparece num texto clínico: com barra, hífen, ponto, ISO e por extenso
    /// ("15 de março de 1980", "15/mar/1980", "1º de março de 1980"). Só ESTA data: as outras datas do texto são clínicas e ficam.
    /// </summary>
    private List<Regex> DatasDoNascimento()
    {
        if (_ids.Nascimento is not { } n) return [];
        var datas = FormasDaData.Select(f => n.ToString(f, CultureInfo.InvariantCulture)).Distinct()
            .Select(forma => new Regex("(?<!\\d)" + Regex.Escape(forma) + "(?!\\d)", RegexOptions.CultureInvariant)).ToList();
        var mes = Meses[n.Month - 1];
        var dia = n.Day == 1 ? "0?1(?:º|o)?" : "0?" + n.Day.ToString(CultureInfo.InvariantCulture);
        var ano = "(?:" + n.Year.ToString(CultureInfo.InvariantCulture) + "|" + (n.Year % 100).ToString("00", CultureInfo.InvariantCulture) + ")";
        datas.Add(new Regex($"(?<!\\d){dia}\\s*(?:de\\s+|/|-|\\.|\\s)\\s*(?:{mes}|{mes[..3]}\\.?)\\s*(?:de\\s+|/|-|\\.|\\s)\\s*{ano}(?!\\d)",
            RegexOptions.CultureInvariant));
        return datas;
    }

    private string Marcador(string tipo, string original, string dobrado)
    {
        var chave = tipo + ":" + (tipo is "NOME" or "ENDERECO" or "EMAIL" ? Espacos(dobrado) : SoDigitos(dobrado));
        if (_marcadorPorChave.TryGetValue(chave, out var existente)) return existente;
        var n = _contagem[tipo] = _contagem.GetValueOrDefault(tipo) + 1;
        var marcador = $"[{tipo}_{n}]";
        _marcadorPorChave[chave] = marcador;
        _originalPorMarcador[marcador] = original;
        return marcador;
    }

    /// <summary>Minúsculas sem acento, com o MESMO tamanho do texto (cada letra vira a sua letra base): os trechos achados valem no original.</summary>
    internal static string Dobrar(string texto)
    {
        var s = new StringBuilder(texto.Length);
        foreach (var c in texto)
        {
            if (char.IsSurrogate(c))
            {
                s.Append(c);
                continue;
            }

            var d = char.ToLowerInvariant(c).ToString().Normalize(NormalizationForm.FormD);
            s.Append(d.Length > 0 ? d[0] : c);
        }

        return s.ToString();
    }

    private static string Espacos(string texto) => EspacosRepetidos().Replace(texto.Trim(), " ");

    /// <summary>Os dígitos de cada valor do cadastro (8 ou mais; os 9 últimos, que valem com ou sem DDD e +55).</summary>
    private static List<string> Digitos(IEnumerable<string> valores) =>
        valores.Select(SoDigitos).Where(d => d.Length >= 8).Select(d => d.Length > 9 ? d[^9..] : d).Distinct().ToList();

    private static string SoDigitos(string texto) => new(texto.Where(char.IsAsciiDigit).ToArray());

    private static Regex Palavra(string termo) =>
        new("(?<![\\p{L}\\p{N}])" + Regex.Escape(termo).Replace("\\ ", "\\s+", StringComparison.Ordinal) + "(?![\\p{L}\\p{N}])", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"\[(NOME|CPF|TELEFONE|EMAIL|ENDERECO|DOCUMENTO|CEP|NASCIMENTO)_\d+\]", RegexOptions.CultureInvariant)]
    private static partial Regex MarcadorNoTexto();

    [GeneratedRegex(@"[a-z0-9._%+\-]+@[a-z0-9.\-]+\.[a-z]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    /// <summary>Com ponto, espaço ou nada entre os grupos ("123.456.789-09", "123 456 789 09", "12345678909").</summary>
    [GeneratedRegex(@"(?<!\d)\d{3}[.\s]?\d{3}[.\s]?\d{3}\s?-?\s?\d{2}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Cpf();

    /// <summary>RG com pontuação ("12.345.678-9", "1.234.567-x"): o número longo só pega os dígitos seguidos.</summary>
    [GeneratedRegex(@"(?<![\d.])\d{1,2}\.\d{3}\.\d{3}-?[\dx](?![\d\p{L}])", RegexOptions.CultureInvariant)]
    private static partial Regex Rg();

    [GeneratedRegex(@"(?<!\d)\d{2}\.?\d{3}\.?\d{3}/?\d{4}-?\d{2}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Cnpj();

    /// <summary>"01234-567" e "12.345-678".</summary>
    [GeneratedRegex(@"(?<!\d)\d{2}\.?\d{3}-\d{3}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Cep();

    /// <summary>Celular e fixo, com ou sem +55, DDD entre parênteses, espaço ou hífen: 8 ou 9 dígitos depois do DDD.</summary>
    [GeneratedRegex(@"(?<!\d)(\+?55[\s.]?)?(\(?\d{2}\)?[\s.]?)?9?\d{4}[\s.\-]?\d{4}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Telefone();

    /// <summary>Sete dígitos seguidos ou mais (RG, carteira do convênio, cartão SUS, prontuário de outro serviço).</summary>
    [GeneratedRegex(@"(?<!\d)\d{7,}(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex NumeroLongo();

    [GeneratedRegex(@"\d[\d\s.\-/()]*\d", RegexOptions.CultureInvariant)]
    private static partial Regex SequenciaNumerica();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex EspacosRepetidos();
}
