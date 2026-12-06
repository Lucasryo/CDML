using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CDML.Aplicacao.Consultorio.Escrita;

/// <summary>O que está sendo conferido: muda quais regras valem (a conclusão é do laudo; os dias, do atestado).</summary>
public enum TipoDoTextoConferido
{
    Evolucao = 1,
    Laudo = 2,
    Atestado = 3,
    OutroDocumento = 4,
}

/// <summary>As regras da conferência. O nome vai para a trilha (sem o trecho: a trilha não leva conteúdo clínico).</summary>
public enum RegraDaConferencia
{
    LadoContraditorio = 1,
    DoisLadosSemEscolha = 2,
    MedidaSemUnidade = 3,
    MedidaImprovavel = 4,
    DataNoFuturo = 5,
    AnoErrado = 6,
    ModeloSemPreencher = 7,
    NomeDeOutroPaciente = 8,
    LaudoSemConclusao = 9,
    AtestadoSemDias = 10,
}

/// <summary>
/// O texto a conferir. <paramref name="Titulo"/>: o título do documento ou o nome do modelo. <paramref name="TextoDoModelo"/>: o
/// modelo de onde o texto partiu (diz se o laudo tem a seção de conclusão). <paramref name="VeioDeCopiaOuModelo"/>: só então a
/// regra do nome de outro paciente roda. <paramref name="Dias"/>: os dias do atestado, quando o formulário tem o campo.
/// </summary>
public sealed record TextoAConferir(TipoDoTextoConferido Tipo, string? Texto, string Paciente, DateOnly Hoje, string? Titulo = null, string? TextoDoModelo = null,
    bool VeioDeCopiaOuModelo = false, int? Dias = null, string? Profissional = null);

/// <summary>
/// Um aviso: a regra, a frase curta, o trecho e onde ele está no texto (<paramref name="Inicio"/> negativo: não está no texto,
/// é do título ou é uma falta). Nunca diz o que fazer com o paciente: só aponta o que parece erro de escrita.
/// </summary>
public sealed record AvisoDaConferencia(RegraDaConferencia Regra, string Frase, string Trecho, int Inicio, int Tamanho)
{
    /// <summary>O que identifica o aviso dispensado ("Está certo"): a regra e o trecho. Texto mudou, aviso novo.</summary>
    public string Chave => $"{(int)Regra}:{Trecho}";
}

/// <summary>
/// "Conferir antes de assinar" (v111): a conferência do PRÓPRIO texto, por regras fixas, sem modelo de IA e sem serviço de fora.
/// Só avisa: nunca bloqueia e nunca sugere conduta, diagnóstico ou dose. Todas as regras moram aqui, cada uma num método público
/// com teste de tabela (casos que avisam e casos que não avisam).
/// </summary>
public static partial class ConferenciaAntesDeAssinar
{
    public const int MaximoDeAvisos = 12;

    /// <summary>Todas as regras, na ordem do texto. No máximo <see cref="MaximoDeAvisos"/>: mais que isso ninguém lê.</summary>
    public static IReadOnlyList<AvisoDaConferencia> Conferir(TextoAConferir t)
    {
        ArgumentNullException.ThrowIfNull(t);
        // Cada regra tem prazo de 200 ms (texto colado enorme ou estranho): estourou, a conferência não avisa nada e a pessoa segue.
        try { return Todas(t); }
        catch (RegexMatchTimeoutException) { return []; }
    }

    private static List<AvisoDaConferencia> Todas(TextoAConferir t)
    {
        var texto = t.Texto ?? string.Empty;
        var avisos = new List<AvisoDaConferencia>();
        avisos.AddRange(Lado(t.Titulo, texto, t.Tipo));
        avisos.AddRange(Medidas(texto));
        avisos.AddRange(Datas(texto, t.Hoje));
        avisos.AddRange(ModeloSemPreencher(texto));
        if (t.VeioDeCopiaOuModelo) avisos.AddRange(OutroPaciente(texto, t.Paciente, t.Profissional));
        if (t.Tipo == TipoDoTextoConferido.Laudo) avisos.AddRange(Conclusao(texto, t.TextoDoModelo));
        if (t.Tipo == TipoDoTextoConferido.Atestado) avisos.AddRange(DiasDoAtestado(texto, t.Dias));
        return avisos.GroupBy(a => a.Chave).Select(g => g.First())
            .OrderBy(a => a.Inicio < 0 ? int.MaxValue : a.Inicio).Take(MaximoDeAvisos).ToList();
    }

