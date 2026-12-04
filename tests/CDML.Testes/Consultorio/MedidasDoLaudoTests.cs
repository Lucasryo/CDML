using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111, laudo inteligente (dados fictícios): o leitor das medidas, as fórmulas, as frases e a comparação com o laudo anterior.
/// Tudo determinista; os números esperados foram calculados à mão (0,523 × 4,2 × 1,8 × 1,5 = 5,93082 → 5,9).
/// </summary>
public class MedidasDoLaudoTests
{
    private static readonly EstruturaDoLaudo LoboDireito = EstruturasDoLaudo.DoTitulo("Ultrassonografia da tireoide")[0];
    private static readonly EstruturaDoLaudo Nodulo = EstruturasDoLaudo.Livre("Nódulo")!;

    private static MedidaDoLaudo Medida(EstruturaDoLaudo e, string digitado) => FrasesDoLaudo.Calcular(e, digitado).Calculada!.Medida;

    [Theory]
    [InlineData("4,2 x 1,8 x 1,5", "cm", "42;18;15", "cm")]
    [InlineData("4.2x1.8x1.5", "cm", "42;18;15", "cm")]
    [InlineData("4,2 × 1,8 × 1,5 cm", "cm", "42;18;15", "cm")]
    [InlineData("4,2 X 1,8 X 1,5 CM.", "mm", "42;18;15", "cm")]
    [InlineData("4,2cm x 1,8cm x 1,5cm", "mm", "42;18;15", "cm")]
    [InlineData("42 x 18 x 15 mm", "cm", "42;18;15", "mm")]
    [InlineData("4,2 por 1,8 por 1,5", "cm", "42;18;15", "cm")]
    [InlineData("4, 2 por 1, 8 por 1, 5", "cm", "42;18;15", "cm")]
    [InlineData("11, 8 x 6", "mm", "11,8;6", "mm")]
    [InlineData("4, 2 × 1,8 * 1, 5 cm", "mm", "42;18;15", "cm")]
    [InlineData("11,8", "mm", "11,8", "mm")]
    [InlineData("8 mm", "cm", "8", "mm")]
    [InlineData("8", "mm", "8", "mm")]
    [InlineData("0,8", "cm", "8", "cm")]
    [InlineData("1,5 centímetros", "mm", "15", "cm")]
    [InlineData("10 milímetros", "cm", "10", "mm")]
    [InlineData("  11 * 8  ", "mm", "11;8", "mm")]
    [InlineData("10,25", "cm", "102,5", "cm")]
    public void O_leitor_aceita_virgula_ou_ponto_cm_ou_mm_e_os_separadores_do_laudo(string digitado, string padrao, string eixosEmMm, string unidade)
    {
        var lida = LeitorDeMedidas.Ler(digitado, padrao);
        lida.Should().NotBeNull($"\"{digitado}\" é uma medida");
        string.Join(';', lida!.EixosEmMm.Select(e => e.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")))).Should().Be(eixosEmMm);
        lida.Unidade.Should().Be(unidade);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("4,2 x")]
    [InlineData("x 4")]
    [InlineData("4,2 x abc")]
    [InlineData("4 x 5 x 6 x 7")]
    [InlineData("0")]
    [InlineData("0 x 2 x 3")]
    [InlineData("-4")]
    [InlineData("4,2,1")]
    [InlineData("1.234")]
    [InlineData("4;2")]
    [InlineData("4 cm x 18 mm")]
    [InlineData("200 cm")]
    [InlineData("4,2 polegadas")]
    [InlineData("11, 8")] // vírgula e espaço sem separador de eixo: 11,8 ou 11 e 8? O leitor não escolhe.
    [InlineData("4, 2 cm")]
    [InlineData("11 , 8")]
    [InlineData("11, 8, 6")]
    [InlineData("4,  2 por 1,8")]
    public void O_que_o_leitor_nao_entende_volta_nulo_nunca_um_palpite(string? digitado) =>
        LeitorDeMedidas.Ler(digitado).Should().BeNull($"\"{digitado}\" não é uma medida");

    [Theory]
    [InlineData("Ultrassonografia da tireoide", "lobo-direito lobo-esquerdo istmo")]
    [InlineData("ULTRASSONOGRAFIA DA TIREÓIDE COM DOPPLER", "lobo-direito lobo-esquerdo istmo")]
    [InlineData("US de próstata via abdominal", "prostata")]
    [InlineData("Ultrassonografia de rins e vias urinárias", "rim-direito parenquima-do-rim-direito rim-esquerdo parenquima-do-rim-esquerdo bexiga residuo-pos-miccional")]
    [InlineData("Ultrassom da bexiga com resíduo pós-miccional", "bexiga residuo-pos-miccional")]
    [InlineData("Ultrassonografia pélvica transvaginal", "utero ovario-direito ovario-esquerdo")]
    [InlineData("Ultrassonografia do útero e ovários", "utero ovario-direito ovario-esquerdo")]
    [InlineData("Laudo", "")]
    [InlineData("Primeiro exame do abdome", "")]
    [InlineData(null, "")]
    public void As_estruturas_prontas_vem_do_titulo_sem_acento_nem_caixa(string? titulo, string chaves) =>
        string.Join(' ', EstruturasDoLaudo.DoTitulo(titulo).Select(e => e.Chave)).Should().Be(chaves);

    [Fact]
    public void As_formulas_o_elipsoide_e_o_peso_da_prostata_com_uma_casa()
    {
        ContasDoLaudo.VolumeDoElipsoide(4.2m, 1.8m, 1.5m).Should().Be(5.9m, "0,523 × 4,2 × 1,8 × 1,5 = 5,93082");
        ContasDoLaudo.VolumeDoElipsoide(4.5m, 3.8m, 4.0m).Should().Be(35.8m, "0,523 × 68,4 = 35,7732");
        ContasDoLaudo.PesoPeloVolume(35.8m).Should().Be(37.6m, "35,8 × 1,05 = 37,59");
        ContasDoLaudo.VolumeDoElipsoide(10m, 8m, 7m).Should().Be(292.9m, "0,523 × 560 = 292,88");
    }

    [Fact]
    public void O_lobo_da_tireoide_mostra_a_formula_e_a_frase_de_laudo_em_cm_ou_em_mm()
    {
        var (calculada, erro) = FrasesDoLaudo.Calcular(LoboDireito, "4,2 x 1,8 x 1,5");
        erro.Should().BeNull();
        calculada!.Apoio.Should().Be("0,523 × 4,2 × 1,8 × 1,5 = 5,9 cm³");
        calculada.Frase.Should().Be("Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.");

        var emMm = FrasesDoLaudo.Calcular(LoboDireito, "42 x 18 x 15 mm").Calculada!;
        emMm.Medida.Volume.Should().Be(5.9m, "mm ou cm, a conta é a mesma");
        emMm.Apoio.Should().Be("0,523 × 4,2 × 1,8 × 1,5 = 5,9 cm³", "a fórmula sempre em cm");
        emMm.Frase.Should().Be("Lobo direito medindo 42 × 18 × 15 mm, com volume estimado de 5,9 cm³.", "a frase sai na unidade em que o médico escreveu");
    }

    [Fact]
    public void A_tireoide_soma_os_dois_lobos_e_sem_um_deles_nao_ha_total()
    {
        var tireoide = EstruturasDoLaudo.DoTitulo("Ultrassonografia da tireoide");
        var direito = Medida(tireoide[0], "4,2 x 1,8 x 1,5");
        var esquerdo = Medida(tireoide[1], "4,0 x 1,7 x 1,4");
        esquerdo.Volume.Should().Be(5.0m, "0,523 × 9,52 = 4,97896");
        FrasesDoLaudo.VolumeTotalDaTireoide([direito]).Should().BeNull();

        var total = FrasesDoLaudo.VolumeTotalDaTireoide([direito, esquerdo])!.Value;
        total.Apoio.Should().Be("Volume total: 5,9 + 5 = 10,9 cm³");
        total.Frase.Should().Be("Volume total estimado da tireoide de 10,9 cm³.");

        FrasesDoLaudo.Calcular(tireoide[2], "0,3").Calculada!.Frase.Should().Be("Istmo medindo 0,3 cm.", "o istmo não tem conta");
    }

    [Fact]
    public void Prostata_rins_bexiga_utero_e_nodulo_cada_um_com_a_frase_dele()
    {
        var prostata = FrasesDoLaudo.Calcular(EstruturasDoLaudo.DoTitulo("Ultrassonografia da próstata")[0], "4,5 x 3,8 x 4,0").Calculada!;
        prostata.Apoio.Should().Be("0,523 × 4,5 × 3,8 × 4 = 35,8 cm³ · 35,8 × 1,05 = 37,6 g");
        prostata.Frase.Should().Be("Próstata medindo 4,5 × 3,8 × 4 cm, com volume estimado de 35,8 cm³ e peso estimado de 37,6 g.");

        var urinario = EstruturasDoLaudo.DoTitulo("Ultrassonografia de rins e vias urinárias");
        FrasesDoLaudo.Calcular(urinario[0], "10,5").Calculada!.Frase.Should().Be("Rim direito medindo 10,5 cm de comprimento.");
        FrasesDoLaudo.Calcular(urinario[1], "15 mm").Calculada!.Frase.Should().Be("Parênquima do rim direito com espessura de 15 mm.");
        FrasesDoLaudo.Calcular(urinario[4], "10 x 8 x 7").Calculada!.Frase.Should().Be("Bexiga medindo 10 × 8 × 7 cm, com volume estimado de 292,9 mL.");
        FrasesDoLaudo.Calcular(urinario[5], "3 x 2 x 2").Calculada!.Frase.Should().Be("Resíduo pós-miccional medindo 3 × 2 × 2 cm, com volume estimado de 6,3 mL.");

        FrasesDoLaudo.Calcular(EstruturasDoLaudo.DoTitulo("Ultrassonografia pélvica")[1], "3,0 x 2,0 x 1,8").Calculada!.Frase
            .Should().Be("Ovário direito medindo 3 × 2 × 1,8 cm, com volume estimado de 5,6 cm³.");

        var nodulo = FrasesDoLaudo.Calcular(Nodulo, "8 x 11 x 6").Calculada!;
        (nodulo.Apoio, nodulo.Frase).Should().Be(("Maior eixo: 11 mm", "Nódulo medindo 8 × 11 × 6 mm, com maior eixo de 11 mm."));
        FrasesDoLaudo.Calcular(Nodulo, "0,8 cm").Calculada!.Frase.Should().Be("Nódulo medindo 0,8 cm.");
        EstruturasDoLaudo.Livre("  Cisto   simples do rim D ")!.Should().BeEquivalentTo(new { Chave = "cisto-simples-do-rim-d", Rotulo = "Cisto simples do rim D" });
        EstruturasDoLaudo.Livre("   ").Should().BeNull("medida sem nome não é medida");
    }

    [Fact]
    public void Em_branco_nao_e_erro_e_o_que_nao_serve_diz_o_que_fazer()
    {
        FrasesDoLaudo.Calcular(LoboDireito, "  ").Should().Be(((MedidaCalculada?)null, (string?)null));
        FrasesDoLaudo.Calcular(LoboDireito, "quatro").Should().Be(((MedidaCalculada?)null, (string?)FrasesDoLaudo.ErroDeLeitura));
        FrasesDoLaudo.Calcular(LoboDireito, "4,2 x 1,8").Erro.Should().Be("Informe os 3 eixos: 4,2 x 1,8 x 1,5.", "volume pede os 3 eixos: o sistema não completa");
        FrasesDoLaudo.Calcular(EstruturasDoLaudo.DoTitulo("Rins")[0], "10 x 5").Erro.Should().Be("Aqui vai uma medida só: 10,5.");
    }

    [Fact]
    public void A_comparacao_mostra_antes_hoje_a_diferenca_e_o_percentual_sem_adjetivo()
    {
        var anterior = new LaudoAnterior(Guid.NewGuid(), new DateOnly(2026, 3, 3), [Medida(Nodulo, "8 mm"), Medida(LoboDireito, "4,0 x 1,7 x 1,4")]);

        var nodulo = FrasesDoLaudo.Comparar(Medida(Nodulo, "11 mm"), [anterior])!;
        (nodulo.Antes, nodulo.Hoje, nodulo.Diferenca, nodulo.Percentual).Should().Be(("8 mm", "11 mm", "+3 mm", "+38%"), "3 ÷ 8 = 37,5%, meio para cima");
        nodulo.Linha.Should().Be("Nódulo: 8 mm em 03/2026 → 11 mm hoje (+3 mm, +38%)");
        nodulo.Frase.Should().Be("Em comparação com o exame de 03/03/2026, nódulo: 8 mm antes e 11 mm hoje (+3 mm, +38%).");

        var lobo = FrasesDoLaudo.Comparar(Medida(LoboDireito, "4,2 x 1,8 x 1,5"), [anterior])!;
        lobo.Linha.Should().Be("Lobo direito: 5 cm³ em 03/2026 → 5,9 cm³ hoje (+0,9 cm³, +18%)", "estrutura com volume compara o volume");
        lobo.Frase.Should().Be("Em comparação com o exame de 03/03/2026, lobo direito: volume estimado de 5 cm³ antes e 5,9 cm³ hoje (+0,9 cm³, +18%).");

        var menor = FrasesDoLaudo.Comparar(Medida(Nodulo, "0,6 cm"), [anterior])!;
        menor.Linha.Should().Be("Nódulo: 0,8 cm em 03/2026 → 0,6 cm hoje (-0,2 cm, -25%)", "a unidade é a de hoje");
        FrasesDoLaudo.Comparar(Medida(Nodulo, "8"), [anterior])!.Linha.Should().EndWith("(0 mm, 0%)");

        foreach (var palavra in new[] { "aument", "cresc", "reduz", "diminu", "suspeit", "normal", "benign", "malign", "recomend", "suger" })
        {
            (nodulo.Frase + lobo.Frase + menor.Frase).Should().NotContainEquivalentOf(palavra, "a frase é neutra: valor e diferença, sem classificar (RDC 657)");
        }
    }

    [Fact]
    public void Estrutura_sem_par_nao_compara_e_vale_o_laudo_mais_recente_que_a_tem()
    {
        var antigo = new LaudoAnterior(Guid.NewGuid(), new DateOnly(2025, 9, 10), [Medida(Nodulo, "5 mm")]);
        var recente = new LaudoAnterior(Guid.NewGuid(), new DateOnly(2026, 3, 3), [Medida(Nodulo, "8 mm")]);
        var soOLobo = new LaudoAnterior(Guid.NewGuid(), new DateOnly(2026, 6, 1), [Medida(LoboDireito, "4,0 x 1,7 x 1,4")]);

        FrasesDoLaudo.Comparar(Medida(EstruturasDoLaudo.Livre("Cisto")!, "11 mm"), [soOLobo, recente, antigo]).Should().BeNull("o cisto não foi medido antes");
        FrasesDoLaudo.Comparar(Medida(Nodulo, "11 mm"), []).Should().BeNull();
        FrasesDoLaudo.Comparar(Medida(Nodulo, "11 mm"), null).Should().BeNull();
        FrasesDoLaudo.Comparar(Medida(Nodulo, "11 mm"), [antigo, soOLobo, recente])!.DataAnterior.Should().Be(new DateOnly(2026, 3, 3), "o mais recente que tem o nódulo");
    }

    [Theory]
    [InlineData("Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³. Nódulo medindo 8 mm.", "lobo-direito;nodulo")]
    [InlineData("LOBO DIREITO medindo\n4,2 × 1,8 × 1,5 cm.", "lobo-direito")] // a frase editável: caixa e quebra de linha não mudam a medida
    [InlineData("Lobo direito medindo 4,2 × 1,8 × 1,5 cm.", "lobo-direito")] // o nódulo não foi inserido
    [InlineData("Lobo direito medindo 4,5 × 1,8 × 1,5 cm. Nódulo medindo 8 mm.", "nodulo")] // o lobo foi alterado no texto
    [InlineData("Lobo direito medindo 14,2 × 1,8 × 1,5 cm. Nódulo medindo 18 mm.", "")] // outro número que termina igual não vale
    [InlineData("Lobo direito de aspecto habitual. Nódulo medindo 8 mm³.", "")]
    [InlineData("Medindo 4,2 × 1,8 × 1,5 cm e 8 mm.", "")] // sem o nome da estrutura, o texto não diz de quem é a medida
    [InlineData("", "")]
    [InlineData(null, "")]
    public void So_fica_guardada_a_medida_que_o_texto_final_do_laudo_traz(string? texto, string chaves)
    {
        var medidas = new[] { Medida(LoboDireito, "4,2 x 1,8 x 1,5"), Medida(Nodulo, "8 mm") };
        MedidasGuardadas.QueEstaoNoTexto(medidas, texto).Select(m => m.Chave).Should().Equal(chaves.Split(';', StringSplitOptions.RemoveEmptyEntries));
        MedidasGuardadas.QueEstaoNoTexto(null, texto).Should().BeEmpty();
    }

    [Fact]
    public void As_medidas_guardadas_vao_e_voltam_do_JSON_e_o_que_nao_e_medida_fica_de_fora()
    {
        var medidas = new[] { Medida(LoboDireito, "4,2 x 1,8 x 1,5"), Medida(Nodulo, "8 mm") };
        var json = MedidasGuardadas.ParaJson(medidas)!;
        json.Should().Contain("\"chave\":\"lobo-direito\"").And.Contain("\"eixosMm\":[42,18,15]").And.Contain("\"unidade\":\"cm\"");

        var lidas = MedidasGuardadas.DoJson(json);
        lidas.Should().BeEquivalentTo(medidas, o => o.WithStrictOrdering());
        lidas[0].Volume.Should().Be(5.9m, "a conta se refaz do que foi guardado");
        FrasesDoLaudo.ParaOCampo(lidas[0]).Should().Be("4,2 x 1,8 x 1,5 cm", "o campo reabre como o médico escreveu");

        MedidasGuardadas.ParaJson(null).Should().BeNull();
        MedidasGuardadas.ParaJson([]).Should().BeNull("sem medida, a coluna fica nula");
        MedidasGuardadas.ParaJson([new MedidaDoLaudo("nodulo", "Nódulo", ContaDaMedida.MaiorEixo, [0m], "mm"), new MedidaDoLaudo("", "x", ContaDaMedida.Eixos, [5m], "mm"),
            new MedidaDoLaudo("nodulo", "Nódulo", ContaDaMedida.MaiorEixo, [1m, 2m, 3m, 4m], "mm"), new MedidaDoLaudo("Com Espaço", "x", ContaDaMedida.Eixos, [5m], "mm")])
            .Should().BeNull("eixo zero, sem chave, 4 eixos ou chave fora do padrão: nada disso é guardado");
        MedidasGuardadas.ParaJson([Medida(Nodulo, "8 mm"), Medida(Nodulo, "11 mm")]).Should().BeNull("dois \"Nódulo\": não se sabe qual é qual; nenhum é guardado");
        MedidasGuardadas.DoJson(MedidasGuardadas.ParaJson([Medida(Nodulo, "8 mm"), Medida(LoboDireito, "4,2 x 1,8 x 1,5"), Medida(Nodulo, "11 mm")]))
            .Select(m => m.Chave).Should().Equal("lobo-direito");
        MedidasGuardadas.DoJson("isto não é JSON").Should().BeEmpty();
        MedidasGuardadas.DoJson("[{\"chave\":\"nodulo\",\"rotulo\":\"Nódulo\",\"conta\":99,\"eixosMm\":[8],\"unidade\":\"mm\"}]").Should().BeEmpty("conta desconhecida");
        MedidasGuardadas.DoJson(null).Should().BeEmpty();
    }
}
