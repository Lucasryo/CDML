using Bunit;
using CDML.Web.Contratos;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Testes.Telas;

/// <summary>
/// As peças que a limpeza do design antigo deixou na linguagem da v6 (docs/decisoes/design-system-v6.md, "Nada do design
/// antigo"): a escolha em formulário, o selo do prazo, os três estados, o cabeçalho de um registro aberto e o Esc do modal.
/// </summary>
public class DesenhoUnicoV6Tests : ContextoDasTelas
{
    private static readonly IReadOnlyList<Opcao> Pacientes = [new("1", "Ana Paula Ferreira"), new("2", "Bruno Lima"), new("3", "Bianca Reis")];

    [Fact]
    public void Escolha_em_formulario_vazia_fica_tracejada_e_escolhida_vira_caixa_comum()
    {
        var vazia = RenderComponent<MenuDeChip>(p => p.Add(x => x.Campo, true).Add(x => x.Id, "e-paciente").Add(x => x.Rotulo, "Paciente")
            .Add(x => x.Opcoes, Pacientes).Add(x => x.Vazio, "Escolha o paciente"));
        var botao = vazia.Find("#e-paciente");
        botao.ClassList.Should().Contain("escolha").And.Contain("escolha--vazia").And.NotContain("campo-frase", "no formulário não é o chip da frase");
        botao.TextContent.Trim().Should().Be("Escolha o paciente");
        botao.GetAttribute("aria-label").Should().Be("Paciente: não escolhido");

        var escolhida = RenderComponent<MenuDeChip>(p => p.Add(x => x.Campo, true).Add(x => x.Id, "e-paciente").Add(x => x.Rotulo, "Paciente")
            .Add(x => x.Opcoes, Pacientes).Add(x => x.Valor, "2"));
        escolhida.Find("#e-paciente").ClassList.Should().NotContain("escolha--vazia");
        escolhida.Find("#e-paciente").TextContent.Trim().Should().Be("Bruno Lima");

        var comErro = RenderComponent<MenuDeChip>(p => p.Add(x => x.Campo, true).Add(x => x.Id, "e-paciente").Add(x => x.Rotulo, "Paciente")
            .Add(x => x.Opcoes, Pacientes).Add(x => x.Erro, true));
        comErro.Find("#e-paciente").ClassList.Should().Contain("escolha--erro");
        comErro.Find("#e-paciente").GetAttribute("aria-invalid").Should().Be("true");
    }

    [Fact]
    public void Digitar_com_a_lista_aberta_leva_a_opcao_que_comeca_com_o_digitado_e_Enter_escolhe()
    {
        string? escolhido = null;
        var c = RenderComponent<MenuDeChip>(p => p.Add(x => x.Campo, true).Add(x => x.Id, "e-paciente").Add(x => x.Rotulo, "Paciente")
            .Add(x => x.Opcoes, Pacientes).Add(x => x.ValorChanged, v => escolhido = v));
        c.Find("#e-paciente").Click();
        var lista = c.Find("[role=listbox]");

        lista.KeyDown(new KeyboardEventArgs { Key = "b" });
        c.Find("[role=listbox]").GetAttribute("aria-activedescendant").Should().Be("e-paciente-op-1", "a primeira que começa com b");
        c.Find("[role=listbox]").KeyDown(new KeyboardEventArgs { Key = "i" });
        c.Find("[role=listbox]").GetAttribute("aria-activedescendant").Should().Be("e-paciente-op-2", "\"bi\" leva à Bianca");
        c.Find("[role=listbox]").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        escolhido.Should().Be("3");
        c.FindAll("[role=listbox]").Should().BeEmpty("escolher fecha a lista");
    }

    [Theory]
    [InlineData(-3, SituacaoDoTitulo.EmAberto, "há 3 dias", "selo--erro")]
    [InlineData(0, SituacaoDoTitulo.EmAberto, "hoje", "selo--atencao")]
    [InlineData(1, SituacaoDoTitulo.EmAberto, "amanhã", null)]
    [InlineData(-1, SituacaoDoTitulo.Recebido, "recebido", "selo--sucesso")]
    public void Prazo_do_titulo_e_selo_em_tinta_leve(int dias, SituacaoDoTitulo situacao, string texto, string? tom)
    {
        var hoje = new DateOnly(2026, 11, 15);
        var c = RenderComponent<ChipDePrazo>(p => p.Add(x => x.Hoje, hoje).Add(x => x.Vencimento, hoje.AddDays(dias)).Add(x => x.Situacao, situacao));

        var selo = c.Find("span");
        selo.TextContent.Should().Be(texto);
        selo.ClassList.Should().Contain("selo").And.NotContain("chip-prazo", "o chip da v5 saiu");
        if (tom is null) selo.ClassList.Should().HaveCount(1, "a vencer é o selo neutro");
        else selo.ClassList.Should().Contain(tom);
    }

