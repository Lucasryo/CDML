using Bunit;
using CDML.Web.Design;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Os componentes base fazem o que prometem, um de cada vez.</summary>
public class ComponentesTests : ContextoDasTelas
{
    [Fact]
    public void Valor_desenha_moeda_inteiro_e_centavos_e_pinta_so_com_o_sinal_escrito()
    {
        var entrada = RenderComponent<Valor>(p => p.Add(x => x.Quantia, 16924.18m).Add(x => x.ComSinal, true));
        entrada.Find(".valor").ClassList.Should().Contain("valor--entrada");
        entrada.Find(".valor__sinal").TextContent.Should().Be("+");
        entrada.Find(".valor__int").TextContent.Should().Be("16.924");
        entrada.Find(".valor__cent").TextContent.Should().Be(",18");

        var semSinal = RenderComponent<Valor>(p => p.Add(x => x.Quantia, 500m));
        semSinal.FindAll(".valor__sinal").Should().BeEmpty();
        semSinal.Find(".valor").ClassList.Should().NotContain("valor--entrada", "positivo sem sinal escrito não ganha cor");
    }

    [Fact]
    public async Task Botao_ocupado_nao_aceita_o_segundo_clique()
    {
        var cliques = 0;
        var trava = new TaskCompletionSource();
        var botao = RenderComponent<Botao>(p => p
            .Add(x => x.Tipo, "principal")
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, async () => { cliques++; await trava.Task; }))
            .AddChildContent("Registrar"));

        var primeiro = botao.Find("button").ClickAsync(new());
        botao.Find("button").HasAttribute("disabled").Should().BeTrue("enquanto grava, o botão fica desabilitado");
        await botao.InvokeAsync(() => botao.Instance.GetType());
        botao.Find("button").HasAttribute("aria-busy").Should().BeTrue();
        trava.SetResult();
        await primeiro;
        cliques.Should().Be(1);
        botao.Find("button").HasAttribute("disabled").Should().BeFalse();
    }

    [Fact]
    public void Campo_com_erro_liga_a_frase_ao_controle_para_o_leitor_de_tela()
    {
        var campo = RenderComponent<CampoTexto>(p => p.Add(x => x.Rotulo, "Descrição").Add(x => x.Id, "d").Add(x => x.Erro, "Escreva o que está sendo pago.").Add(x => x.Dica, "Como aparece na nota."));

        campo.Find("label").GetAttribute("for").Should().Be("d");
        campo.Find("input").GetAttribute("aria-describedby").Should().Be("d-erro d-dica");
        campo.Find("input").GetAttribute("aria-invalid").Should().Be("true");
        campo.Find("#d-erro").TextContent.Should().Contain("Escreva o que está sendo pago.");
    }

    [Fact]
    public void Campo_de_dinheiro_le_o_digitado_e_avisa_quando_nao_entende()
    {
        decimal? lido = 1m;
        var campo = RenderComponent<CampoDinheiro>(p => p.Add(x => x.Rotulo, "Valor").Add(x => x.Id, "v").Add(x => x.ValorChanged, (decimal? v) => lido = v));

        campo.Find("input").Change("1.234,5");
        lido.Should().Be(1234.50m);
        campo.Find("input").GetAttribute("value").Should().Be("1.234,50");

        campo.Find("input").Change("doze");
        lido.Should().BeNull();
        campo.Find(".erro-msg").TextContent.Should().Contain("Escreva como 1.234,56");
    }

    [Fact]
    public void Painel_lateral_fecha_com_Esc_e_dialogo_de_confirmacao_nao()
    {
        var fechou = 0;
        var lateral = RenderComponent<Flutuante>(p => p.Add(x => x.Aberto, true).Add(x => x.Titulo, "Registrar").Add(x => x.OnFechar, () => fechou++));
        lateral.Find(".sobreposto").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        fechou.Should().Be(1);
        lateral.Find("section").GetAttribute("role").Should().Be("dialog");

        var dialogo = RenderComponent<Flutuante>(p => p.Add(x => x.Aberto, true).Add(x => x.Tipo, "modal modal--dialogo").Add(x => x.Titulo, "Confirmar").Add(x => x.OnFechar, () => fechou++));
        dialogo.Find(".sobreposto").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        fechou.Should().Be(1, "a confirmação exige uma escolha");
        dialogo.Find("section").GetAttribute("role").Should().Be("alertdialog");
    }

    [Fact]
    public async Task Confirmacao_responde_sim_ou_nao_e_cancelar_e_sempre_nao()
    {
        var camada = RenderComponent<CamadaDeDialogos>();
        var dialogos = Services.GetRequiredService<Dialogos>();

        Task<bool> sim = null!;
        await camada.InvokeAsync(() => { sim = dialogos.ConfirmarAsync("Pagar", "Registrar R$ 10,00?", "Registrar"); });
        camada.WaitForElement("[data-sim]").Click();
        (await sim).Should().BeTrue();

        Task<bool> nao = null!;
        await camada.InvokeAsync(() => { nao = dialogos.ConfirmarAsync("Pagar", "Registrar?"); });
        camada.WaitForElement("[data-nao]").Click();
        (await nao).Should().BeFalse();
        // A resposta solta a tarefa e o redesenho da camada vem em seguida, por conta própria: espera o diálogo sair.
        Esperar(camada, () => camada.FindAll("[role=alertdialog]").Count == 0);
        camada.FindAll("[role=alertdialog]").Should().BeEmpty();
    }

    [Fact]
    public void Estados_vazio_e_falha_tem_caras_diferentes()
    {
        var vazio = RenderComponent<EstadoVazio>(p => p.Add(x => x.Titulo, "Nada").Add(x => x.Texto, "Sem lançamentos."));
        var falha = RenderComponent<FalhaAoCarregar>(p => p.Add(x => x.Titulo, "Falha").Add(x => x.Quando, new DateTimeOffset(2026, 11, 12, 9, 41, 0, TimeSpan.FromHours(-3))));

        vazio.Find("div").ClassList.Should().Contain("vazio");
        vazio.FindAll("[role=alert]").Should().BeEmpty();
        falha.Find("div").ClassList.Should().Contain("falha");
        falha.Find("[role=alert]").TextContent.Should().Contain("Nenhum lançamento foi alterado").And.Contain("12/11/2026 às 09:41");
    }

    [Fact]
    public void Valor_que_conta_chama_a_camada_de_movimento_com_chave_na_primeira_vez_e_sem_chave_depois_de_mudar()
    {
        var v = RenderComponent<Valor>(p => p.Add(x => x.Quantia, 1234.56m).Add(x => x.Contar, true).Add(x => x.Chave, "painel-recebido"));
        v.Find(".valor__int").TextContent.Should().Be("1.234", "o servidor já escreve o valor final");

        var primeira = JSInterop.Invocations.Where(i => i.Identifier == "cdmlMovimento.contar").ToList();
        primeira.Should().ContainSingle();
        primeira[0].Arguments.Skip(1).Should().Equal(0d, 1234.56d, "valor:painel-recebido");

        v.SetParametersAndRender(p => p.Add(x => x.Quantia, 1500m));
        var depois = JSInterop.Invocations.Where(i => i.Identifier == "cdmlMovimento.contar").ToList();
        depois.Should().HaveCount(2);
        depois[1].Arguments.Skip(1).Should().Equal(1234.56d, 1500d);
    }

    [Fact]
    public void Valor_que_nao_conta_nao_chama_a_camada()
    {
        RenderComponent<Valor>(p => p.Add(x => x.Quantia, 10m));
        JSInterop.Invocations.Should().NotContain(i => i.Identifier == "cdmlMovimento.contar");
    }
}
