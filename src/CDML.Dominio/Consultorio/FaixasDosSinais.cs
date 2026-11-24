namespace CDML.Dominio.Consultorio;

/// <summary>
/// Quando um sinal vital de adulto sai da faixa de referência e o painel do paciente o pinta em cor de erro (fase 2 da nova
/// evolução, aprovada pelo dono em 20/11/2026). Só realça para o médico olhar: não diagnostica nem bloqueia. Faixas de consultório para adultos: pressão de 90/60 a 139/89 mmHg; pulso de 50 a 100 bpm;
/// temperatura axilar de 35,0 a 37,7 °C; saturação de 94% para cima; glicemia capilar de 70 a 99 mg/dL em jejum e de 70 a 139 fora do jejum (sem saber se era jejum, vale a de fora do jejum, para
/// não acender à toa).
/// </summary>
public static class FaixasDosSinais
{
    public static bool PressaoFora(int sistolica, int diastolica) =>
        sistolica >= 140 || diastolica >= 90 || sistolica < 90 || diastolica < 60;

    public static bool PulsoFora(int batimentosPorMinuto) => batimentosPorMinuto < 50 || batimentosPorMinuto > 100;

    public static bool TemperaturaFora(decimal celsius) => celsius < 35m || celsius >= 37.8m;

    public static bool SaturacaoFora(int porcento) => porcento < 94;

    public static bool GlicemiaFora(int mgPorDl, bool? emJejum) => mgPorDl < 70 || mgPorDl >= (emJejum == true ? 100 : 140);

    /// <summary>IMC com uma casa, a partir do peso (kg) e da altura (cm); nulo quando falta um dos dois.</summary>
    public static decimal? Imc(decimal? pesoKg, int? alturaCm) =>
        pesoKg is > 0 && alturaCm is > 0 ? Math.Round(pesoKg.Value / ((alturaCm.Value / 100m) * (alturaCm.Value / 100m)), 1) : null;
}