    [Fact]
    public void Vazio_e_falha_tem_caras_diferentes_e_a_falha_da_a_saida_e_o_horario()
    {
        var vazio = RenderComponent<EstadoVazio>(p => p.Add(x => x.Titulo, "Nenhuma guia sem baixa").Add(x => x.Texto, "A próxima vence em 19/11."));
        var falha = RenderComponent<FalhaAoCarregar>(p => p.Add(x => x.Titulo, "Não consegui ler as guias")
            .Add(x => x.OnTentarDeNovo, () => { }).Add(x => x.Quando, new DateTimeOffset(2026, 11, 15, 13, 42, 0, TimeSpan.Zero)));

        vazio.Find("[data-estado=vazio]").GetAttribute("role").Should().BeNull();
        vazio.FindAll("svg").Should().BeEmpty("o vazio não tem ícone de erro");
        falha.Find("[data-estado=falha]").GetAttribute("role").Should().Be("alert");
        falha.Find("h2 svg").Should().NotBeNull("o ícone discreto fica no título da falha");
        falha.Find("h2").TextContent.Should().Be("Não consegui ler as guias");
        falha.Find("button").TextContent.Should().Contain("Tentar de novo");
        falha.Find(".detalhe-tecnico").TextContent.Should().StartWith("Se persistir, informe ao suporte o horário:");
    }

    [Fact]
    public void Registro_aberto_tem_o_voltar_antes_do_titulo_e_o_selo_depois_do_ponto_de_interrogacao()
    {
        var c = RenderComponent<CabecalhoDaPagina>(p => p.Add(x => x.Titulo, "Convênio Fictício A").Add(x => x.Serve, "A tabela de preços e as regras.")
            .Add(x => x.Voltar, "configuracao/convenios").Add(x => x.RotuloDoVoltar, "Voltar a Convênios e preços")
            .Add(x => x.Selos, "<span class=\"chip\" data-situacao-convenio>Ativo</span>"));

        var voltar = c.Find("a[data-voltar]");
        voltar.GetAttribute("href").Should().Be("configuracao/convenios");
        voltar.GetAttribute("aria-label").Should().Be("Voltar a Convênios e preços", "o botão só de ícone tem nome para o leitor de tela");
        var titulo = c.Find(".pagina__cab > div").Children.Select(e => e.TagName.ToLowerInvariant() + (e.HasAttribute("data-situacao-convenio") ? ":selo" : "")).ToList();
        titulo.Should().Equal("a", "h1", "span", "span:selo");
    }

    [Fact]
    public void As_acoes_do_cabecalho_ficam_onde_a_tecla_N_procura_o_botao_principal()
    {
        var c = RenderComponent<CabecalhoDaPagina>(p => p.Add(x => x.Titulo, "Pacientes").Add(x => x.Serve, "Achar e cadastrar pacientes.")
            .Add(x => x.Acoes, b =>
            {
                b.OpenComponent<Botao>(0); b.AddAttribute(1, "Tipo", "texto"); b.AddAttribute(2, "ChildContent", (RenderFragment)(t => t.AddContent(0, "Importar"))); b.CloseComponent();
                b.OpenComponent<Botao>(3); b.AddAttribute(4, "Tipo", "principal"); b.AddAttribute(5, "ChildContent", (RenderFragment)(t => t.AddContent(0, "Novo paciente"))); b.CloseComponent();
            }));

        // cdml.js: N aperta o único .botao--principal dentro de [data-acoes-da-pagina].
        c.FindAll("[data-acoes-da-pagina] .botao--principal").Select(b => b.TextContent.Trim()).Should().Equal("Novo paciente");
    }

    [Fact]
    public void Modal_com_uma_escolha_aberta_la_dentro_nao_fecha_no_Esc()
    {
        var fechou = 0;
        var c = RenderComponent<Flutuante>(p => p.Add(x => x.Aberto, true).Add(x => x.Titulo, "Nova guia").Add(x => x.Tipo, "modal")
            .Add(x => x.OnFechar, () => fechou++).Add(x => x.EscFecha, false).Add(x => x.Selos, "<span class=\"selo\">Nº 164</span>"));

        c.Find(".sobreposto").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        fechou.Should().Be(0, "o Esc fica com a escolha aberta (o calendário, o resolver no lugar)");
        c.Find(".flutua__cab .selo").TextContent.Should().Be("Nº 164");

        c.SetParametersAndRender(p => p.Add(x => x.EscFecha, true));
        c.Find(".sobreposto").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        fechou.Should().Be(1);
    }
}
