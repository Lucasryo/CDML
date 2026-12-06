using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Aplicacao.Consultorio.Modelos;
using CDML.Dominio.Consultorio;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// As regras do modelo da evolução (dono, 06/12/2026; docs/decisoes/modelos-de-evolucao.md), sem banco: o nome repetido, o nome
/// do paciente que vira lacuna ao salvar, a chave antiga que vira o dado (ou lacuna) ao usar, e as lacunas que o F2 percorre e a
/// conferência avisa ao assinar. Dados fictícios.
/// </summary>
public class ModelosDaEvolucaoTests
{
    [Theory]
    [InlineData("Retorno de lombalgia", "retorno de lombalgia", true)]
    [InlineData("Revisão  pós-operatória", "revisao pos-operatoria", true)]
    [InlineData(" Consulta ", "Consulta", true)]
    [InlineData("Consulta de rotina", "Consulta", false)]
    [InlineData(null, "", true)]
    public void O_mesmo_nome_ignora_maiuscula_acento_e_espacos(string? a, string? b, bool igual) =>
        ModelosDaEvolucao.MesmoNome(a, b).Should().Be(igual);

    [Fact]
    public void Ao_salvar_o_nome_completo_do_paciente_vira_lacuna_sem_mexer_no_resto()
    {
        var (texto, tirados) = ModelosDaEvolucao.SemOPaciente(
            "Paciente Lívia Exemplo Prado refere dor lombar. LIVIA EXEMPLO PRADO nega febre. Lívia segue em fisioterapia.", ["Lívia Exemplo Prado", null]);

        texto.Should().Be("Paciente ___ refere dor lombar. ___ nega febre. Lívia segue em fisioterapia.",
            "só o nome COMPLETO sai (o primeiro nome sozinho pode ser outra palavra); sem diferença de maiúscula e acento");
        tirados.Should().Be(2);
    }

    [Fact]
    public void Ao_salvar_o_nome_social_tambem_sai_e_a_chave_antiga_some()
    {
        var (texto, tirados) = ModelosDaEvolucao.SemOPaciente("Nome social: Duda Exemplo Lins. Data {data}. Texto {meu campo}.", ["Eduarda Exemplo Lins", "Duda Exemplo Lins"]);
        texto.Should().Be("Nome social: ___. Data. Texto {meu campo}.", "a chave conhecida não volta a ser gravada; a desconhecida é texto do autor");
        tirados.Should().Be(1);
    }

    [Fact]
    public void Nome_de_uma_palavra_so_nao_sai_e_palavra_maior_nao_e_cortada()
    {
        ModelosDaEvolucao.SemOPaciente("Ana relata melhora. Anamnese sem novidades.", ["Ana"]).Texto.Should().Be("Ana relata melhora. Anamnese sem novidades.");
        ModelosDaEvolucao.SemOPaciente("Rosa Lima Exemplos chegou.", ["Rosa Lima Exemplo"]).Texto.Should().Be("Rosa Lima Exemplos chegou.");
    }

    [Fact]
    public void Ao_usar_a_chave_antiga_vira_o_dado_e_o_que_o_sistema_nao_sabe_vira_lacuna()
    {
        var valores = new Dictionary<string, string?>
        {
            [MarcadoresDoDocumento.Nome] = "Lívia Exemplo Prado", [MarcadoresDoDocumento.Idade] = "36 anos", [MarcadoresDoDocumento.Sexo] = null,
            [MarcadoresDoDocumento.Convenio] = "Particular", [MarcadoresDoDocumento.Profissional] = "Dra. Ana Exemplo",
        };

        var texto = ModelosDaEvolucao.ParaUsar("{paciente}, {idade}, sexo {sexo}, {CONVÊNIO}. Atendida por {profissional} em {data}. Meta {meta do mês}.", valores);

        texto.Should().Be("Lívia Exemplo Prado, 36 anos, sexo ___, Particular. Atendida por Dra. Ana Exemplo em ___. Meta {meta do mês}.",
            "o que o sistema sabe entra; o que não sabe fica marcado como lacuna (nunca palpite, nunca chave crua); o desconhecido fica");
        ModelosDaEvolucao.QuantasLacunas(texto).Should().Be(2);
    }