    /// <summary>O rótulo curto da regra (a trilha e o selo do aviso).</summary>
    public static string Rotulo(RegraDaConferencia r) => r switch
    {
        RegraDaConferencia.LadoContraditorio => "lado",
        RegraDaConferencia.DoisLadosSemEscolha => "dois lados",
        RegraDaConferencia.MedidaSemUnidade => "medida sem unidade",
        RegraDaConferencia.MedidaImprovavel => "medida improvável",
        RegraDaConferencia.DataNoFuturo => "data no futuro",
        RegraDaConferencia.AnoErrado => "ano da data",
        RegraDaConferencia.ModeloSemPreencher => "modelo sem preencher",
        RegraDaConferencia.NomeDeOutroPaciente => "nome de outro paciente",
        RegraDaConferencia.LaudoSemConclusao => "laudo sem conclusão",
        _ => "atestado sem dias",
    };

    // ─────────────────────────── 1. Lado ───────────────────────────

    /// <summary>
    /// O título (ou o modelo) diz um lado e o texto fala mais do outro; ou, no laudo, os dois lados ficaram juntos sem escolha
    /// ("direito/esquerdo", como vem no modelo). "Bilateral" e "ambos" no título desligam a regra.
    /// </summary>
    public static IReadOnlyList<AvisoDaConferencia> Lado(string? titulo, string? texto, TipoDoTextoConferido tipo)
    {
        var avisos = new List<AvisoDaConferencia>();
        var corpo = texto ?? string.Empty;
        var plano = Plano(corpo);
        if (tipo == TipoDoTextoConferido.Laudo)
        {
            foreach (Match m in DoisLados().Matches(plano))
            {
                avisos.Add(new(RegraDaConferencia.DoisLadosSemEscolha, "Os dois lados ficaram juntos: confira qual é.", corpo.Substring(m.Index, m.Length), m.Index, m.Length));
            }
        }

        var planoDoTitulo = Plano(titulo ?? string.Empty);
        if (Bilateral().IsMatch(planoDoTitulo)) return avisos;
        var direitoNoTitulo = Direito().IsMatch(planoDoTitulo);
        var esquerdoNoTitulo = Esquerdo().IsMatch(planoDoTitulo);
        if (direitoNoTitulo == esquerdoNoTitulo) return avisos;
        var doTitulo = (direitoNoTitulo ? Direito() : Esquerdo()).Count(plano);
        var contrarios = (direitoNoTitulo ? Esquerdo() : Direito()).Matches(plano);
        if (contrarios.Count > doTitulo)
        {
            var m = contrarios[0];
            var (ini, tam) = Frase(corpo, m.Index, m.Length);
            avisos.Add(new(RegraDaConferencia.LadoContraditorio,
                $"O título diz {(direitoNoTitulo ? "direito" : "esquerdo")} e o texto fala em {(direitoNoTitulo ? "esquerdo" : "direito")}.", corpo.Substring(ini, tam), ini, tam));
        }

        return avisos;
    }

    [GeneratedRegex(@"\bdireit[oa]s?\b", RegexOptions.None, 200)]
    private static partial Regex Direito();

    [GeneratedRegex(@"\besquerd[oa]s?\b", RegexOptions.None, 200)]
    private static partial Regex Esquerdo();

    [GeneratedRegex(@"\b(bilatera(l|is)|ambos|ambas|comparativ[oa])\b", RegexOptions.None, 200)]
    private static partial Regex Bilateral();

    [GeneratedRegex(@"\b(direit[oa]\s*(/|\\|\bou\b)\s*esquerd[oa]|esquerd[oa]\s*(/|\\|\bou\b)\s*direit[oa])\b|\(\s*d\s*/\s*e\s*\)", RegexOptions.None, 200)]
    private static partial Regex DoisLados();

