using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio.Modelos;

/// <summary>
/// Os sinais medidos neste atendimento, cada grupo com o dia em que foi registrado (na hora da clínica): os da evolução
/// (<see cref="Dia"/>) e a glicemia capilar (<see cref="DiaDaGlicemia"/>). Só o que tem o dia de HOJE entra no modelo.
/// </summary>
public sealed record SinaisDoAtendimento(DateOnly? Dia, SinaisVitais Sinais, DateOnly? DiaDaGlicemia = null, int? Glicemia = null)
{
    public static SinaisDoAtendimento Nenhum { get; } = new(null, SinaisVitais.Nenhum);
}

public static partial class ModelosDaEvolucao
{
    /// <summary>
    /// Os rótulos de sinal vital que o modelo reconhece antes de uma lacuna, pelo sinal que o atendimento registra (sem acento e
    /// em minúsculas; o mais longo primeiro). FR e dor não estão aqui porque o atendimento não os registra: ficam lacuna.
    /// </summary>
    private static readonly (string Sinal, string[] Rotulos)[] RotulosDosSinais =
    [
        ("pa", ["pressao arterial", "pressao", "pa"]),
        ("fc", ["frequencia cardiaca", "pulso", "fc"]),
        ("temperatura", ["temperatura", "temp"]),
        ("saturacao", ["saturacao", "spo2", "sat"]),
        ("peso", ["peso"]),
        ("altura", ["altura"]),
        ("imc", ["imc"]),
        ("glicemia", ["glicemia capilar", "glicemia"]),
    ];

    private static readonly Regex RotuloELacuna = new(
        @"(?<![\p{L}\p{N}])(?<rotulo>" + string.Join('|', RotulosDosSinais.SelectMany(r => r.Rotulos).OrderByDescending(r => r.Length).Select(Regex.Escape))
        + @")\.?[ \t]*[:=]?[ \t]*(?<lacuna>_{3,})",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    /// <summary>
    /// Ao usar o modelo, a lacuna logo depois de um rótulo de sinal vital ("PA: ___ mmHg", "FC ___", "Temperatura: ___ °C") recebe
    /// o valor registrado HOJE neste atendimento, no formato do sistema (130/84; 36,5; 73,1). O que não foi medido hoje continua
    /// lacuna; valor de outro dia nunca entra (seria palpite). Devolve quantas lacunas foram preenchidas.
    /// </summary>
    public static (string Texto, int Preenchidas) ComOsSinaisDeHoje(string? texto, SinaisDoAtendimento? medidos, DateOnly hoje)
    {
        if (string.IsNullOrEmpty(texto) || medidos is null) return (texto ?? string.Empty, 0);
        var valores = ValoresDeHoje(medidos, hoje);
        if (valores.Count == 0) return (texto, 0);
        var sinalDoRotulo = RotulosDosSinais.SelectMany(r => r.Rotulos.Select(x => (Rotulo: x, r.Sinal))).ToDictionary(x => x.Rotulo, x => x.Sinal, StringComparer.Ordinal);
        try
        {
            var achados = RotuloELacuna.Matches(ConferenciaAntesDeAssinar.Plano(texto)).Cast<Match>()
                .Select(m => (Lacuna: m.Groups["lacuna"], Sinal: sinalDoRotulo[m.Groups["rotulo"].Value]))
                .Where(x => valores.ContainsKey(x.Sinal))
                .OrderByDescending(x => x.Lacuna.Index).ToList();
            var saida = texto;
            foreach (var (lacuna, sinal) in achados) saida = string.Concat(saida.AsSpan(0, lacuna.Index), valores[sinal], saida.AsSpan(lacuna.Index + lacuna.Length));
            return (saida, achados.Count);
        }
        catch (RegexMatchTimeoutException)
        {
            // Texto enorme ou estranho: as lacunas ficam (o médico completa; a conferência avisa a que sobrar).
            return (texto, 0);
        }
    }

    /// <summary>A frase do uso: "2 preenchidas com os sinais de hoje · 4 lacunas a completar"; nulo quando não há nenhuma das duas.</summary>
    public static string? FraseDoUso(int preenchidas, int lacunas)
    {
        var partes = new List<string>(2);
        if (preenchidas > 0) partes.Add(preenchidas == 1 ? "1 preenchida com os sinais de hoje" : $"{preenchidas} preenchidas com os sinais de hoje");
        if (FraseDasLacunas(lacunas) is { } faltam) partes.Add(faltam);
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    private static Dictionary<string, string> ValoresDeHoje(SinaisDoAtendimento m, DateOnly hoje)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        var v = new Dictionary<string, string>(StringComparer.Ordinal);
        if (m.Dia == hoje)
        {
            var s = m.Sinais;
            if (s is { PressaoSistolica: { } ps, PressaoDiastolica: { } pd }) v["pa"] = $"{ps}/{pd}";
            if (s.FrequenciaCardiaca is { } fc) v["fc"] = fc.ToString(pt);
            if (s.Temperatura is { } t) v["temperatura"] = t.ToString("0.0", pt);
            if (s.Saturacao is { } sat) v["saturacao"] = sat.ToString(pt);
            if (s.Peso is { } peso) v["peso"] = peso.ToString("0.0", pt);
            if (s.Altura is { } altura) v["altura"] = altura.ToString(pt);
            if (RegrasDosSinais.Imc(s.Peso, s.Altura) is { } imc) v["imc"] = imc.ToString("0.0", pt);
        }

        if (m.DiaDaGlicemia == hoje && m.Glicemia is { } g) v["glicemia"] = g.ToString(pt);
        return v;
    }
}
