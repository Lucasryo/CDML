using Bunit;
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
}
