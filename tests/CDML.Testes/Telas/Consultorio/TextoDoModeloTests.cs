using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>Nenhuma chave {xxx} em tela (dono, 27/11/2026): o modelo escrito para o paciente e as etiquetas de Meus modelos.</summary>
public sealed class TextoDoModeloTests
{
    private static readonly Dictionary<string, string?> Helena = new(StringComparer.OrdinalIgnoreCase)
    {
        ["nome"] = "Helena Prado Nunes", ["idade"] = "41 anos", ["cpf"] = "701.314.015-56", ["endereco"] = null, ["profissional"] = "Dra. Lívia Moraes",
    };

    [Fact]
    public void O_modelo_sai_com_os_dados_e_o_que_falta_sai_do_texto_para_a_lista()
    {
        var p = TextoDoModelo.ParaOPaciente("Declaro que {nome}, {idade}, CPF {cpf}, residente em {endereço}, está em acompanhamento.", Helena);
        p.Texto.Should().Be("Declaro que Helena Prado Nunes, 41 anos, CPF 701.314.015-56, residente em, está em acompanhamento.");
        p.Texto.Should().NotContain("{").And.NotContain("[falta");
        p.Faltando.Should().ContainSingle().Which.Should().Be("Endereço");
    }

    [Fact]
    public void Chave_antiga_e_etiqueta_valem_e_chave_desconhecida_some()
    {
        TextoDoModelo.ParaOPaciente("Paciente {paciente}, [Nome do paciente]. Atende {profissional}. {xyz}", Helena).Texto
            .Should().Be("Paciente Helena Prado Nunes, Helena Prado Nunes. Atende Dra. Lívia Moraes.");
    }

    [Fact]
    public void Meus_modelos_mostram_etiqueta_e_guardam_a_chave()
    {
        var tela = TextoDoModelo.ParaEditar("Que {paciente}, CPF {cpf}, em {endereço}. Texto [entre colchetes] do médico.");
        tela.Should().Be("Que [Nome do paciente], CPF [CPF], em [Endereço]. Texto [entre colchetes] do médico.");
        TextoDoModelo.ParaGuardar(tela).Should().Be("Que {nome}, CPF {cpf}, em {endereco}. Texto [entre colchetes] do médico.");
    }
}
