using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>O destino de um evento da agenda de lá.</summary>
public enum DestinoDoEvento
{
    /// <summary>Não entra (bloqueio de agenda, situação vazia).</summary>
    Ignorar = 0,
    Atendido = 1,
    Faltou = 2,
    Cancelado = 3,

    /// <summary>Futuro: entra pela marcação normal (agendado).</summary>
    Agendado = 4,

    /// <summary>Futuro e já confirmado lá: marca e confirma (sem WhatsApp).</summary>
    Confirmado = 5,
}

/// <summary>
/// As regras de conversão da Amplimed para o CDML, sem banco (cada uma com teste). Decisões do dono e do Chefe (23/11/2026, com
/// as contagens do dado real): docpresc 1 = documento e 2 = receita; o "nome" é o nome do cadastro; o evento passado sem atendimento
/// é falta; "Reagendado" passado é cancelado; os sinais "0" não foram medidos.
/// </summary>
public static partial class RegrasDaAmplimed
{
    public const string Sistema = "amplimed";
    public const string NomeDoSistema = "Amplimed";

    /// <summary>O documentosprescricoes.docpresc da receita (o outro, 1, é documento).</summary>
    public const string DocprescDaReceita = "2";

    public static readonly TimeZoneInfo FusoDaClinica = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    [GeneratedRegex(@"\d")]
    private static partial Regex Digito();

    [GeneratedRegex(@"\b\d{3}\.?\d{3}\.?\d{3}-?\d{2}\b")]
    private static partial Regex PareceCpf();

    [GeneratedRegex(@"[^@\s]+@[^@\s]+\.[^@\s]+")]
    private static partial Regex PareceEmail();

    [GeneratedRegex(@"\(?\d{2}\)?\s?9?\d{4}-?\d{4}")]
    private static partial Regex PareceTelefone();

    public static string Digitos(string? texto) => texto is null ? string.Empty : string.Concat(texto.Where(char.IsAsciiDigit));

    /// <summary>O CPF com 11 números e dígitos certos; nulo quando não veio. <paramref name="invalido"/>: veio, mas não vale.</summary>
    public static string? Cpf(string? texto, out bool invalido)
    {
        invalido = false;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        if (DocumentoFiscal.TentarLer(texto, out var doc, out _) && doc!.Tipo == TipoDeDocumento.Cpf)
        {
            return doc.Numero;
        }

        invalido = true;
        return null;
    }

