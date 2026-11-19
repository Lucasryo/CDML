using Bunit;
using CDML.Web.Telas.Consultorio.Triagem;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A tela da triagem sobre a prévia (dados fictícios): a fila (os não triados primeiro), a classificação sugerida pelos sinais,
/// a justificativa quando a enfermagem classifica mais leve, o aviso de emergência e a gravação que entra na fila.
/// </summary>
public class TriagemTelaTests : ContextoDasTelas
{
    private static void Digitar(IRenderedFragment t, string seletor, string texto) => NaFila(t, () => t.Find(seletor).Input(texto));

    [Fact]
    public async Task A_fila_e_quem_chegou_na_recepcao_do_dia_e_a_triagem_grava_com_a_sugestao_dos_sinais()
    {
        // B15: a fila da triagem é a de quem chegou na Recepção do dia (todos os profissionais), não uma lista à parte.
        var agenda = Services.GetRequiredService<IAgendaNaTela>();
        var chegaram = (await agenda.FilaAsync(new DateOnly(2026, 11, 12))).Itens
            .Where(a => a.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Chegou && a.ChegouEm is not null).ToList();
        chegaram.Should().NotBeEmpty("a prévia tem quem já chegou hoje");

        var t = RenderComponent<Triagem>();
        Esperar(t, () => t.FindAll("tr[data-triagem]").Count == chegaram.Count);
        t.FindAll("tr[data-triagem]").Should().OnlyContain(r => r.GetAttribute("data-triagem") == "sem-triagem");
        t.Find("[data-numero=aguardando] [data-conta]").TextContent.Should().Be(chegaram.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var c in chegaram) t.Markup.Should().Contain(c.Paciente);

        NaFila(t, () => t.FindAll("tr[data-triagem=sem-triagem]")[0].Click());
        Esperar(t, () => t.FindAll("[data-form-triagem]").Count == 1);

        // Sem queixa: a frase fica junto do campo e nada entra na fila.
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Diga a queixa principal", StringComparison.Ordinal));

        // Febre de 39,2 °C: a sugestão sobe para urgente; escolher "não urgente" pede a justificativa.
        Digitar(t, "#tr-queixa", "Febre desde ontem");
        Digitar(t, "#tr-temp", "39,2");
        t.Markup.Should().Contain("Os sinais pedem pelo menos: Urgente.");
        NaFila(t, () => t.Find("#tr-classificacao").Change("NaoUrgente"));
        Esperar(t, () => t.FindAll("#tr-justificativa").Count == 1);
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Para classificar como", StringComparison.Ordinal));

        // Número mal digitado é recusado junto do campo, antes de ir ao servidor.
        Digitar(t, "#tr-sat", "noventa");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("Digite só o número", StringComparison.Ordinal));

        // B16: fora da faixa do domínio (saturação 150 %) não grava; a frase é a do sistema real.
        NaFila(t, () => t.Find("#tr-classificacao").Change("Urgente"));
        Digitar(t, "#tr-sat", "150");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.Markup.Contains("A saturação", StringComparison.Ordinal));
        t.FindAll("tr[data-triagem=Urgente]").Should().BeEmpty("nada foi gravado");
        Digitar(t, "#tr-sat", "97");

        t.Find("[data-acao=gravar-triagem]").TextContent.Should().Contain("Assinar triagem · Urgente", "o botão diz o risco que vai assinar");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.FindAll("tr[data-triagem=Urgente]").Count == 1);
        t.Find("[data-numero=aguardando] [data-conta]").TextContent.Should().Be((chegaram.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

        // B17: assina quem está logado, não um nome fixo.
        var triada = t.Find("tr[data-triagem=Urgente]").GetAttribute("data-linha") ?? t.Find("tr[data-triagem=Urgente]").GetAttribute("data-chave");
        var gravada = await Services.GetRequiredService<ITriagemNaTela>().TriagemAsync(Guid.Parse(triada!));
        gravada!.RegistradaPor.Should().Be(Services.GetRequiredService<CDML.Aplicacao.Portas.IUsuarioAtual>().Nome);
    }

    [Fact]
    public void B16_os_sinais_fora_da_faixa_aparecem_todos_de_uma_vez()
    {
        var t = RenderComponent<Triagem>();
        Esperar(t, () => t.FindAll("tr[data-triagem=sem-triagem]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-triagem=sem-triagem]")[0].Click());
        Esperar(t, () => t.FindAll("[data-form-triagem]").Count == 1);
        Digitar(t, "#tr-queixa", "Teste de valores absurdos");
        Digitar(t, "#tr-pas", "999");
        Digitar(t, "#tr-pad", "10");
        Digitar(t, "#tr-temp", "60");
        Digitar(t, "#tr-sat", "150");
        Digitar(t, "#tr-dor", "-4");
        NaFila(t, () => t.Find("[data-form-triagem]").Submit());
        Esperar(t, () => t.FindAll("[aria-invalid=true]").Count >= 5);
        t.FindAll("[aria-invalid=true]").Select(i => i.Id).Should().Contain(["tr-pas", "tr-temp", "tr-sat", "tr-dor"],
            "a enfermagem corrige tudo de uma vez, não um campo por clique");
        t.FindAll("tr[data-triagem=Emergencia]").Should().BeEmpty("nada foi gravado");
    }

    [Fact]
    public void Emergencia_avisa_para_chamar_o_profissional_agora()
    {
        var t = RenderComponent<Triagem>();
        Esperar(t, () => t.FindAll("tr[data-triagem=sem-triagem]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-triagem=sem-triagem]")[0].Click());
        Esperar(t, () => t.FindAll("[data-form-triagem]").Count == 1);
        Digitar(t, "#tr-sat", "86");
        Esperar(t, () => t.FindAll("[data-emergencia]").Count == 1);
        t.Find("[data-emergencia]").TextContent.Should().Contain("chame o profissional agora");
    }
}
