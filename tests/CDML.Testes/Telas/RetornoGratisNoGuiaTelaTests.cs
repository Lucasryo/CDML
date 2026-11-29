using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// v93 (dono, "Serviços e preços"): o retorno é a regra da consulta, "grátis em até 30 dias" por padrão. Em Recados › Retornos, o
/// "Agendar o retorno" abre o guia com a consulta marcada como Retorno; com consulta da mesma especialidade dentro do prazo, o resumo
/// diz "grátis" e o passo 3 não cobra nada. Trocar para Consulta volta ao preço da tabela. Prévia (quinta, 12/11/2026, 10:00), fictícios.
/// </summary>
public class RetornoGratisNoGuiaTelaTests : ContextoDasTelas
{
    private const string Fluxo = "[data-fluxo=paciente-agendar]";

    [Fact]
    public async Task Agendar_o_retorno_dentro_do_prazo_sai_gratis_e_trocar_para_consulta_volta_ao_preco()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync()).Single(p => p.Nome == "Dra. Lívia Moraes");
        var hoje = new DateOnly(2026, 11, 12);
        // A consulta de hoje com a Dra. Lívia (num livre da tarde): dá direito ao retorno grátis.
        var livres = await Services.GetRequiredService<IMarcacaoNaTela>().LivresDoDiaAsync(livia.ProfissionalId, hoje);
        var hora = livres.Horarios[^1];
        var marcada = await Services.GetRequiredService<IAgendaNaTela>().MarcarAsync(new DadosDoAgendamento(helena.PacienteId, livia.ProfissionalId, hoje, hora,
            TipoDeAgendamento.Consulta, null));
        marcada.Ok.Should().BeTrue(marcada.Mensagem);

        // O retorno amanhã (o direito começa no dia seguinte à consulta), num livre da Dra. Lívia.
        var amanha = hoje.AddDays(1);
        var livreDeAmanha = (await Services.GetRequiredService<IMarcacaoNaTela>().LivresDoDiaAsync(livia.ProfissionalId, amanha)).Horarios[0];
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            $"recepcao/agenda?acao=agendar&paciente={helena.PacienteId}&profissional={livia.ProfissionalId}&retorno=1&dia={amanha:yyyy-MM-dd}&hora={livreDeAmanha:HH\\:mm}");
        var t = RenderComponent<Agenda>();
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-retorno").Count == 1);
        t.Find("#fa-retorno [data-valor=retorno]").GetAttribute("aria-checked").Should().Be("true", "quem vem de Retornos chega com Retorno escolhido");
        Esperar(t, () => t.FindAll($"{Fluxo} [data-retorno-gratis]").Count == 1);
        t.Find($"{Fluxo} [data-retorno-gratis]").TextContent.Should().Contain("grátis").And.Contain($"consulta em {hoje:dd/MM}").And.Contain($"vale até {hoje.AddDays(30):dd/MM}");
        t.Find($"{Fluxo} [data-valor-do-fluxo]").TextContent.Should().Contain(CDML.Web.Design.Formato.Dinheiro(0m));

        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='3'] [data-nada-a-cobrar]").Count == 1);
        t.FindAll("#fa-pagamento").Should().BeEmpty("retorno grátis não pergunta como paga");
        t.Find($"{Fluxo} [data-acao=fluxo-principal]").TextContent.Trim().Should().Be("Agendar", "nada de \"Agendar e receber R$ 0,00\"");

        // Prova do contrário: como Consulta, volta o preço da tabela e a escolha do pagamento.
        NaFila(t, () => t.Find($"{Fluxo} [data-acao=fluxo-voltar]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo}[data-passo='2'] #fa-retorno").Count == 1);
        NaFila(t, () => t.Find("#fa-retorno [data-valor=consulta]").Click());
        Esperar(t, () => t.FindAll($"{Fluxo} [data-retorno-gratis]").Count == 0);
        t.Find($"{Fluxo} [data-valor-do-fluxo]").TextContent.Should().Contain("R$").And.NotContain(CDML.Web.Design.Formato.Dinheiro(0m));
    }
}
