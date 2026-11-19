using System.Reflection;
using Bunit;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas;

/// <summary>Achados da Bot Recepção na produção de teste (19/11, dados fictícios), segunda leva, sobre a prévia.</summary>
public class AchadosDoBotRecepcao2Tests : ContextoDasTelas
{
    [Fact]
    public async Task R28_agendar_o_retorno_traz_o_retorno_da_especialidade_do_profissional_ou_nenhum()
    {
        var tipos = await Services.GetRequiredService<IMarcacaoNaTela>().TiposAsync();
        var profissionais = await Services.GetRequiredService<IAgendaNaTela>().ProfissionaisAsync();
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];

        foreach (var prof in profissionais)
        {
            Services.GetRequiredService<NavigationManager>().NavigateTo($"recepcao/agenda?acao=agendar&paciente={paciente.PacienteId}&retorno=1&profissional={prof.ProfissionalId}");
            var t = RenderComponent<Agenda>();
            Esperar(t, () => t.FindAll("#ag-tipo").Count == 1);

            var escolhido = t.Find("#ag-tipo").GetAttribute("data-valor");
            if (string.IsNullOrEmpty(escolhido)) continue; // em branco: a recepção escolhe (nunca um palpite)
            var tipo = tipos.Single(x => x.TipoId.ToString() == escolhido);
            if (tipo.Natureza != TipoDeAgendamento.Retorno) continue;
            (tipo.Especialidade is null || string.Equals(tipo.Especialidade, prof.Especialidade, StringComparison.OrdinalIgnoreCase))
                .Should().BeTrue($"{prof.Nome} ({prof.Especialidade}) não recebe \"{tipo.Nome}\" de outra especialidade");
            t.Dispose();
        }
    }

    [Fact]
    public async Task R27_sem_ler_o_financeiro_a_ficha_nao_mostra_a_aba_que_falharia()
    {
        var verComo = Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>();
        verComo.Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];

        var t = RenderComponent<FichaCompleta>(p => p.Add(f => f.Id, paciente.PacienteId));
        Esperar(t, () => t.FindAll(".segmentado--abas [role=tab]").Count > 0);

        t.FindAll(".segmentado--abas [role=tab]").Select(a => a.TextContent).Should().NotContain(x => x.StartsWith("Financeiro", StringComparison.Ordinal));
        t.Markup.Should().NotContain("O financeiro não foi lido").And.NotContain("Falha ao ler o financeiro");
    }

    [Fact]
    public async Task R20_R32_o_papel_do_paciente_traz_os_dados_da_clinica_e_nenhuma_frase_interna()
    {
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("a"))[0];
        var clinica = await Services.GetRequiredService<IDocumentosNaTela>().ClinicaAsync();

        var termo = RenderComponent<TermoDeDadosParaImprimir>(p => p.Add(f => f.Id, paciente.PacienteId));
        Esperar(termo, () => termo.FindAll("[data-rodape-da-clinica]").Count == 1);

        termo.Find("[data-rodape-da-clinica]").TextContent.Should().Be(clinica.Rodape);
        termo.Markup.Should().NotContain("Texto de exemplo").And.NotContain("vêm da configuração");
    }

    /// <summary>Uma clínica sem sala e sem ninguém por ordem de chegada (como a produção de teste às 18h).</summary>
    public class FilaSemOrdemDeChegada : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IFilaNaTela.SalasAsync) => Task.FromResult<IReadOnlyList<SalaNaRecepcao>>([]),
            nameof(IFilaNaTela.ConfiguracaoAsync) => Task.FromResult(new ConfiguracaoDaChamada([], [], 30, 15)),
            _ => throw new InvalidOperationException($"{targetMethod?.Name} não devia ser chamado neste teste."),
        };
    }

    [Fact]
    public void R18_sem_profissional_por_ordem_de_chegada_o_registrar_fica_desligado_com_o_porque()
    {
        Services.AddSingleton(DispatchProxy.Create<IFilaNaTela, FilaSemOrdemDeChegada>());
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("[data-acao=sem-horario]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=sem-horario]").Click());
        Esperar(t, () => t.FindAll("[data-acao=registrar-sem-horario]").Count == 1);

        t.FindAll("[data-sem-ordem-de-chegada]").Should().ContainSingle();
        var botao = t.Find("[data-acao=registrar-sem-horario]");
        botao.HasAttribute("disabled").Should().BeTrue();
        botao.GetAttribute("title").Should().Be("Nenhum profissional atende por ordem de chegada.");
    }

    [Fact]
    public async Task R26_o_ag_abre_o_paciente_uma_vez_e_sai_do_endereco()
    {
        var fila = await Services.GetRequiredService<IAgendaNaTela>().FilaAsync(new DateOnly(2026, 11, 12));
        var ag = fila.Itens[0].AgendamentoId;
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"recepcao?ag={ag}");

        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => !nav.Uri.Contains("ag=", StringComparison.Ordinal));

        nav.Uri.Should().NotContain("ag=", "voltar ou recarregar não reabre o pop-out");
    }

    [Fact]
    public void R30_o_prometido_sugerido_e_um_dia_util()
    {
        var t = RenderComponent<ListaDeDocumentos>();
        Esperar(t, () => t.FindAll("[data-acao=protocolar-vazio]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=protocolar-vazio]").Click());
        Esperar(t, () => t.FindAll("#dc-prometido").Count == 1);

        var texto = t.Find("#dc-prometido").GetAttribute("value")!;
        var dia = DateOnly.ParseExact(texto, "dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        dia.DayOfWeek.Should().NotBe(DayOfWeek.Saturday).And.NotBe(DayOfWeek.Sunday);
        dia.Should().BeAfter(new DateOnly(2026, 11, 12), "três dias úteis depois de hoje (quinta, 12/11, na prévia)");
    }
}