    // ─────────────────────────── 2. Medidas ───────────────────────────

    /// <summary>
    /// Medida sem unidade (depois de "mede", "medindo", "diâmetro de"… ou no formato "1,2 x 0,8") e medida improvável num achado
    /// pequeno (nódulo, cisto, pólipo, cálculo de 30 cm ou mais, ou de 300 mm ou mais: troca de mm por cm).
    /// </summary>
    public static IReadOnlyList<AvisoDaConferencia> Medidas(string? texto)
    {
        var corpo = texto ?? string.Empty;
        // O painel Medidas escreve "4,2 × 1,8 × 1,5 cm" com o sinal de vezes: vale como o "x" digitado (mesmo tamanho, a posição não muda).
        var plano = Plano(corpo).Replace('×', 'x');
        var avisos = new List<AvisoDaConferencia>();
        foreach (Match m in MedidaSolta().Matches(plano))
        {
            var n = m.Groups["n"];
            avisos.Add(new(RegraDaConferencia.MedidaSemUnidade, "Medida sem unidade (mm, cm).", corpo.Substring(m.Index, n.Index + n.Length - m.Index), n.Index, n.Length));
        }

        foreach (Match m in Dimensoes().Matches(plano))
        {
            if (avisos.Any(a => a.Inicio >= m.Index && a.Inicio < m.Index + m.Length)) continue;
            if (PareceOutraCoisa(plano, m)) continue;
            avisos.Add(new(RegraDaConferencia.MedidaSemUnidade, "Medida sem unidade (mm, cm).", corpo.Substring(m.Index, m.Length), m.Index, m.Length));
        }

        foreach (Match m in MedidaComUnidade().Matches(plano))
        {
            if (!decimal.TryParse(m.Groups["v"].Value.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var valor)) continue;
            var limite = m.Groups["u"].Value == "cm" ? 30m : 300m;
            if (valor < limite) continue;
            var (ini, tam) = Frase(corpo, m.Index, m.Length);
            if (!AchadoPequeno().IsMatch(plano.AsSpan(ini, tam))) continue;
            if (Distancia().IsMatch(plano[..m.Index])) continue;
            avisos.Add(new(RegraDaConferencia.MedidaImprovavel, $"Medida grande demais para o achado: confira a unidade ({m.Groups["u"].Value}).",
                corpo.Substring(m.Index, m.Length), m.Index, m.Length));
        }

        return avisos;
    }

    private const string Unidade = @"(?:mm|cm|m|ml|l|cc|g|kg|mg|mcg|ui|mmhg|bpm|%|°|graus?|ms|hz|db|dias?|semanas?|mes(?:es)?|anos?|vezes|x\s*(?:ao|por))";

    [GeneratedRegex(@"\b(?:med(?:e|em|indo|ia|iu)|medidas?\s+de|diametros?\s+de|tamanho\s+de|espessura\s+de|volume\s+de)\s+(?:cerca\s+de\s+|aproximadamente\s+|ate\s+)?(?<n>\d+(?:,\d+)?)(?!\s*" + Unidade + @"\b|\s*%|\s*°|,?\d|\s*x\s*\d|\s*/)", RegexOptions.None, 200)]
    private static partial Regex MedidaSolta();

    [GeneratedRegex(@"(?<![\d,/])\d+(?:,\d+)?\s*x\s*\d+(?:,\d+)?(?:\s*x\s*\d+(?:,\d+)?)?(?!\s*" + Unidade + @"\b|\s*%|,?\d|\s*x\s*\d|\s*/)", RegexOptions.None, 200)]
    private static partial Regex Dimensoes();

    /// <summary>"120 x 80" é pressão e "2 x 1" numa linha de pressão ou de posologia não é tamanho: a regra das dimensões não vale.</summary>
    private static bool PareceOutraCoisa(string plano, Match m)
    {
        var (ini, tam) = Frase(plano, m.Index, m.Length);
        if (NaoETamanho().IsMatch(plano.AsSpan(ini, tam))) return true;
        var numeros = m.Value.Split('x', StringSplitOptions.TrimEntries);
        return numeros.Length == 2 && int.TryParse(numeros[0], NumberStyles.None, CultureInfo.InvariantCulture, out var a)
            && int.TryParse(numeros[1], NumberStyles.None, CultureInfo.InvariantCulture, out var b) && a >= 70 && b >= 30;
    }

