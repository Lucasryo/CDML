using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Modelos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>
/// Achados do Bot Consultório na produção de teste (19/11, dados fictícios), reproduzidos sobre a prévia: nada de botão mudo
/// (lição 2) e nada de ação ignorada em silêncio.
/// </summary>
public class AchadosDoBotConsultorioTests : ContextoDasTelas
{
    /// <summary>As pendências de um profissional que ainda não atendeu ninguém: sem paciente nos últimos 30 dias.</summary>
    public class PendenciasSemPaciente : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IPendenciasNaTela.AvisosAsync) => Task.FromResult(new AvisosDasPendencias(0, 0, 0, 0, 0, 0)),
            nameof(IPendenciasNaTela.MeusPacientesAsync) => Task.FromResult<IReadOnlyList<PacienteDoProfissional>>([]),
            nameof(IPendenciasNaTela.ProfissionaisAsync) => Task.FromResult<IReadOnlyList<ProfissionalDestinatario>>([]),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado: o pedido sem paciente não grava."),
        };
    }

    [Fact]
    public void C1_pedir_retorno_sem_paciente_deixa_o_botao_desligado_e_diz_por_que()
    {
        Services.AddSingleton(DispatchProxy.Create<IPendenciasNaTela, PendenciasSemPaciente>());
        var t = RenderComponent<PendenciasNaMinhaAgenda>();
        Esperar(t, () => t.FindAll("[data-recados-para-mim]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=pedir-retorno]").Click());
        Esperar(t, () => t.FindAll("[data-acao=salvar-retorno]").Count == 1);

        var botao = t.Find("[data-acao=salvar-retorno]");
        botao.HasAttribute("disabled").Should().BeTrue("sem paciente para escolher, o clique não teria o que gravar");
        botao.GetAttribute("title").Should().Be("Nenhum paciente seu nos últimos 30 dias para pedir retorno.");
        t.Markup.Should().Contain("Nenhum paciente seu nos últimos 30 dias");
    }

    [Fact]
    public void C1_com_paciente_o_botao_continua_ligado()
    {
        var t = RenderComponent<PendenciasNaMinhaAgenda>();
        Esperar(t, () => t.FindAll("[data-pendencias-da-agenda]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=pedir-retorno]").Click());
        Esperar(t, () => t.FindAll("#pr-paciente").Count == 1);

        t.Find("[data-acao=salvar-retorno]").HasAttribute("disabled").Should().BeFalse();
    }

    [Fact]
    public void Cid_repetido_nos_favoritos_diz_que_ja_esta_la()
    {
        VerComoProfissional();
        var t = RenderComponent<MeusModelos>();
        Esperar(t, () => t.FindAll("#aba-cids").Count == 1);
        NaFila(t, () => t.Find("#aba-cids").Click());
        Esperar(t, () => t.FindAll("[data-form-cid]").Count == 1);

        NaFila(t, () => t.Find("#mc-cid").Input("J02.9"));
        NaFila(t, () => t.Find("[data-form-cid]").Submit());
        Esperar(t, () => t.FindAll("[data-cid='J02.9']").Count == 1);

        NaFila(t, () => t.Find("#mc-cid").Input("j02.9"));
        NaFila(t, () => t.Find("[data-form-cid]").Submit());
        Esperar(t, () => t.FindAll("#mc-cid-erro").Count == 1);
        t.Find("#mc-cid-erro").TextContent.Should().Contain("J02.9 já está nos favoritos.");
        t.FindAll("[data-cid='J02.9']").Should().ContainSingle("não duplica");
    }
}
