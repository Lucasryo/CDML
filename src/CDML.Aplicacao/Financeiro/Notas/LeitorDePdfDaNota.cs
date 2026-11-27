using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Dominio.Cadastros;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace CDML.Aplicacao.Financeiro.Notas;

/// <summary>
/// O que se achou no PDF da nota (DANFSe ou DANFE). Tudo pode vir nulo: o que não foi achado fica em branco para a pessoa preencher, nunca
/// um palpite. <see cref="TemTexto"/> falso = PDF escaneado (ou danificado): entra todo em branco, com o PDF anexado.
/// </summary>
public sealed record NotaDoPdf(
    bool TemTexto,
    TipoDeNota? Tipo,
    string? Chave,
    string? Numero,
    string? Serie,
    DateOnly? Emissao,
    DateOnly? Vencimento,
    decimal? ValorLiquido,
    decimal? ValorBruto,
    string? EmitenteDocumento,
    string? EmitenteNome,
    string? DestinatarioDocumento,
    string? DestinatarioNome)
{
    public static NotaDoPdf SemTexto { get; } = new(false, null, null, null, null, null, null, null, null, null, null, null, null);

    /// <summary>O valor da conta: o líquido; sem ele, o bruto.</summary>
    public decimal? Valor => ValorLiquido ?? ValorBruto;

    /// <summary>
    /// A chave da duplicidade: a de acesso; sem ela, "nfse:CNPJ:número" ou "nfe:CNPJ:número" do emitente (o mesmo formato da NFS-e
    /// ABRASF), ou nulo quando falta o número ou o CNPJ.
    /// </summary>
    public string? ChaveDeDuplicidade => Chave ?? ChaveSemAcesso(Tipo, EmitenteDocumento, Numero);

    public static string? ChaveSemAcesso(TipoDeNota? tipo, string? emitente, string? numero)
    {
        var n = LeitorDePdfDaNota.NumeroLimpo(numero);
        if (string.IsNullOrEmpty(emitente) || string.IsNullOrEmpty(n)) return null;
        return $"{(tipo == TipoDeNota.NFe ? "nfe" : "nfse")}:{emitente}:{n}";
    }
}

/// <summary>
/// Lê o texto do PDF de uma nota (rodada v86: o PDF sozinho é aceito). Só texto: nada do PDF é executado (PdfPig lê a estrutura, não roda
/// JavaScript nem ação), nenhum serviço de fora é chamado, sem OCR. Limites: <see cref="LeitorDeNotaFiscal.PdfMaximo"/> de tamanho, as
/// <see cref="PaginasLidas"/> primeiras páginas e <see cref="LetrasMaximas"/> letras. PDF malformado vira "sem texto", nunca exceção.
/// <para>
/// Os campos se acham por rótulo (o DANFSe nacional e o DANFE põem o rótulo em cima do valor, na mesma coluna, ou "Rótulo: valor") e por
/// padrão (CNPJ/CPF com dígito conferido, data dd/mm/aaaa, dinheiro 1.234,56). A chave de acesso manda: dela saem o CNPJ do emitente e o
/// número (NF-e: posições 7–20 e 26–34; NFS-e nacional, 50 dígitos: 11–24 e 25–37), e o que diz o rótulo só vale quando não há chave.
/// </para>
/// </summary>
public static class LeitorDePdfDaNota
{
    public const int PaginasLidas = 4;
    public const int LetrasMaximas = 200_000;

    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(1);
    private static readonly Regex Data = new(@"\b(\d{2})/(\d{2})/(\d{4})\b", RegexOptions.CultureInvariant, Limite);
    private static readonly Regex Dinheiro = new(@"(?<![\d,.])(\d{1,3}(?:\.\d{3})*|\d+),(\d{2})(?![\d,])", RegexOptions.CultureInvariant, Limite);
    private static readonly Regex Cnpj = new(@"(?<!\d)\d{2}\.\d{3}\.\d{3}/\d{4}-\d{2}(?!\d)", RegexOptions.CultureInvariant, Limite);
    private static readonly Regex Cpf = new(@"(?<!\d)\d{3}\.\d{3}\.\d{3}-\d{2}(?!\d)", RegexOptions.CultureInvariant, Limite);
    private static readonly Regex Algarismos = new(@"\d[\d.]*", RegexOptions.CultureInvariant, Limite);

