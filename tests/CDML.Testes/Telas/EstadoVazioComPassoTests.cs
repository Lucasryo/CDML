using Bunit;
using CDML.Web.Design;
using FluentAssertions;

namespace CDML.Testes.Telas;

/// <summary>
/// v113, "a tela vazia ensina o próximo passo": o vazio cujo conserto fica em outra tela leva até lá com UM botão; quem não
/// pode abrir a tela de destino fica só com a frase. Sem Passo, o vazio é o de sempre.
/// </summary>
public class EstadoVazioComPassoTests : ContextoDasTelas
{
    private IRenderedComponent<EstadoVazio> Vazio(string? passo, string? href) => RenderComponent<EstadoVazio>(p => p
        .Add(x => x.Titulo, "Nenhum horário bloqueado").Add(x => x.Texto, "Férias ou congresso: bloqueie pela Agenda.")
        .Add(x => x.Passo, passo).Add(x => x.PassoHref, href));

    [Fact]
    public void Com_passo_o_vazio_traz_um_botao_que_leva_a_tela()
    {
        VerComoMaster();
        var botao = Vazio("Abrir a Agenda", "recepcao/agenda").Find("[data-acao=proximo-passo]");

        botao.TagName.Should().Be("A");
        botao.GetAttribute("href").Should().Be("recepcao/agenda");
        botao.TextContent.Trim().Should().Be("Abrir a Agenda");
        botao.ClassList.Should().Contain("botao--secundario", "o próximo passo não disputa com o botão principal da tela");
    }

    [Fact]
    public void Prova_negativa_com_a_tela_de_destino_desligada_em_O_que_a_clinica_usa_fica_so_com_a_frase()
    {
        VerComoMaster();
        var chave = CDML.Web.Moldura.RotasDosRecursos.ChaveDa("recepcao/agenda");
        chave.Should().NotBeNull("a Agenda é tela de um recurso do catálogo");

        IRenderedComponent<EstadoVazio> Com(string desligado) => RenderComponent<EstadoVazio>(p => p
            .AddCascadingValue<IReadOnlySet<string>>("RecursosDesligados", new HashSet<string> { desligado })
            .Add(x => x.Titulo, "Nenhum horário bloqueado").Add(x => x.Texto, "Férias ou congresso: bloqueie pela Agenda.")
            .Add(x => x.Passo, "Abrir a Agenda").Add(x => x.PassoHref, "recepcao/agenda"));

        var vazio = Com(chave!);
        vazio.FindAll("[data-acao=proximo-passo]").Should().BeEmpty("o botão não leva a uma tela desligada");
        vazio.Find("p").TextContent.Should().Contain("bloqueie pela Agenda", "a frase continua");
        Com("outro-recurso-qualquer").FindAll("[data-acao=proximo-passo]").Should().HaveCount(1, "outro recurso desligado não tira o botão");
    }

    [Fact]
    public void Sem_passo_o_vazio_e_o_de_sempre()
    {
        VerComoMaster();
        Vazio(null, null).FindAll("[data-acao=proximo-passo], .linha").Should().BeEmpty();
        Vazio("Abrir a Agenda", null).FindAll("[data-acao=proximo-passo]").Should().BeEmpty("sem endereço não há botão");
    }

    [Fact]
    public void Prova_negativa_quem_nao_pode_abrir_a_tela_de_destino_fica_so_com_a_frase()
    {
        VerComoProfissional();   // o profissional de saúde não abre Configuração › Equipe
        var vazio = Vazio("Abrir a Equipe", "configuracao/equipe");

        vazio.FindAll("[data-acao=proximo-passo]").Should().BeEmpty();
        vazio.Find("p").TextContent.Should().Contain("bloqueie pela Agenda", "a frase continua");
    }

    [Fact]
    public void Endereco_que_nao_e_tela_do_sistema_nao_vira_botao()
    {
        VerComoMaster();
        Vazio("Abrir", "tela/que-nao-existe").FindAll("[data-acao=proximo-passo]").Should().BeEmpty();
    }

    [Theory]
    [InlineData("configuracao/equipe")]
    [InlineData("recepcao/agenda")]
    [InlineData("pacotes")]
    [InlineData("configuracao/convenios")]
    [InlineData("consultorio/documentos")]
    public void Os_enderecos_usados_nas_telas_existem(string endereco)
    {
        VerComoMaster();
        Vazio("Abrir", endereco).FindAll("[data-acao=proximo-passo]").Should().ContainSingle($"{endereco} é uma tela do sistema que o Master abre");
    }
}
