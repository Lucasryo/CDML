using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Testes.Telas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Consultorio.V8;

/// <summary>
/// As telas do consultório v8 sobre a prévia (hoje é quinta, 12/11/2026, 10h; a pessoa da prévia está ligada à Dra. Lívia
/// Moraes): procedimentos com a conta do balcão, retorno em N dias, sinais no tempo e a agenda do médico na Minha agenda.
/// </summary>
public class ConsultorioV8TelaTests : ContextoDasTelas
{
    public ConsultorioV8TelaTests() => VerComoProfissional(); // quem atende na prévia é a médica fictícia; o Master só vê (D042)

    private IRenderedComponent<T> Abrir<T>(Func<IRenderedComponent<T>, bool> pronto, Action<ComponentParameterCollectionBuilder<T>>? parametros = null)
        where T : IComponent
    {
        var t = parametros is null ? RenderComponent<T>() : RenderComponent(parametros);
        Esperar(t, () => pronto(t));
        return t;
    }

    /// <summary>Abre um atendimento particular de verdade na prévia (o primeiro particular que chegou).</summary>
    private async Task<Guid> AtendimentoParticularAsync()
    {
        var servico = Services.GetRequiredService<IConsultorioNaTela>();
        var linha = (await servico.FilaAsync()).Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando && l.Particular);
        var r = await servico.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    [Fact]
    public async Task Procedimentos_e_retorno_sairam_da_tela_do_atendimento()
    {
        // v116 (dono): "Procedimentos" e "Retorno" saíram do atendimento; os componentes ficam no sistema (testados abaixo).
        var id = await AtendimentoParticularAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-campo-evolucao]").Count > 0, p => p.Add(a => a.Id, id));
        t.FindAll("[data-procedimentos]").Should().BeEmpty();
        t.FindAll("[data-retorno]").Should().BeEmpty();
        t.FindAll("[data-pedir-retorno]").Should().BeEmpty();
        t.FindAll(".botao--principal").Should().ContainSingle("Finalizar continua a única ação principal")
            .Which.GetAttribute("data-acao").Should().Be("finalizar");
    }

    private async Task<AtendimentoNaTela> NaTelaAsync(Guid id) => (await Services.GetRequiredService<IConsultorioNaTela>().AtendimentoAsync(id))!;

    [Fact]
    public async Task Procedimento_marcado_entra_na_conta_que_vai_ao_balcao()
    {
        var id = await AtendimentoParticularAsync();
        var at = await NaTelaAsync(id);
        var t = Abrir<ProcedimentosDoAtendimento>(x => x.FindAll("[data-marcar-procedimento]").Count > 0, p => p.Add(a => a.Atendimento, at));
        var antes = t.Find("[data-total-do-atendimento]").TextContent;

        t.Find("[data-acao=marcar-procedimento]").Click();
        Esperar(t, () => t.FindAll("#at-procedimento-erro").Count == 1);
        t.Find("#at-procedimento-erro").TextContent.Should().Be("Escolha o procedimento feito.");

        // A escolha com busca das outras do atendimento (teste de uso 24/11, M8).
        NaFila(t, () => t.Find("#at-procedimento").Click());
        NaFila(t, () => t.FindAll("[data-escolha-popout=at-procedimento] [role=option]").First(o => o.TextContent.StartsWith("Curativo simples", StringComparison.Ordinal)).Click());
        t.Find("#at-quantidade").Input("2");
        t.Find("[data-acao=marcar-procedimento]").Click();

        Esperar(t, () => t.FindAll("[data-procedimento='30101310']").Count == 1);
        t.Find("[data-procedimento='30101310']").TextContent.Should().Contain("2 × " + Formato.Dinheiro(45.50m)).And.Contain(Formato.Dinheiro(91m));
        t.Find("[data-total-do-atendimento]").TextContent.Should().NotBe(antes, "o total soma a consulta e os procedimentos");
    }

    [Fact]
    public async Task Retorno_em_30_dias_fica_pedido_para_a_recepcao()
    {
        var id = await AtendimentoParticularAsync();
        var at = await NaTelaAsync(id);
        var t = Abrir<RetornoDoAtendimento>(x => x.FindAll("[data-pedir-retorno]").Count > 0, p => p.Add(a => a.Atendimento, at));

        t.Find("[data-acao=pedir-retorno]").Click();
        Esperar(t, () => t.FindAll("#at-retorno-dias-erro").Count == 1);
        t.Find("[data-dias='30']").Click();
        t.Find("#at-retorno-orientacao").Input("Trazer o hemograma");
        t.Find("[data-acao=pedir-retorno]").Click();

        Esperar(t, () => t.FindAll("[data-retorno-pedido]").Count == 1);
        t.Find("[data-retorno-pedido]").TextContent.Should().Contain("Em 30 dias").And.Contain("a recepção agenda");
        t.FindAll("[data-pedir-retorno]").Should().BeEmpty("um retorno por atendimento");
    }

    [Fact]
    public async Task Sinais_no_tempo_desenham_o_grafico_e_a_glicemia_fora_da_faixa_e_recusada_no_campo()
    {
        var id = await AtendimentoParticularAsync();
        var t = Abrir<Atendimento>(x => x.FindAll("[data-sinais-no-tempo] svg.grafico").Count == 1, p => p.Add(a => a.Id, id));
        t.Find("[data-ultimo-sinal=peso]").TextContent.Should().Contain("kg");

        t.Find("[data-sinais-no-tempo] [data-sinal=pressao]").Click();
        Esperar(t, () => t.FindAll("[data-ultimo-sinal=pressao]").Count == 1);
        t.Find("[data-ultimo-sinal=pressao]").TextContent.Should().Contain("/").And.Contain("mmHg");

        t.Find("[data-sinais-no-tempo] [data-sinal=glicemia]").Click();
        Esperar(t, () => t.FindAll("#glicemia-atendimento").Count == 1);
        t.Find("#glicemia-atendimento").Input("5000");
        t.Find("[data-acao=registrar-glicemia]").Click();
        Esperar(t, () => t.FindAll("#glicemia-atendimento-erro").Count == 1);
        t.Find("#glicemia-atendimento-erro").TextContent.Should().Contain("de 10 a 1000 mg/dL");
    }

    [Fact]
    public void Minha_agenda_avisa_ausencia_com_os_pacientes_afetados_e_fecha_o_dia_com_o_resumo()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("minha-agenda");
        // Dono, 26/11/2026: os bloqueios e ausências ficam no "Mais" da Minha agenda.
        var t = Abrir<MinhaAgenda>(x => x.FindAll("[data-menu-da-linha=minha-agenda]").Count == 1);
        t.FindAll("[data-agenda-do-medico]").Should().BeEmpty("à vista, só Chamar próximo e Atender");
        t.Find("[data-menu-da-linha=minha-agenda]").Click();
        t.Find("[data-item-do-menu=bloqueios]").Click();
        Esperar(t, () => t.FindAll("[data-agenda-do-medico] [data-acao=bloquear-ou-ausencia]").Count == 1 && t.FindAll("[data-agenda-do-medico] .esqueleto").Count == 0);

        // v88: fechar horário e avisar ausência viraram o guia "Bloquear horário ou ausência" (quando → motivo → afetados).
        t.Find("[data-acao=bloquear-ou-ausencia]").Click();
        Esperar(t, () => t.FindAll("[data-fluxo-pilulas=bl-tipo] [data-valor=nao-vem]").Count == 1);
        t.Find("[data-fluxo-pilulas=bl-tipo] [data-valor=nao-vem]").Click();
        Esperar(t, () => t.Find("[data-conta-afetados]").TextContent.Trim() != "…");
        t.Find("[data-fluxo=bloqueio] [data-acao=fluxo-principal]").Click();
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-passo='2']").Count == 1);
        t.Find("[data-fluxo=bloqueio] [data-acao=fluxo-principal]").Click();
        Esperar(t, () => t.FindAll("[data-fluxo=bloqueio][data-concluido=true]").Count == 1);
        t.Find("[data-fluxo=bloqueio] [data-acao=fluxo-fechar]").Click();
        Esperar(t, () => t.FindAll("[data-ausencia]").Count == 1);
        t.Find("[data-ausencia]").TextContent.Should().Contain("Não venho em 13/11/2026");

        t.Find("[data-acao=resumo-do-dia]").Click();
        Esperar(t, () => t.FindAll("[data-resumo=atendidos]").Count == 1);
        t.Find("[data-resumo=documentos]").TextContent.Should().Contain("receitas").And.Contain("atestados");
    }
}