    /// <summary>Uma célula: palavras vizinhas na mesma linha (o texto de uma caixa do DANFSe/DANFE), com as bordas.</summary>
    private sealed record Celula(string Texto, string Normal, double Esquerda, double Direita);

    private sealed record Linha(IReadOnlyList<Celula> Celulas)
    {
        public string Texto => string.Join("  ", Celulas.Select(c => c.Texto));
    }

    /// <summary>Lê o PDF. Nunca lança por causa do conteúdo: PDF danificado, cifrado ou sem texto vira <see cref="NotaDoPdf.SemTexto"/>.</summary>
    public static NotaDoPdf Ler(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (pdf.Length == 0 || pdf.Length > LeitorDeNotaFiscal.PdfMaximo) return NotaDoPdf.SemTexto;
        try
        {
            var linhas = ExtrairLinhas(pdf);
            return linhas.Count == 0 ? NotaDoPdf.SemTexto : Interpretar(linhas);
        }
#pragma warning disable CA1031 // PDF de fora: qualquer defeito da estrutura vira "sem texto", o lote segue.
        catch (Exception)
#pragma warning restore CA1031
        {
            return NotaDoPdf.SemTexto;
        }
    }

    /// <summary>O arquivo começa como PDF ("%PDF-" no primeiro KB)? O que não é PDF não entra como nota.</summary>
    public static bool PareceUmPdf(byte[] conteudo)
    {
        ArgumentNullException.ThrowIfNull(conteudo);
        var inicio = Encoding.ASCII.GetString(conteudo, 0, Math.Min(conteudo.Length, 1024));
        return inicio.Contains("%PDF-", StringComparison.Ordinal);
    }

    /// <summary>O número só com algarismos e sem os zeros da frente ("000.001.234" → "1234").</summary>
    public static string NumeroLimpo(string? numero)
    {
        var d = new string((numero ?? string.Empty).Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        return d.Length > 20 ? d[..20] : d;
    }

    // ───────────── O texto, em linhas e células ─────────────

    private static List<Linha> ExtrairLinhas(byte[] pdf)
    {
        var linhas = new List<Linha>();
        var letras = 0;
        using var documento = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true });
        for (var p = 1; p <= Math.Min(documento.NumberOfPages, PaginasLidas); p++)
        {
            var pagina = documento.GetPage(p);
            letras += pagina.Letters.Count;
            if (letras > LetrasMaximas) break;
            var palavras = pagina.GetWords().Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();

            // Linhas pela base (de cima para baixo), com tolerância de meia altura.
            foreach (var grupo in AgruparPorLinha(palavras))
            {
                linhas.Add(new Linha(Celulas(grupo)));
            }
        }