    /// <summary>"aaaa-mm-dd" (e a parte da data de "aaaa-mm-dd hh:mm:ss"); nulo para vazio e "0000-00-00".</summary>
    public static DateOnly? Data(string? texto)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t) || t.Length < 10)
        {
            return null;
        }

        return DateOnly.TryParseExact(t[..10], "yyyy-MM-dd", Inv, DateTimeStyles.None, out var d) && d.Year > 1900 ? d : null;
    }

    /// <summary>"aaaa-mm-dd hh:mm:ss" na hora da clínica; nulo quando não lê.</summary>
    public static DateTime? DataHora(string? texto)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        string[] formatos = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd"];
        return DateTime.TryParseExact(t, formatos, Inv, DateTimeStyles.None, out var d) && d.Year > 1900 ? d : null;
    }

    /// <summary>A hora da clínica como instante (com o deslocamento do dia, horário de verão incluído).</summary>
    public static DateTimeOffset Instante(DateTime naClinica) =>
        new(DateTime.SpecifyKind(naClinica, DateTimeKind.Unspecified), FusoDaClinica.GetUtcOffset(DateTime.SpecifyKind(naClinica, DateTimeKind.Unspecified)));

    public static SexoDoPaciente Sexo(string? genero) => genero?.Trim().ToUpperInvariant() switch
    {
        "FEMININO" or "F" => SexoDoPaciente.Feminino,
        "MASCULINO" or "M" => SexoDoPaciente.Masculino,
        _ => SexoDoPaciente.NaoInformado,
    };

    /// <summary>
    /// O celular com o DDI: no Brasil (DDI 55 ou vazio), "(21) 99999-0000"; fora, "+DDI número". Nulo quando não dá um número
    /// que a ficha aceite (de 10 a 13 algarismos).
    /// </summary>
    public static string? Telefone(string? ddi, string? numero)
    {
        var n = Digitos(numero);
        if (n.Length == 0)
        {
            return null;
        }

        var d = Digitos(ddi);
        if (d.Length == 0 || d == "55")
        {
            if (n.Length is 12 or 13 && n.StartsWith("55", StringComparison.Ordinal))
            {
                n = n[2..];
            }

            return n.Length switch
            {
                11 => $"({n[..2]}) {n[2..7]}-{n[7..]}",
                10 => $"({n[..2]}) {n[2..6]}-{n[6..]}",
                _ => null,
            };
        }

        var completo = d + n;
        return completo.Length is >= 10 and <= 13 ? $"+{d} {n}" : null;
    }

    public static string? Cep(string? cep)
    {
        var d = Digitos(cep);
        return d.Length == 8 ? $"{d[..5]}-{d[5..]}" : null;
    }

    /// <summary>O endereço numa linha só, como a ficha guarda: "Rua X, 12, apto 3 · Bairro · Cidade/UF · CEP 00000-000".</summary>
    public static string? Endereco(string? logradouro, string? numero, string? complemento, string? bairro, string? cidade, string? uf, string? cep)
    {
        static string? L(string? s) => string.IsNullOrWhiteSpace(s) ? null : Regex.Replace(s.Trim(), @"\s+", " ");
        var rua = string.Join(", ", new[] { L(logradouro), L(numero), L(complemento) }.Where(x => x is not null));
        var lugar = L(cidade) is { } c ? (L(uf) is { } u ? $"{c}/{u}" : c) : null;
        var partes = new[] { rua.Length == 0 ? null : rua, L(bairro), lugar, Cep(cep) is { } ce ? $"CEP {ce}" : null }.Where(x => x is not null).ToList();
        if (partes.Count == 0)
        {
            return null;
        }

        var e = string.Join(" · ", partes);
        return e.Length > 300 ? e[..300] : e;
    }

    /// <summary>"Particular" na lista de convênios de lá não é convênio aqui: no CDML, particular é a ausência de convênio.</summary>
    public static bool EhParticular(string? nomeDoConvenio) =>
        SemAcento(nomeDoConvenio ?? string.Empty).Trim().Equals("PARTICULAR", StringComparison.OrdinalIgnoreCase);

    public static string SemAcento(string texto)
    {
        var d = texto.Normalize(NormalizationForm.FormD);
        return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Normalize(NormalizationForm.FormC);
    }

    /// <summary>A chave para não repetir alergia: sem acento, sem caixa, sem pontuação nas pontas.</summary>
    public static string ChaveDeTexto(string texto) => SemAcento(texto).Trim().Trim('.', ';', ',', '-', ' ').ToUpperInvariant();

    /// <summary>O CBO que o conselho sugere (dono e Chefe, 23/11/2026); o dono corrige em Cadastros. Nulo quando não se sabe.</summary>
    public static string? CboDoConselho(string? conselho) => conselho?.Trim().ToUpperInvariant() switch
    {
        "CRM" => "225125",
        "CRP" => "251510",
        "CRN" => "223710",
        _ => null,
    };

    /// <summary>A natureza do tipo de atendimento pelo nome do procedimento de lá (o tipo_atendimento de lá não serve).</summary>
    public static TipoDeAgendamento NaturezaDoProcedimento(string? nome)
    {
        var n = SemAcento(nome ?? string.Empty).ToUpperInvariant();
        if (n.Contains("RETORNO", StringComparison.Ordinal))
        {
            return TipoDeAgendamento.Retorno;
        }

        return n.Contains("CONSULTA", StringComparison.Ordinal) || n.Contains("AVALIACAO", StringComparison.Ordinal) || n.Length == 0
            ? TipoDeAgendamento.Consulta
            : TipoDeAgendamento.Exame;
    }

    /// <summary>
    /// O destino do evento (Chefe, 23/11/2026): o passado vira histórico (Finalizado e Em atendimento: atendido; Esperando, Agendado e
    /// Confirmado: atendido se houve consulta do paciente no dia, senão falta; Ncompareceu: falta; Reagendado e Cancelado: cancelado);
    /// o futuro entra pela marcação normal (Confirmado continua confirmado; Cancelado entra cancelado).
    /// </summary>
    public static DestinoDoEvento Destino(string? status, bool passado, bool houveConsultaNoDia)
    {
        var s = (status ?? string.Empty).Trim();
        switch (s)
        {
            case "Cancelado" or "Reagendado":
                return DestinoDoEvento.Cancelado;
            case "Bloqueado" or "":
                return DestinoDoEvento.Ignorar;
            case "Ncompareceu":
                return passado ? DestinoDoEvento.Faltou : DestinoDoEvento.Agendado;
            case "Finalizado" or "Em atendimento":
                return passado ? DestinoDoEvento.Atendido : DestinoDoEvento.Agendado;
        }

        if (passado)
        {
            return houveConsultaNoDia ? DestinoDoEvento.Atendido : DestinoDoEvento.Faltou;
        }

        return s == "Confirmado" ? DestinoDoEvento.Confirmado : DestinoDoEvento.Agendado;
    }

    /// <summary>Um número de lá ("72.5", "72,5", "0"): nulo quando vazio, zero (não medido) ou não lê.</summary>
    public static decimal? Medida(string? texto)
    {
        var t = texto?.Trim().Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.Number, Inv, out var v) && v > 0 ? v : null;
    }

    /// <summary>
    /// Os sinais vitais medidos (0 = não medido): os que passam na conferência do CDML vão para os campos; todos os medidos vão para
    /// a linha de texto da evolução ("PA 120/80 mmHg · FC 80 bpm · ..."), para nada se perder.
    /// </summary>
    public static (SinaisInformados Estruturados, string? Texto) Sinais(string? peso, string? altura, string? imc, string? temperatura, string? pas, string? pad,
        string? freqres, string? freqcar)
    {
        var p = Medida(peso);
        var a = Medida(altura);
        var alturaCm = a is { } x ? (x < 3 ? x * 100 : x) : (decimal?)null;
        var i = Medida(imc);
        var t = Medida(temperatura);
        var s = Medida(pas);
        var d = Medida(pad);
        var fr = Medida(freqres);
        var fc = Medida(freqcar);
        var partes = new List<string>();
        if (s is not null || d is not null)
        {
            partes.Add($"PA {Num(s)}/{Num(d)} mmHg");
        }

        if (fc is not null) partes.Add($"FC {Num(fc)} bpm");
        if (fr is not null) partes.Add($"FR {Num(fr)} irpm");
        if (t is not null) partes.Add($"Temperatura {Num(t)} °C");
        if (p is not null) partes.Add($"Peso {Num(p)} kg");
        if (alturaCm is not null) partes.Add($"Altura {Num(alturaCm)} cm");
        if (i is not null) partes.Add($"IMC {Num(i)}");

        int? Inteiro(decimal? v) => v is { } y && y == Math.Round(y) && y < int.MaxValue ? (int)y : null;
        var candidato = new SinaisInformados(Inteiro(s), Inteiro(d), Inteiro(fc), t is null ? null : Math.Round(t.Value, 1), null,
            p is null ? null : Math.Round(p.Value, 1), alturaCm is null ? null : (int)Math.Round(alturaCm.Value));
        var erros = RegrasDoConsultorio.ErrosDosSinais(candidato).Select(e => e.Campo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var estruturados = new SinaisInformados(
            erros.Overlaps(["pressaoSistolica", "pressao", "pressaoDiastolica"]) ? null : candidato.PressaoSistolica,
            erros.Overlaps(["pressaoSistolica", "pressao", "pressaoDiastolica"]) ? null : candidato.PressaoDiastolica,
            erros.Contains("frequenciaCardiaca") ? null : candidato.FrequenciaCardiaca,
            erros.Contains("temperatura") ? null : candidato.Temperatura,
            null,
            erros.Contains("peso") ? null : candidato.Peso,
            erros.Contains("altura") ? null : candidato.Altura);
        if (RegrasDoConsultorio.ErrosDosSinais(estruturados).Count > 0)
        {
            estruturados = SinaisInformados.Nenhum;
        }

        return (estruturados, partes.Count == 0 ? null : "Sinais vitais: " + string.Join(" · ", partes));
    }

    private static string Num(decimal? v) => v is null ? "?" : v.Value.ToString("0.##", PtBr);

    /// <summary>
    /// A evolução montada (dono, 23/11/2026): queixa e história, antecedentes, exame físico, conduta, plano, sinais vitais medidos e
    /// os CIDs, cada parte com o seu título, em texto limpo. Nulo quando não há nada escrito.
    /// </summary>
    public static string? Evolucao(string? queixa, string? antecedentes, string? antecedentesFamiliares, string? exameFisico, string? conduta, string? plano,
        string? sinais, IReadOnlyList<string> cids)
    {
        ArgumentNullException.ThrowIfNull(cids);
        var partes = new List<string>();
        void Parte(string titulo, string? html)
        {
            if (TextoDoHtml.Limpar(html) is { } t)
            {
                partes.Add($"{titulo}\n{t}");
            }
        }

        Parte("Queixa e história", queixa);
        Parte("Antecedentes", antecedentes);
        Parte("Antecedentes familiares", antecedentesFamiliares);
        Parte("Exame físico", exameFisico);
        Parte("Conduta", conduta);
        Parte("Plano de tratamento", plano);
        if (sinais is not null)
        {
            partes.Add(sinais);
        }

        if (cids.Count > 0)
        {
            partes.Add("CID-10: " + string.Join(" · ", cids));
        }

        return partes.Count == 0 ? null : string.Join("\n\n", partes);
    }

    /// <summary>
    /// Divide um texto longo: a primeira parte cabe em <paramref name="primeira"/> e as outras em <paramref name="demais"/>, cortando
    /// no fim de parágrafo ou de linha quando dá (nunca no meio de palavra, se houver espaço).
    /// </summary>
    public static IReadOnlyList<string> Dividir(string texto, int primeira, int demais)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var partes = new List<string>();
        var resto = texto.Trim();
        var limite = primeira;
        while (resto.Length > limite)
        {
            var corte = UltimoCorte(resto, limite);
            partes.Add(resto[..corte].TrimEnd());
            resto = resto[corte..].TrimStart();
            limite = demais;
        }

        if (resto.Length > 0)
        {
            partes.Add(resto);
        }

        return partes;
    }

    private static int UltimoCorte(string texto, int limite)
    {
        foreach (var separador in new[] { "\n\n", "\n", ". ", " " })
        {
            var i = texto.LastIndexOf(separador, limite - 1, StringComparison.Ordinal);
            if (i > limite / 2)
            {
                return i + separador.Length;
            }
        }

        return limite;
    }

    /// <summary>
    /// Tira do motivo o que pode identificar alguém (o nome, o documento, o e-mail e o telefone do próprio registro, e qualquer coisa
    /// com cara de CPF, e-mail ou telefone): o relatório só leva o id de lá e o motivo.
    /// </summary>
    public static string Redigir(string? motivo, IEnumerable<string?> sensiveis)
    {
        ArgumentNullException.ThrowIfNull(sensiveis);
        var m = motivo ?? string.Empty;
        foreach (var s in sensiveis.Where(s => !string.IsNullOrWhiteSpace(s) && s!.Trim().Length >= 3).Select(s => s!.Trim()).OrderByDescending(s => s.Length))
        {
            m = m.Replace(s, "[…]", StringComparison.OrdinalIgnoreCase);
        }

        m = PareceEmail().Replace(m, "[…]");
        m = PareceCpf().Replace(m, "[…]");
        m = PareceTelefone().Replace(m, "[…]");
        return m.Length > 300 ? m[..300] : m;
    }

    /// <summary>O nome do arquivo (enddoc e fotopac podem vir com caminho ou endereço): só a última parte, sem pasta.</summary>
    public static string? NomeDoArquivo(string? caminho)
    {
        var t = caminho?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return null;
        }

        var semConsulta = t.Split('?', '#')[0];
        var nome = semConsulta.Split('/', '\\').LastOrDefault(p => p.Length > 0);
        return string.IsNullOrEmpty(nome) || nome is "." or ".." ? null : Uri.UnescapeDataString(nome);
    }

    public static bool Verdadeiro(string? v) => v?.Trim().ToUpperInvariant() is "TRUE" or "1" or "S" or "SIM";

    /// <summary>Tem algum algarismo (para não chamar "0" de número de carteirinha).</summary>
    public static bool TemNumero(string? v) => v is not null && Digito().IsMatch(v) && Digitos(v).Trim('0').Length > 0;
}
