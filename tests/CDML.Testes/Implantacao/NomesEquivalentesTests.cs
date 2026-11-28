using CDML.Aplicacao.Implantacao;
using FluentAssertions;

namespace CDML.Testes.Implantacao;

/// <summary>
/// v91 (dono): a regra de nomes equivalentes da carga das tabelas. A planilha da clínica escreve a profissão ("Dermatologista") e o
/// cadastro guarda a área ("Dermatologia"); maiúsculas, acentos e "de/da/do" não contam. O que é diferente continua diferente.
/// </summary>
public class NomesEquivalentesTests
{
    [Theory]
    [InlineData("Dermatologista", "Dermatologia")]
    [InlineData("Clínico geral", "Clínica geral")]
    [InlineData("CLINICO GERAL", "clínica  geral")]
    [InlineData("Psiquiatra", "Psiquiatria")]
    [InlineData("Pediatra", "Pediatria")]
    [InlineData("Alergista", "Alergologia")]
    [InlineData("Neuropsicólogo", "Neuropsicologia")]
    [InlineData("Neuropsicopedagoga", "Neuropsicopedagogia")]
    [InlineData("Massoterapeuta", "Massoterapia")]
    [InlineData("Ginecologista", "Ginecologia")]
    [InlineData("Urologista", "Urologia")]
    [InlineData("USG mama", "usg  Mama")]
    [InlineData("Sessão de psicologia", "Sessao psicologia")]
    public void Sao_o_mesmo_nome(string planilha, string cadastro) => NomesEquivalentes.Iguais(planilha, cadastro).Should().BeTrue();

    [Theory]
    [InlineData("Pediatria", "Neuropediatria")]
    [InlineData("Psicologia", "Psiquiatria")]
    [InlineData("Urologia", "Neurologia")]
    [InlineData("Cardiologia", "Angiologia")]
    [InlineData("Consulta ginecológica sem PV", "Consulta ginecológica com PV")]
    [InlineData("USG mama", "USG mama e axila")]
    [InlineData("Dermatologia", "Dermatologia estética")]
    [InlineData("", "")]
    public void Continuam_diferentes(string a, string b) => NomesEquivalentes.Iguais(a, b).Should().BeFalse();
}
