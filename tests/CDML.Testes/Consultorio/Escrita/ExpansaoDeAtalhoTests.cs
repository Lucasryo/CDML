using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Escrita;

/// <summary>
/// Os atalhos de texto (v111): a regra da expansão em tabela (o que expande e, principalmente, o que NÃO expande), a forma do
/// atalho e os limites. A regra é do domínio (ExpansaoDeAtalho); a tela e o JS só a chamam.
/// </summary>
public class ExpansaoDeAtalhoTests
{
    private static readonly Dictionary<string, string> Atalhos = new(StringComparer.Ordinal)
    {
        [";normal"] = "Exame físico sem alterações.",
        [";pa"] = "PA aferida sentada.",
    };

    [Theory]
    // Expande: o atalho é a palavra inteira antes do espaço ou do Enter recém-dados.
    [InlineData(";normal ", false, "Exame físico sem alterações. ")]
    [InlineData(";normal\n", false, "Exame físico sem alterações.\n")]
    [InlineData("Ao exame: ;normal ", false, "Ao exame: Exame físico sem alterações. ")]
    [InlineData("Linha um.\n;pa ", false, "Linha um.\nPA aferida sentada. ")]
    [InlineData(";NORMAL ", false, "Exame físico sem alterações. ")]
    // O ditado (sem tecla): o atalho no fim do que entrou vale sem espaço depois.
    [InlineData("Ao exame ;normal", true, "Ao exame Exame físico sem alterações.")]
    [InlineData("Ao exame ;normal ", true, "Ao exame Exame físico sem alterações. ")]
    // NÃO expande.
    [InlineData(";normal", false, null)] // ainda digitando: sem espaço nem Enter
    [InlineData("exame;normal ", false, null)] // dentro de palavra
    [InlineData("a;normal ", false, null)]
    [InlineData(";normal. ", false, null)] // pontuação colada
    [InlineData("(;normal) ", false, null)]
    [InlineData(";normalizado ", false, null)] // outro nome
    [InlineData(";norma ", false, null)]
    [InlineData("normal ", false, null)] // sem o sinal não é atalho
    [InlineData(";normal  ", false, null)] // o espaço anterior já passou: só o recém-dado dispara
    [InlineData("; normal ", false, null)]
    [InlineData(";desconhecido ", false, null)]
    [InlineData(";normal\t", false, null)]
    [InlineData("exame;normal", true, null)] // ditado, dentro de palavra
    [InlineData("", false, null)]
    [InlineData(" ", false, null)]
    [InlineData("; ", false, null)]
    public void A_expansao_em_tabela(string antes, bool semTecla, string? esperado) =>
        ExpansaoDeAtalho.Expandir(antes, Atalhos, semTecla).Should().Be(esperado);

    [Fact]
    public void Sem_atalhos_nada_expande()
    {
        ExpansaoDeAtalho.Expandir(";normal ", new Dictionary<string, string>()).Should().BeNull();
        ExpansaoDeAtalho.Expandir(";normal ", null).Should().BeNull();
        ExpansaoDeAtalho.Expandir(null, Atalhos).Should().BeNull();
    }

    [Theory]
    [InlineData("normal", ";normal")]
    [InlineData(";Normal", ";normal")]
    [InlineData("  ;pa-ok  ", ";pa-ok")]
    [InlineData(";exame_2", ";exame_2")]
    [InlineData(";são", ";são")]
    public void A_forma_do_atalho_ganha_o_sinal_e_fica_em_minusculas(string digitado, string forma) =>
        AtalhoDeTexto.Normalizar(digitado).Should().Be(forma);

    [Theory]
    [InlineData("")]
    [InlineData(";")]
    [InlineData("dois nomes")]
    [InlineData(";a.b")]
    [InlineData(";;normal")]
    [InlineData(";um-atalho-comprido-demais-para-valer")]
    public void Atalho_fora_da_forma_e_recusado_no_campo(string digitado) =>
        FluentActions.Invoking(() => AtalhoDeTexto.Normalizar(digitado)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("atalho");

    [Fact]
    public void O_texto_e_puro_tem_limite_e_os_erros_vem_todos_de_uma_vez()
    {
        var agora = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        var a = AtalhoDeTexto.Criar(Guid.NewGuid(), "normal", "  Linha um.\r\nLinha dois.  ", agora);
        (a.Atalho, a.Texto).Should().Be((";normal", "Linha um.\nLinha dois."));

        FluentActions.Invoking(() => a.Alterar(";normal", new string('a', AtalhoDeTexto.TextoMaximo + 1), agora)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("texto");
        FluentActions.Invoking(() => a.Alterar(";normal", "Paciente {nome} bem.", agora)).Should().Throw<RegraVioladaException>().WithMessage("*texto puro*");
        FluentActions.Invoking(() => a.Alterar("dois nomes", " ", agora)).Should().Throw<RegrasVioladasException>()
            .Which.Erros.Select(e => e.Campo).Should().Equal("atalho", "texto");
        (a.Atalho, a.Texto).Should().Be((";normal", "Linha um.\nLinha dois."), "a recusa não muda nada");
        a.Alterar(";ok", new string('a', AtalhoDeTexto.TextoMaximo), agora);
        a.Texto.Should().HaveLength(AtalhoDeTexto.TextoMaximo);
    }

    [Fact]
    public void A_busca_da_lista_acha_no_atalho_e_no_texto_sem_acento_nem_caixa()
    {
        AtalhoNaTela[] lista = [new(Guid.NewGuid(), ";normal", "Exame físico sem alterações."), new(Guid.NewGuid(), ";alta", "Alta com orientações.")];
        ServicoDaEscrita.Filtrar(lista, "FISICO").Select(a => a.Atalho).Should().Equal(";normal");
        ServicoDaEscrita.Filtrar(lista, "alt").Select(a => a.Atalho).Should().Equal(";alta", ";normal");
        ServicoDaEscrita.Filtrar(lista, null).Should().HaveCount(2);
        ServicoDaEscrita.Filtrar(lista, "xyz").Should().BeEmpty();
    }
}
