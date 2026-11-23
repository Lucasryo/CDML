using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V9;

/// <summary>As fórmulas das calculadoras do atendimento contra valores conhecidos (fonte citada em cada fórmula).</summary>
public class CalculadorasClinicasTests
{
    [Fact]
    public void Imc_de_70_kg_e_175_cm_e_22_9_adequado()
    {
        var r = CalculadorasClinicas.Imc(70m, 175);
        r.Valor.Should().Be("22,9 kg/m²");
        r.Texto.Should().Be("IMC: 22,9 kg/m² (adequado, adulto). Peso 70 kg ÷ altura 1,75 m².");
        CalculadorasClinicas.Imc(95m, 170).Texto.Should().Contain("32,9 kg/m² (obesidade");
        CalculadorasClinicas.Imc(50m, 170).Texto.Should().Contain("(baixo peso");
    }

    [Fact]
    public void Dose_por_peso_multiplica_e_para_na_dose_maxima()
    {
        var r = CalculadorasClinicas.DosePorPeso(20m, 15m);
        (r.Valor, r.Alerta).Should().Be(("300 mg", (string?)null));
        r.Texto.Should().Be("Dose por peso: 300 mg (15 mg/kg × 20 kg = 300 mg).");

        var limitada = CalculadorasClinicas.DosePorPeso(80m, 15m, 1000m);
        limitada.Valor.Should().Be("1000 mg");
        limitada.Alerta.Should().Be("A conta deu 1200 mg: ficou na dose máxima.");
        limitada.Texto.Should().Contain("limitada à dose máxima de 1000 mg");
        CalculadorasClinicas.DosePorPeso(12.5m, 10m).Valor.Should().Be("125 mg");
    }

    [Fact]
    public void Clearance_de_Cockcroft_Gault_no_homem_e_na_mulher()
    {
        // (140 − 60) × 72 ÷ (72 × 1,0) = 80; na mulher × 0,85 = 68.
        CalculadorasClinicas.ClearanceDeCreatinina(60, 72m, 1.0m, feminino: false).Valor.Should().Be("80 mL/min");
        var mulher = CalculadorasClinicas.ClearanceDeCreatinina(60, 72m, 1.0m, feminino: true);
        mulher.Valor.Should().Be("68 mL/min");
        mulher.Texto.Should().Be("Clearance de creatinina (Cockcroft-Gault): 68 mL/min = (140 − 60 anos) × 72 kg ÷ (72 × 1,0 mg/dL) × 0,85.");
        mulher.Alerta.Should().BeNull();

        // (140 − 85) × 50 ÷ (72 × 2,0) × 0,85 = 16,2: abaixo de 30 avisa.
        var baixo = CalculadorasClinicas.ClearanceDeCreatinina(85, 50m, 2.0m, feminino: true);
        baixo.Valor.Should().Be("16 mL/min");
        baixo.Alerta.Should().Contain("Abaixo de 30 mL/min");
    }

    [Fact]
    public void Clearance_sem_sexo_nao_calcula_e_diz_o_que_falta()
    {
        var sem = () => CalculadorasClinicas.ClearanceDeCreatinina(60, 72m, 1.0m, feminino: null);
        sem.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("sexo");
        var tudo = () => CalculadorasClinicas.ClearanceDeCreatinina(10, null, 50m, null);
        tudo.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("idade", "peso", "creatinina", "sexo");
    }

    [Fact]
    public void Idade_gestacional_e_dpp_pela_regra_de_Naegele()
    {
        // 01/08/2026 a 22/11/2026: 113 dias = 16 semanas e 1 dia; DPP = DUM + 280 dias = 08/05/2027.
        var r = CalculadorasClinicas.IdadeGestacional(new DateOnly(2026, 8, 1), new DateOnly(2026, 11, 22));
        r.Valor.Should().Be("16 semanas e 1 dia");
        r.Texto.Should().Be("Idade gestacional pela DUM (01/08/2026): 16 semanas e 1 dia em 22/11/2026. DPP (Naegele, DUM + 280 dias): 08/05/2027.");
        CalculadorasClinicas.IdadeGestacional(new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 22)).Valor.Should().Be("1 semana e 0 dias");

        var futura = () => CalculadorasClinicas.IdadeGestacional(new DateOnly(2026, 12, 1), new DateOnly(2026, 11, 22));
        futura.Should().Throw<RegrasVioladasException>().Which.Campo.Should().Be("dum");
        var antiga = () => CalculadorasClinicas.IdadeGestacional(new DateOnly(2025, 11, 1), new DateOnly(2026, 11, 22));
        antiga.Should().Throw<RegrasVioladasException>().Which.Message.Should().Contain("44 semanas");
    }

    [Fact]
    public void Superficie_corporal_de_Mosteller()
    {
        // √(180 × 80 ÷ 3600) = √4 = 2,00.
        CalculadorasClinicas.SuperficieCorporal(80m, 180).Valor.Should().Be("2,00 m²");
        CalculadorasClinicas.SuperficieCorporal(70m, 170).Valor.Should().Be("1,82 m²");
        CalculadorasClinicas.SuperficieCorporal(80m, 180).Texto.Should().Be("Superfície corporal (Mosteller): 2,00 m² = √(180 cm × 80 kg ÷ 3600).");
    }

    [Fact]
    public void Fora_da_faixa_recusa_com_cada_campo_marcado()
    {
        var r = () => CalculadorasClinicas.Imc(0m, 400);
        r.Should().Throw<RegrasVioladasException>().Which.Erros.Select(e => e.Campo).Should().Equal("peso", "altura");
        var dose = () => CalculadorasClinicas.DosePorPeso(20m, 15m, 0m);
        dose.Should().Throw<RegrasVioladasException>().Which.Campo.Should().Be("doseMaxima");
    }
}