    [Fact]
    public void Modelo_sem_chave_volta_como_esta()
    {
        ModelosDaEvolucao.ParaUsar("PA: ___ mmHg", new Dictionary<string, string?>()).Should().Be("PA: ___ mmHg");
        ModelosDaEvolucao.ParaUsar(null, new Dictionary<string, string?>()).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "1 lacuna a completar")]
    [InlineData(3, "3 lacunas a completar")]
    public void A_frase_das_lacunas(int quantas, string? frase) => ModelosDaEvolucao.FraseDasLacunas(quantas).Should().Be(frase);

    [Fact]
    public void As_lacunas_tem_a_posicao_no_texto_para_o_F2()
    {
        const string texto = "Queixa: ___\nPA: _____ mmHg\nConduta: [ ]";
        ConferenciaAntesDeAssinar.Lacunas(texto).Should().Equal((8, 3), (16, 5), (36, 3));
        ConferenciaAntesDeAssinar.Lacunas(null).Should().BeEmpty();
        ConferenciaAntesDeAssinar.Lacunas("Exame físico sem alterações.").Should().BeEmpty();
    }

    [Fact]
    public void Ao_assinar_a_lacuna_que_sobrou_vira_aviso_e_a_completada_nao()
    {
        var hoje = new DateOnly(2026, 12, 6);
        var comLacuna = ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, "Queixa: dor lombar\nPA: ___ mmHg", "Lívia Exemplo Prado", hoje,
            VeioDeCopiaOuModelo: true));
        comLacuna.Should().ContainSingle(a => a.Regra == RegraDaConferencia.ModeloSemPreencher).Which.Trecho.Should().Be("PA: ___ mmHg");

        ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, "Queixa: dor lombar\nPA: 120/80 mmHg", "Lívia Exemplo Prado", hoje,
            VeioDeCopiaOuModelo: true)).Should().NotContain(a => a.Regra == RegraDaConferencia.ModeloSemPreencher);
    }

    private static readonly DateOnly Hoje6 = new(2026, 12, 6);

    private static SinaisDoAtendimento Medidos(DateOnly? dia, int? glicemia = null, DateOnly? diaDaGlicemia = null) =>
        new(dia, new SinaisVitais(130, 84, 72, 36.5m, 98, 73.1m, 170), diaDaGlicemia, glicemia);

    [Theory]
    [InlineData("PA: ___ mmHg", "PA: 130/84 mmHg")]
    [InlineData("PA ___ mmHg", "PA 130/84 mmHg")]
    [InlineData("pressão arterial: ___", "pressão arterial: 130/84")]
    [InlineData("PRESSAO = ___", "PRESSAO = 130/84")]
    [InlineData("FC: ___ bpm · Pulso: ___", "FC: 72 bpm · Pulso: 72")]
    [InlineData("Frequência cardíaca: _____ bpm", "Frequência cardíaca: 72 bpm")]
    [InlineData("Temp.: ___ °C", "Temp.: 36,5 °C")]
    [InlineData("Temperatura ___", "Temperatura 36,5")]
    [InlineData("SpO2: ___% · Sat: ___ · Saturação: ___", "SpO2: 98% · Sat: 98 · Saturação: 98")]
    [InlineData("Peso: ___ kg · Altura: ___ cm · IMC: ___", "Peso: 73,1 kg · Altura: 170 cm · IMC: 25,3")]
    public void Ao_usar_a_lacuna_do_sinal_recebe_o_medido_hoje_no_formato_do_sistema(string modelo, string esperado)
    {
        var (texto, preenchidas) = ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, Medidos(Hoje6), Hoje6);
        texto.Should().Be(esperado, "com ou sem dois-pontos, com a unidade depois, sem diferença de acento e maiúscula");
        preenchidas.Should().BeGreaterThan(0);
    }

    [Fact]
    public void So_a_lacuna_colada_no_rotulo_e_so_rotulo_de_palavra_inteira()
    {
        const string modelo = "Capa: ___\nQueixa: ___\nPA: ___ mmHg\nConduta: ___\nFR: ___ irpm\nDor: ___/10";
        var (texto, preenchidas) = ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, Medidos(Hoje6), Hoje6);
        texto.Should().Be("Capa: ___\nQueixa: ___\nPA: 130/84 mmHg\nConduta: ___\nFR: ___ irpm\nDor: ___/10",
            "\"Capa\" não é PA; FR e dor o atendimento não registra: ficam lacuna");
        preenchidas.Should().Be(1);
        ModelosDaEvolucao.QuantasLacunas(texto).Should().Be(5);
    }

    [Fact]
    public void Nada_medido_ou_medido_em_outro_dia_continua_lacuna()
    {
        const string modelo = "PA: ___ mmHg · Glicemia: ___ mg/dL";
        ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, SinaisDoAtendimento.Nenhum, Hoje6).Should().Be((modelo, 0));
        ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, new SinaisDoAtendimento(Hoje6, SinaisVitais.Nenhum), Hoje6).Should().Be((modelo, 0));
        ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, Medidos(Hoje6.AddDays(-1), 104, Hoje6.AddDays(-1)), Hoje6).Should().Be((modelo, 0),
            "o valor de ontem seria palpite");
        ModelosDaEvolucao.ComOsSinaisDeHoje(modelo, Medidos(Hoje6.AddDays(-1), 104, Hoje6), Hoje6)
            .Should().Be(("PA: ___ mmHg · Glicemia: 104 mg/dL", 1), "cada medida vale pelo próprio dia");
        ModelosDaEvolucao.ComOsSinaisDeHoje(null, Medidos(Hoje6), Hoje6).Should().Be((string.Empty, 0));
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(0, 4, "4 lacunas a completar")]
    [InlineData(1, 0, "1 preenchida com os sinais de hoje")]
    [InlineData(2, 4, "2 preenchidas com os sinais de hoje · 4 lacunas a completar")]
    public void A_frase_do_uso(int preenchidas, int lacunas, string? frase) => ModelosDaEvolucao.FraseDoUso(preenchidas, lacunas).Should().Be(frase);
}