    [GeneratedRegex(@"\b(pa|pressao|tensao|comprimidos?|capsulas?|gotas|ao\s+dia|series?|repeticoes)\b", RegexOptions.None, 200)]
    private static partial Regex NaoETamanho();

    [GeneratedRegex(@"\b(a|ha|distando|distante|dista)\s+(cerca\s+de\s+)?$", RegexOptions.None, 200)]
    private static partial Regex Distancia();

    [GeneratedRegex(@"(?<![\d,])(?<v>\d+(?:,\d+)?)\s*(?<u>cm|mm)\b", RegexOptions.None, 200)]
    private static partial Regex MedidaComUnidade();

    [GeneratedRegex(@"\b(micro)?(nodulos?|cistos?|polipos?|calculos?|microcalcificac\w+|linfonodos?|nodulac\w+)\b", RegexOptions.None, 200)]
    private static partial Regex AchadoPequeno();

    // ─────────────────────────── 3. Datas ───────────────────────────

    /// <summary>
    /// Data no futuro (fora de frase de retorno, agendamento, validade ou prazo), ano que não existe para a clínica (antes de
    /// 1900 ou mais de um ano à frente) e dia que não existe (31/02).
    /// </summary>
    public static IReadOnlyList<AvisoDaConferencia> Datas(string? texto, DateOnly hoje)
    {
        var corpo = texto ?? string.Empty;
        var plano = Plano(corpo);
        var avisos = new List<AvisoDaConferencia>();
        foreach (Match m in DataEscrita().Matches(corpo))
        {
            var dia = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            var mes = int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture);
            var ano = int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture);
            if (m.Groups["a"].Length == 2) ano += 2000 + ano > hoje.Year + 1 ? 1900 : 2000;
            if (ano < 1900 || ano > hoje.Year + 1)
            {
                avisos.Add(new(RegraDaConferencia.AnoErrado, "O ano desta data parece errado.", m.Value, m.Index, m.Length));
                continue;
            }

            if (mes is < 1 or > 12 || dia < 1 || dia > DateTime.DaysInMonth(ano, mes))
            {
                avisos.Add(new(RegraDaConferencia.AnoErrado, "Esta data não existe no calendário.", m.Value, m.Index, m.Length));
                continue;
            }

