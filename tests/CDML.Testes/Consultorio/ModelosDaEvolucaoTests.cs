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
}
