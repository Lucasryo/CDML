using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// O resultado de uma calculadora clínica: o valor principal já formatado (pt-BR), o texto que entra na evolução (a fórmula e
/// os valores usados) e, quando há, um alerta (dose limitada, clearance baixo). Apoio ao cálculo: o profissional confere.
/// </summary>
public sealed record CalculoClinico(string Valor, string Texto, string? Alerta = null);

/// <summary>
/// As calculadoras do atendimento (pedido do dono, 22/11/2026), num lugar só e sem tela: a tela só desenha e insere o texto na
/// evolução. Cada fórmula cita a fonte. Entrada fora da faixa recusa com <see cref="RegrasVioladasException"/>, com cada campo
/// marcado (nunca um número inventado). "Apoio ao cálculo; confira antes de prescrever."
/// </summary>
public static class CalculadorasClinicas
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// IMC = peso (kg) ÷ altura (m)². Fonte: OMS, "Obesity: preventing and managing the global epidemic" (TRS 894, 2000),
    /// com as faixas de adulto (abaixo de 18,5 baixo peso; 18,5 a 24,9 adequado; 25 a 29,9 sobrepeso; 30 ou mais obesidade).
    /// </summary>
    public static CalculoClinico Imc(decimal? pesoKg, int? alturaCm)
    {
        Conferir(Peso(pesoKg), Altura(alturaCm));
        var imc = RegrasDosSinais.Imc(pesoKg, alturaCm)!.Value;
        var faixa = imc switch
        {
            < 18.5m => "baixo peso",
            < 25m => "adequado",
            < 30m => "sobrepeso",
            _ => "obesidade",
        };
        var valor = $"{imc.ToString("0.0", Br)} kg/m²";
        return new CalculoClinico(valor,
            $"IMC: {valor} ({faixa}, adulto). Peso {Num(pesoKg!.Value)} kg ÷ altura {Num(alturaCm!.Value / 100m, "0.00")} m².");
    }

    /// <summary>
    /// Dose por peso = peso (kg) × dose (mg/kg). Com a dose máxima informada, o resultado fica nela e o alerta diz. Fonte: a
    /// regra de dose ponderal das bulas e dos formulários pediátricos (dose = mg/kg × kg), sem arredondar para a apresentação.
    /// </summary>
    public static CalculoClinico DosePorPeso(decimal? pesoKg, decimal? mgPorKg, decimal? doseMaximaMg = null)
    {
        Conferir(Peso(pesoKg),
            mgPorKg is not > 0 || mgPorKg > 1000 ? new ErroDeCampo("mgPorKg", "Informe a dose em mg/kg (por exemplo, 15).") : null,
            doseMaximaMg is <= 0 ? new ErroDeCampo("doseMaxima", "A dose máxima tem de ser maior que zero, ou fica em branco.") : null);
        var calculada = Math.Round(pesoKg!.Value * mgPorKg!.Value, 1, MidpointRounding.AwayFromZero);
        var limitada = doseMaximaMg is { } max && calculada > max;
        var dose = limitada ? doseMaximaMg!.Value : calculada;
        var valor = $"{Num(dose)} mg";
        var conta = $"{Num(mgPorKg.Value)} mg/kg × {Num(pesoKg.Value)} kg = {Num(calculada)} mg";
        return limitada
            ? new CalculoClinico(valor, $"Dose por peso: {valor} ({conta}, limitada à dose máxima de {Num(doseMaximaMg!.Value)} mg).",
                $"A conta deu {Num(calculada)} mg: ficou na dose máxima.")
            : new CalculoClinico(valor, $"Dose por peso: {valor} ({conta}).");
    }

    /// <summary>
    /// Clearance de creatinina estimado (mL/min) = (140 − idade) × peso ÷ (72 × creatinina sérica em mg/dL), × 0,85 na mulher.
    /// Fonte: Cockcroft DW, Gault MH. Prediction of creatinine clearance from serum creatinine. Nephron. 1976;16(1):31-41.
    /// Sem o sexo, não calcula: o fator 0,85 muda a dose (nunca um palpite).
    /// </summary>
    public static CalculoClinico ClearanceDeCreatinina(int? idade, decimal? pesoKg, decimal? creatininaMgDl, bool? feminino)
    {
        Conferir(
            idade is not (>= 18 and <= 120) ? new ErroDeCampo("idade", "A fórmula vale para adulto: informe a idade, de 18 a 120 anos.") : null,
            Peso(pesoKg),
            creatininaMgDl is not (>= 0.1m and <= 20m) ? new ErroDeCampo("creatinina", "Informe a creatinina sérica em mg/dL, de 0,1 a 20.") : null,
            feminino is null ? new ErroDeCampo("sexo", "Escolha o sexo: a fórmula muda na mulher (× 0,85).") : null);
        var bruto = (140m - idade!.Value) * pesoKg!.Value / (72m * creatininaMgDl!.Value);
        var clcr = Math.Round(feminino == true ? bruto * 0.85m : bruto, 0, MidpointRounding.AwayFromZero);
        var valor = $"{Num(clcr, "0")} mL/min";
        var conta = $"(140 − {idade} anos) × {Num(pesoKg.Value)} kg ÷ (72 × {Num(creatininaMgDl.Value, "0.0#")} mg/dL)" + (feminino == true ? " × 0,85" : string.Empty);
        return new CalculoClinico(valor, $"Clearance de creatinina (Cockcroft-Gault): {valor} = {conta}.",
            clcr < 30 ? "Abaixo de 30 mL/min: confira o ajuste de dose dos remédios de eliminação renal." : null);
    }

    /// <summary>
    /// Idade gestacional pela DUM (dias desde a data da última menstruação, em semanas e dias) e a data provável do parto pela
    /// regra de Naegele (DUM + 280 dias). Fonte: ACOG Committee Opinion 700, "Methods for Estimating the Due Date" (2017).
    /// </summary>
    public static CalculoClinico IdadeGestacional(DateOnly? dum, DateOnly hoje)
    {
        Conferir(dum is null ? new ErroDeCampo("dum", "Informe a data da última menstruação.") : null,
            dum > hoje ? new ErroDeCampo("dum", "A DUM não pode ser depois de hoje.") : null,
            dum is { } d0 && hoje.DayNumber - d0.DayNumber > 44 * 7 ? new ErroDeCampo("dum", "A DUM passa de 44 semanas: confira a data.") : null);
        var dias = hoje.DayNumber - dum!.Value.DayNumber;
        var semanas = dias / 7;
        var resto = dias % 7;
        var dpp = dum.Value.AddDays(280);
        var ig = $"{semanas} {(semanas == 1 ? "semana" : "semanas")} e {resto} {(resto == 1 ? "dia" : "dias")}";
        return new CalculoClinico(ig,
            $"Idade gestacional pela DUM ({Data(dum.Value)}): {ig} em {Data(hoje)}. DPP (Naegele, DUM + 280 dias): {Data(dpp)}.");
    }

    /// <summary>
    /// Superfície corporal (m²) = √(altura em cm × peso em kg ÷ 3600). Fonte: Mosteller RD. Simplified calculation of
    /// body-surface area. N Engl J Med. 1987;317(17):1098.
    /// </summary>
    public static CalculoClinico SuperficieCorporal(decimal? pesoKg, int? alturaCm)
    {
        Conferir(Peso(pesoKg), Altura(alturaCm));
        var sc = Math.Round((decimal)Math.Sqrt((double)(alturaCm!.Value * pesoKg!.Value / 3600m)), 2, MidpointRounding.AwayFromZero);
        var valor = $"{Num(sc, "0.00")} m²";
        return new CalculoClinico(valor, $"Superfície corporal (Mosteller): {valor} = √({alturaCm} cm × {Num(pesoKg.Value)} kg ÷ 3600).");
    }

    private static ErroDeCampo? Peso(decimal? pesoKg) =>
        pesoKg is not (>= 0.3m and <= 400m) ? new ErroDeCampo("peso", "Informe o peso em kg, de 0,3 a 400.") : null;

    private static ErroDeCampo? Altura(int? alturaCm) =>
        alturaCm is not (>= 30 and <= 250) ? new ErroDeCampo("altura", "Informe a altura em cm, de 30 a 250.") : null;

    private static void Conferir(params ErroDeCampo?[] erros)
    {
        var lista = erros.OfType<ErroDeCampo>().GroupBy(e => e.Campo).Select(g => g.First()).ToList();
        if (lista.Count > 0)
        {
            throw new RegrasVioladasException(lista);
        }
    }

    private static string Num(decimal v, string formato = "0.#") => v.ToString(formato, Br);

    private static string Data(DateOnly d) => d.ToString("dd/MM/yyyy", Br);
}