            if (new DateOnly(ano, mes, dia) <= hoje) continue;
            var (ini, tam) = Frase(corpo, m.Index, m.Length);
            if (DeFuturo().IsMatch(plano.AsSpan(ini, tam))) continue;
            avisos.Add(new(RegraDaConferencia.DataNoFuturo, "Esta data ainda não chegou.", m.Value, m.Index, m.Length));
        }

        return avisos;
    }

    [GeneratedRegex(@"(?<![\d/])(?<d>\d{1,2})/(?<m>\d{1,2})/(?<a>\d{4}|\d{2})(?![\d/])", RegexOptions.None, 200)]
    private static partial Regex DataEscrita();

    [GeneratedRegex(@"\b(retorn\w*|reavalia\w*|agend\w*|marcad\w*|proxim\w*|validade|valid[oa]|ate|prazo|previs\w*|programad\w*|venc\w*|a\s+partir\s+de|sera|serao)\b", RegexOptions.None, 200)]
    private static partial Regex DeFuturo();

    // ─────────────────────────── 4. Modelo sem preencher ───────────────────────────

    /// <summary>O que o modelo deixa para completar e ficou: "____", "xx", "[ ]" e "a descrever" (no fim da frase). Um aviso por linha.</summary>
    public static IReadOnlyList<AvisoDaConferencia> ModeloSemPreencher(string? texto)
    {
        var corpo = texto ?? string.Empty;
        var avisos = new List<AvisoDaConferencia>();
        var linhasVistas = new HashSet<int>();
        foreach (var (inicio, tamanho) in Lacunas(corpo))
        {
            var (ini, tam) = Linha(corpo, inicio);
            if (!linhasVistas.Add(ini)) continue;
            avisos.Add(new(RegraDaConferencia.ModeloSemPreencher, "Ficou um campo do modelo sem preencher.", corpo.Substring(ini, tam).Trim(), inicio, tamanho));
        }

        return avisos;
    }

    /// <summary>
    /// As lacunas do texto, na ordem ("___", "xx", "[ ]", "a descrever"): a MESMA regra do aviso acima e do "ir à próxima lacuna"
    /// (F2) do atendimento. A posição vale no texto de verdade (o plano tem o mesmo tamanho).
    /// </summary>
    public static IReadOnlyList<(int Inicio, int Tamanho)> Lacunas(string? texto)
    {
        if (string.IsNullOrEmpty(texto)) return [];
        try { return Lacuna().Matches(Plano(texto)).Select(m => (m.Index, m.Length)).ToList(); }
        catch (RegexMatchTimeoutException) { return []; }
    }

    [GeneratedRegex(@"_{3,}|(?<![\w,])x{2,}(?:/x{2,})*(?!\w)|\[\s*\]|\ba\s+descrever\b(?=[ \t]*(?:[.;:,)\]]|$))", RegexOptions.Multiline, 200)]
    private static partial Regex Lacuna();

    // ─────────────────────────── 5. Nome de outro paciente ───────────────────────────

    /// <summary>
    /// Só para texto que veio de "copiar a última" ou de modelo. Conservadora: só olha um nome COMPLETO (duas palavras com
    /// maiúscula ou mais) logo depois de "paciente", "Sr.", "Sra.", "Dona" ou "nome:", e só avisa quando nenhuma palavra do nome
    /// bate com o paciente atual (nem com quem assina). Na dúvida, não avisa.
    /// </summary>
    public static IReadOnlyList<AvisoDaConferencia> OutroPaciente(string? texto, string? paciente, string? profissional = null)
    {
        var corpo = texto ?? string.Empty;
        var doPaciente = Palavras(paciente);
        if (doPaciente.Count == 0) return [];
        var deQuemAssina = Palavras(profissional);
        var avisos = new List<AvisoDaConferencia>();
        foreach (Match m in NomeDePessoa().Matches(corpo))
        {
            var nome = m.Groups["nome"];
            var palavras = Palavras(nome.Value);
            if (palavras.Count < 2 || palavras.Overlaps(doPaciente) || palavras.Overlaps(deQuemAssina)) continue;
            avisos.Add(new(RegraDaConferencia.NomeDeOutroPaciente, "Este nome não é o do paciente de agora.", nome.Value, nome.Index, nome.Length));
        }

        return avisos;
    }

    [GeneratedRegex(@"(?:\b[Pp]aciente|\b[Pp]cte\.?|\bSr\.|\bSra\.|\b[Ss]enhora?|\bDona|\b[Nn]ome)\s*:?\s+(?<nome>\p{Lu}\p{Ll}+(?:[ \t]+(?:(?:de|da|do|dos|das|e)[ \t]+)?\p{Lu}\p{Ll}+){1,5})", RegexOptions.None, 200)]
    private static partial Regex NomeDePessoa();

    private static readonly HashSet<string> Particulas = new(StringComparer.Ordinal) { "de", "da", "do", "dos", "das", "e", "dr", "dra", "sr", "sra" };

    private static HashSet<string> Palavras(string? nome) =>
        Plano(nome ?? string.Empty).Split([' ', '.', ',', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.Length > 1 && !Particulas.Contains(p)).ToHashSet(StringComparer.Ordinal);

    // ─────────────────────────── 6. Laudo sem conclusão ───────────────────────────

    /// <summary>O modelo do laudo tem a seção (Conclusão, Impressão, Opinião) e o laudo ficou sem ela, ou com ela vazia.</summary>
    public static IReadOnlyList<AvisoDaConferencia> Conclusao(string? texto, string? textoDoModelo)
    {
        var noModelo = SecaoDeConclusao().Match(Plano(textoDoModelo ?? string.Empty));
        if (!noModelo.Success) return [];
        var corpo = texto ?? string.Empty;
        var achada = SecaoDeConclusao().Match(Plano(corpo));
        if (!achada.Success)
        {
            return [new(RegraDaConferencia.LaudoSemConclusao, "O modelo tem conclusão e o laudo ficou sem.", "Conclusão", -1, 0)];
        }

        var depois = corpo[(achada.Index + achada.Length)..];
        return depois.Any(char.IsLetterOrDigit) ? []
            : [new(RegraDaConferencia.LaudoSemConclusao, "A conclusão ficou em branco.", corpo.Substring(achada.Index, achada.Length).Trim(), achada.Index, achada.Length)];
    }

    [GeneratedRegex(@"(?m)^[ \t]*(conclusao|conclusoes|impressao(\s+diagnostica)?|opiniao|hipotese\s+diagnostica)[ \t]*(:|$)", RegexOptions.None, 200)]
    private static partial Regex SecaoDeConclusao();

    // ─────────────────────────── 7. Atestado sem dias ───────────────────────────

    /// <summary>O atestado sem o número de dias: nem no campo, nem escrito ("3 dias", "três dias", "um dia") no texto.</summary>
    public static IReadOnlyList<AvisoDaConferencia> DiasDoAtestado(string? texto, int? dias)
    {
        if (dias is > 0) return [];
        return DiasEscritos().IsMatch(Plano(texto ?? string.Empty)) ? []
            : [new(RegraDaConferencia.AtestadoSemDias, "O atestado não diz quantos dias.", "dias de afastamento", -1, 0)];
    }

    [GeneratedRegex(@"\b(\d{1,3}|um|dois|tres|quatro|cinco|seis|sete|oito|nove|dez|quinze|vinte|trinta)\s*(\([^)]{1,20}\)\s*)?dias?\b|\b(periodo|turno)\s+da\s+(manha|tarde|noite)\b|\bhoras?\b", RegexOptions.None, 200)]
    private static partial Regex DiasEscritos();

    // ─────────────────────────── Por dentro ───────────────────────────

    /// <summary>
    /// O texto sem acento e em minúsculas, COM O MESMO TAMANHO do original (cada letra vira uma letra): a posição achada no
    /// plano vale no texto de verdade, que é onde o "Ir ao trecho" põe o cursor.
    /// </summary>
    public static string Plano(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var sb = new StringBuilder(texto.Length);
        foreach (var ch in texto)
        {
            var base0 = ch;
            // Metade de par substituto (emoji) não se normaliza sozinha: vai como está, e o tamanho continua o mesmo.
            if (ch > 127 && !char.IsSurrogate(ch))
            {
                foreach (var d in ch.ToString().Normalize(NormalizationForm.FormD))
                {
                    if (CharUnicodeInfo.GetUnicodeCategory(d) != UnicodeCategory.NonSpacingMark) { base0 = d; break; }
                }
            }

            sb.Append(char.ToLowerInvariant(base0));
        }

        return sb.ToString();
    }

    /// <summary>A frase em volta de uma posição (entre pontos finais ou quebras de linha), para o trecho e para o contexto.</summary>
    private static (int Inicio, int Tamanho) Frase(string corpo, int indice, int tamanho)
    {
        var ini = indice;
        while (ini > 0 && corpo[ini - 1] is not ('\n' or ';') && !(corpo[ini - 1] == '.' && ini < corpo.Length && char.IsWhiteSpace(corpo[ini]))) ini--;
        var fim = indice + tamanho;
        while (fim < corpo.Length && corpo[fim] is not ('\n' or ';') && !(corpo[fim] == '.' && (fim + 1 >= corpo.Length || char.IsWhiteSpace(corpo[fim + 1])))) fim++;
        while (ini < indice && char.IsWhiteSpace(corpo[ini])) ini++;
        return (ini, fim - ini);
    }

    private static (int Inicio, int Tamanho) Linha(string corpo, int indice)
    {
        var ini = indice;
        while (ini > 0 && corpo[ini - 1] != '\n') ini--;
        var fim = indice;
        while (fim < corpo.Length && corpo[fim] != '\n') fim++;
        return (ini, fim - ini);
    }
}