        return linhas;
    }

    private static IEnumerable<List<Word>> AgruparPorLinha(List<Word> palavras)
    {
        var ordenadas = palavras.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left).ToList();
        var atual = new List<Word>();
        double? base_ = null;
        foreach (var w in ordenadas)
        {
            var tolerancia = Math.Max(2, w.BoundingBox.Height / 2);
            if (base_ is { } b && Math.Abs(b - w.BoundingBox.Bottom) > tolerancia)
            {
                yield return atual;
                atual = [];
            }

            base_ ??= w.BoundingBox.Bottom;
            if (atual.Count == 0) base_ = w.BoundingBox.Bottom;
            atual.Add(w);
        }

        if (atual.Count > 0) yield return atual;
    }

    /// <summary>Junta as palavras próximas: um espaço maior que a altura da letra separa uma célula da outra.</summary>
    private static List<Celula> Celulas(List<Word> linha)
    {
        var celulas = new List<Celula>();
        var palavras = linha.OrderBy(w => w.BoundingBox.Left).ToList();
        var texto = new StringBuilder();
        double esquerda = 0, direita = 0;
        foreach (var w in palavras)
        {
            var altura = Math.Max(4, w.BoundingBox.Height);
            if (texto.Length > 0 && w.BoundingBox.Left - direita > altura * 1.2)
            {
                celulas.Add(NovaCelula(texto.ToString(), esquerda, direita));
                texto.Clear();
            }

            if (texto.Length == 0) esquerda = w.BoundingBox.Left;
            else texto.Append(' ');
            texto.Append(w.Text);
            direita = w.BoundingBox.Right;
        }

        if (texto.Length > 0) celulas.Add(NovaCelula(texto.ToString(), esquerda, direita));
        return celulas;
    }

    private static Celula NovaCelula(string texto, double esquerda, double direita) => new(texto.Trim(), Normalizar(texto), esquerda, direita);

    /// <summary>Maiúsculas e sem acento, para achar o rótulo ("Emissão" = "EMISSAO").</summary>
    private static string Normalizar(string s)
    {
        var decomposto = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToUpperInvariant(c));
        }

        return sb.ToString();
    }

    // ───────────── Os campos ─────────────

    private static NotaDoPdf Interpretar(List<Linha> linhas)
    {
        var tudo = Normalizar(string.Join('\n', linhas.Select(l => l.Texto)));
        var chave = AcharChave(linhas);
        TipoDeNota? tipo = chave?.Length switch
        {
            50 => TipoDeNota.NFSe,
            44 => TipoDeNota.NFe,
            _ => tudo.Contains("DANFSE", StringComparison.Ordinal) || tudo.Contains("NFS-E", StringComparison.Ordinal) || tudo.Contains("NOTA FISCAL DE SERVICO", StringComparison.Ordinal)
                ? TipoDeNota.NFSe
                : tudo.Contains("DANFE", StringComparison.Ordinal) ? TipoDeNota.NFe : null,
        };

        // Seções: o emitente/prestador e o tomador/destinatário (a linha do título de cada uma).
        var inicioDoTomador = linhas.FindIndex(l => l.Celulas.Any(c => c.Normal.Contains("TOMADOR", StringComparison.Ordinal) || c.Normal.Contains("DESTINATARIO", StringComparison.Ordinal)));
        var inicioDoEmitente = linhas.FindIndex(l => l.Celulas.Any(c => c.Normal.Contains("PRESTADOR", StringComparison.Ordinal) || c.Normal.Contains("EMITENTE", StringComparison.Ordinal)));
        if (inicioDoEmitente < 0) inicioDoEmitente = 0;
        var fimDoEmitente = inicioDoTomador > inicioDoEmitente ? inicioDoTomador : linhas.Count;
        var fimDoTomador = inicioDoTomador >= 0 && inicioDoEmitente > inicioDoTomador ? inicioDoEmitente : linhas.Count;

        // CNPJ/CPF: da chave quando houver; senão, o primeiro válido de cada seção.
        var (docDaChave, numeroDaChave, serieDaChave) = DaChave(chave);
        var emitenteDoc = docDaChave ?? PrimeiroDocumento(linhas, inicioDoEmitente, fimDoEmitente, null);
        string? tomadorDoc = null;
        if (inicioDoTomador >= 0) tomadorDoc = PrimeiroDocumento(linhas, inicioDoTomador, fimDoTomador, emitenteDoc);
        if (inicioDoTomador < 0 && emitenteDoc is not null) tomadorDoc = PrimeiroDocumento(linhas, 0, linhas.Count, emitenteDoc);

        var emitenteNome = Nome(linhas, inicioDoEmitente, fimDoEmitente) ?? NomeDebaixoDoTitulo(linhas, inicioDoEmitente);
        var tomadorNome = inicioDoTomador >= 0 ? Nome(linhas, inicioDoTomador, fimDoTomador) : null;

        var numero = numeroDaChave ?? NumeroDoRotulo(linhas);
        var serie = serieDaChave ?? ValorAbaixoOuAoLado(linhas, 0, linhas.Count, r => r.StartsWith("SERIE", StringComparison.Ordinal), s => Algarismos.Match(s) is { Success: true } m ? NumeroLimpo(m.Value) is { Length: > 0 } n ? n : "0" : null);
        var emissao = ValorAbaixoOuAoLado(linhas, 0, linhas.Count, r => r.Contains("EMISSAO", StringComparison.Ordinal), LerData);
        var vencimento = ValorAbaixoOuAoLado(linhas, 0, linhas.Count, r => r.Contains("VENC", StringComparison.Ordinal), LerData);
        var liquido = ValorAbaixoOuAoLado(linhas, 0, linhas.Count, r => r.Contains("VALOR LIQUIDO", StringComparison.Ordinal), LerDinheiro);
        decimal? bruto = null;
        foreach (var rotulo in new[] { "VALOR TOTAL DA NOTA", "VALOR TOTAL DA NFS", "VALOR DO SERVICO", "VALOR DOS SERVICOS", "VALOR BRUTO", "VALOR TOTAL" })
        {
            bruto = ValorAbaixoOuAoLado(linhas, 0, linhas.Count, r => r.StartsWith(rotulo, StringComparison.Ordinal), LerDinheiro);
            if (bruto is not null) break;
        }

        return new NotaDoPdf(true, tipo, chave, numero, serie, emissao, vencimento, liquido is > 0 ? liquido : null, bruto is > 0 ? bruto : null,
            emitenteDoc, emitenteNome, tomadorDoc, tomadorNome);
    }

    /// <summary>A chave de acesso: 44 (NF-e, com o dígito conferido) ou 50 (NFS-e nacional) algarismos seguidos, em grupos ou não.</summary>
    private static string? AcharChave(List<Linha> linhas)
    {
        foreach (var linha in linhas)
        {
            foreach (var celula in linha.Celulas)
            {
                // Os grupos de algarismos seguidos na célula ("3526 1112 3456 ..." ou um bloco só).
                var digitos = new StringBuilder();
                foreach (var parte in celula.Texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var limpa = parte.Replace(".", string.Empty, StringComparison.Ordinal);
                    if (limpa.Length > 0 && limpa.All(char.IsAsciiDigit))
                    {
                        digitos.Append(limpa);
                        continue;
                    }

                    if (Chave(digitos.ToString()) is { } achada) return achada;
                    digitos.Clear();
                }

                if (Chave(digitos.ToString()) is { } fim) return fim;
            }
        }

        return null;

        static string? Chave(string d) => d.Length switch
        {
            44 when DigitoDaNFeConfere(d) => d,
            50 when DocumentoDaChaveNacional(d) is not null => d,
            _ => null,
        };
    }

    /// <summary>O dígito verificador da chave da NF-e (módulo 11, pesos 2 a 9 da direita para a esquerda).</summary>
    private static bool DigitoDaNFeConfere(string chave)
    {
        var soma = 0;
        var peso = 2;
        for (var i = 42; i >= 0; i--)
        {
            soma += (chave[i] - '0') * peso;
            peso = peso == 9 ? 2 : peso + 1;
        }

        var resto = soma % 11;
        var dv = resto < 2 ? 0 : 11 - resto;
        return chave[43] - '0' == dv;
    }

    /// <summary>NFS-e nacional: município (7), ambiente (1), tipo de inscrição (1: CPF, 2: CNPJ), inscrição (14), número (13), AAMM, código, DV.</summary>
    private static string? DocumentoDaChaveNacional(string chave)
    {
        var inscricao = chave.Substring(9, 14);
        return chave[8] switch
        {
            '2' when DocumentoFiscal.CnpjValido(inscricao) => inscricao,
            '1' when DocumentoFiscal.CpfValido(inscricao[3..]) => inscricao[3..],
            _ => null,
        };
    }

    private static (string? Documento, string? Numero, string? Serie) DaChave(string? chave) => chave?.Length switch
    {
        44 when DocumentoFiscal.CnpjValido(chave.Substring(6, 14)) => (chave.Substring(6, 14), NumeroLimpo(chave.Substring(25, 9)), NumeroLimpo(chave.Substring(22, 3)) is { Length: > 0 } s ? s : "0"),
        50 => (DocumentoDaChaveNacional(chave), NumeroLimpo(chave.Substring(23, 13)), null),
        _ => (null, null, null),
    };

    /// <summary>O primeiro CNPJ (ou CPF) com dígito conferido entre as linhas [de, ate), diferente de <paramref name="exceto"/>.</summary>
    private static string? PrimeiroDocumento(List<Linha> linhas, int de, int ate, string? exceto)
    {
        for (var i = Math.Max(0, de); i < Math.Min(ate, linhas.Count); i++)
        {
            foreach (var celula in linhas[i].Celulas)
            {
                foreach (Match m in Cnpj.Matches(celula.Texto))
                {
                    var d = DocumentoFiscal.Limpar(m.Value);
                    if (DocumentoFiscal.CnpjValido(d) && d != exceto) return d;
                }

                foreach (Match m in Cpf.Matches(celula.Texto))
                {
                    var d = DocumentoFiscal.Limpar(m.Value);
                    if (DocumentoFiscal.CpfValido(d) && d != exceto) return d;
                }
            }
        }

        return null;
    }

    /// <summary>O nome da seção: o valor do rótulo "Nome / Nome Empresarial", "Nome / Razão Social" ou "Razão Social".</summary>
    private static string? Nome(List<Linha> linhas, int de, int ate) =>
        ValorAbaixoOuAoLado(linhas, de, ate, r => r.StartsWith("NOME", StringComparison.Ordinal) || r.StartsWith("RAZAO SOCIAL", StringComparison.Ordinal),
            s => s.Length >= 2 && s.Any(char.IsLetter) && !Cnpj.IsMatch(s) && !Cpf.IsMatch(s) ? (s.Length > 200 ? s[..200] : s) : null);

    /// <summary>
    /// O DANFE não rotula o nome do emitente: ele é a primeira célula com letras logo abaixo de "IDENTIFICAÇÃO DO EMITENTE".
    /// </summary>
    private static string? NomeDebaixoDoTitulo(List<Linha> linhas, int titulo)
    {
        if (titulo < 0 || titulo + 1 >= linhas.Count || !linhas[titulo].Celulas.Any(c => c.Normal.Contains("IDENTIFICACAO DO EMITENTE", StringComparison.Ordinal))) return null;
        return linhas[titulo + 1].Celulas.Select(c => c.Texto).FirstOrDefault(t => t.Length >= 2 && t.Any(char.IsLetter) && !PareceRotulo(Normalizar(t)) && !t.Contains(':', StringComparison.Ordinal));
    }

    private static string? NumeroDoRotulo(List<Linha> linhas) =>
        ValorAbaixoOuAoLado(linhas, 0, linhas.Count,
            r => r.StartsWith("NUMERO DA NF", StringComparison.Ordinal) || r.StartsWith("Nº", StringComparison.Ordinal) || r.StartsWith("N°", StringComparison.Ordinal)
                || r.StartsWith("NO.", StringComparison.Ordinal) || r == "NUMERO" || r.StartsWith("NUMERO:", StringComparison.Ordinal),
            s => Algarismos.Match(s) is { Success: true } m && NumeroLimpo(m.Value) is { Length: > 0 } n ? n : null);

    /// <summary>
    /// O valor de um rótulo nas linhas [de, ate): primeiro o que vem depois do rótulo na mesma célula ("Emissão: 20/11/2026"), depois a
    /// célula da linha de baixo (até duas) que começa na mesma coluna do rótulo. <paramref name="ler"/> diz se o texto serve (nulo = não).
    /// </summary>
    private static T? ValorAbaixoOuAoLado<T>(List<Linha> linhas, int de, int ate, Func<string, bool> eORotulo, Func<string, T?> ler)
    {
        for (var i = Math.Max(0, de); i < Math.Min(ate, linhas.Count); i++)
        {
            var celulas = linhas[i].Celulas;
            for (var c = 0; c < celulas.Count; c++)
            {
                var celula = celulas[c];
                var posicao = PosicaoDoRotulo(celula.Normal, eORotulo);
                if (posicao < 0) continue;

                // Ao lado: o resto da célula depois do rótulo (e dos dois-pontos), ou a célula seguinte da mesma linha.
                var resto = DepoisDoRotulo(celula.Texto, celula.Normal, posicao);
                if (resto.Length > 0 && ler(resto) is { } aoLado) return aoLado;
                if (resto.Length == 0 && celula.Texto.TrimEnd().EndsWith(':') && c + 1 < celulas.Count && ler(celulas[c + 1].Texto) is { } seguinte) return seguinte;

                // Embaixo: a célula que começa perto da coluna do rótulo, nas duas linhas de baixo.
                for (var j = i + 1; j <= Math.Min(i + 2, Math.Min(ate, linhas.Count) - 1); j++)
                {
                    var abaixo = linhas[j].Celulas
                        .Where(x => x.Esquerda >= celula.Esquerda - 12 && x.Esquerda <= Math.Max(celula.Direita, celula.Esquerda + 40))
                        .OrderBy(x => Math.Abs(x.Esquerda - celula.Esquerda)).FirstOrDefault();
                    if (abaixo is not null && !PareceRotulo(abaixo.Normal) && ler(abaixo.Texto) is { } valor) return valor;
                }
            }
        }

        return default;
    }

    /// <summary>Onde o rótulo começa na célula (no início ou depois de um separador); -1 se não há.</summary>
    private static int PosicaoDoRotulo(string normal, Func<string, bool> eORotulo)
    {
        if (eORotulo(normal)) return 0;
        for (var i = 1; i < normal.Length; i++)
        {
            if ((normal[i - 1] == ' ' || normal[i - 1] == '|') && eORotulo(normal[i..])) return i;
        }

        return -1;
    }

    /// <summary>O texto depois do rótulo: depois dos dois-pontos, ou depois das palavras em maiúsculas/rótulo; vazio se não há valor.</summary>
    private static string DepoisDoRotulo(string texto, string normal, int posicao)
    {
        // O texto original só serve quando tem o mesmo tamanho do normalizado (acento decomposto muda as posições).
        var fonte = texto.Length == normal.Length ? texto : normal;
        var doisPontos = normal.IndexOf(':', posicao);
        if (doisPontos >= 0) return doisPontos + 1 < fonte.Length ? fonte[(doisPontos + 1)..].Trim() : string.Empty;

        // Sem dois-pontos: o valor mesmo é o que tem algarismo depois do rótulo ("Nº 000.001.234", "VALOR TOTAL DA NOTA 1.234,56").
        var depois = fonte[posicao..];
        var primeiroAlgarismo = depois.AsSpan().IndexOfAnyInRange('0', '9');
        return primeiroAlgarismo > 0 ? depois[primeiroAlgarismo..].Trim() : string.Empty;
    }

    /// <summary>Uma célula que é outro rótulo (não um valor): termina com dois-pontos ou é só um título conhecido.</summary>
    private static bool PareceRotulo(string normal) =>
        normal.EndsWith(':') || normal.StartsWith("NOME", StringComparison.Ordinal) || normal.StartsWith("CNPJ", StringComparison.Ordinal)
        || normal.StartsWith("DATA", StringComparison.Ordinal) || normal.StartsWith("VALOR", StringComparison.Ordinal) || normal.StartsWith("ENDERECO", StringComparison.Ordinal)
        || normal.StartsWith("MUNICIPIO", StringComparison.Ordinal) || normal.StartsWith("INSCRICAO", StringComparison.Ordinal) || normal.StartsWith("TELEFONE", StringComparison.Ordinal);

    private static DateOnly? LerData(string s)
    {
        var m = Data.Match(s);
        return m.Success && DateOnly.TryParseExact(m.Value, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 2000 and <= 2100
            ? d
            : null;
    }

    private static decimal? LerDinheiro(string s)
    {
        var m = Dinheiro.Match(s);
        if (!m.Success) return null;
        var inteiro = m.Groups[1].Value.Replace(".", string.Empty, StringComparison.Ordinal);
        return decimal.TryParse($"{inteiro}.{m.Groups[2].Value}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v < 100_000_000m ? v : null;
    }
}
