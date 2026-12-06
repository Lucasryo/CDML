using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Moldura;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Consultorio.Evolucoes;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v102 (dono, 02/12/2026, clínica atendendo: "o médico precisa ver o histórico dos pacientes… dentro e fora da evolução" e "que
/// apareça um histórico de evoluções e que o médico consiga ver o que foi escrito"). Fora do atendimento: Consultório › Pacientes
/// (a mesma tela Pacientes) e a linha abre a ficha na aba das evoluções, com o histórico de evoluções em cima. Dentro e fora: o
/// pop-out mostra todas (data, quem escreveu, a importada marcada) e o texto inteiro da escolhida. Sobre a prévia; dados fictícios.
/// </summary>
public class HistoricoDoMedicoTests : ContextoDasTelas
{
    private static readonly DateTimeOffset Base = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));

    /// <summary>O texto longo da Amplimed, já limpo do HTML pelo importador (vários parágrafos, mais de 600 caracteres).</summary>
    private static readonly string TextoImportado = string.Join("\n\n", Enumerable.Range(1, 6).Select(i =>
        $"Parágrafo {i} fictício: paciente relata melhora parcial da dor lombar, sem irradiação; segue com alongamento diário e retorno combinado."));

    private static readonly EvolucaoAnterior Importada = new(Guid.NewGuid(), Base.AddYears(-1), Guid.NewGuid(), "Dra. Alfa Fictícia", "Consulta", null, null,
        "Dor lombar", null, TextoImportado, [], [], false, "Amplimed");

    private static readonly EvolucaoAnterior Daqui = new(Guid.NewGuid(), Base.AddDays(-10), Guid.NewGuid(), "Dr. Beta Fictício", "Retorno", null, null,
        null, null, "Evolução fictícia feita aqui.", [], [], true);

    [Fact]
    public void O_medico_tem_Pacientes_no_Consultorio_e_nao_ganha_a_Recepcao()
    {
        VerComoProfissional();
        var eu = Services.GetRequiredService<IUsuarioAtual>();
        PermissaoDasTelas.PodeAbrir(eu, "consultorio/pacientes").Should().BeTrue();
        PermissaoDasTelas.PodeAbrir(eu, "recepcao/pacientes").Should().BeFalse("a porta é a do Consultório; a Recepção não aparece para o médico");
        var item = MenuDoSistema.Do("consultorio/pacientes");
        (item?.Rotulo, MenuDoSistema.GrupoDe(item).Titulo).Should().Be(("Pacientes", "Consultório"));
        MenuDoSistema.VisiveisPara(eu).SelectMany(g => g.Itens).Select(i => i.Href).Should().Contain("consultorio/pacientes");
        MenuDoSistema.VisiveisPara(_ => true).SelectMany(g => g.Itens).Select(i => i.Href).Should().NotContain("consultorio/pacientes",
            "quem tem Recepção › Pacientes não ganha a segunda porta (menu enxuto)");
    }

    [Fact]
    public void Em_Consultorio_Pacientes_a_linha_abre_a_ficha_nas_evolucoes()
    {
        VerComoProfissional();
        var t = RenderComponent<PacientesDoConsultorio>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        t.FindAll("[data-acao=novo-paciente]").Should().BeEmpty("o médico não cadastra pela recepção");
        NaFila(t, () => t.Find("tr[data-linha]").Click());
        Services.GetRequiredService<NavigationManager>().Uri.Should().MatchRegex(@"/pacientes/[0-9a-f-]{36}\?aba=evolucoes$");
    }

    [Fact]
    public void Em_Consultorio_Pacientes_com_paciente_no_endereco_vai_direto_a_ficha_e_nao_ao_cartao_da_recepcao()
    {
        VerComoProfissional();
        var pid = Guid.NewGuid();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"consultorio/pacientes?paciente={pid}");
        RenderComponent<PacientesDoConsultorio>();
        nav.Uri.Should().EndWith($"/pacientes/{pid}?aba=evolucoes");
    }

    [Fact]
    public async Task Na_ficha_quem_le_o_prontuario_ve_o_historico_de_evolucoes_em_cima()
    {
        VerComoMaster();
        var crm = await Services.GetRequiredService<ICrmNaTela>().PainelAsync();
        var pid = crm.Contatos.First(c => c.PacienteId is not null).PacienteId!.Value;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"pacientes/{pid}?aba=evolucoes");
        var f = RenderComponent<FichaCompleta>(x => x.Add(p => p.Id, pid));
        Esperar(f, () => f.FindAll("[data-historico-de-evolucoes] [data-evolucoes-da-ficha], [data-historico-de-evolucoes] [data-estado]").Count > 0
            || f.FindAll("[data-historico-de-evolucoes]").Any(s => s.TextContent.Contains("Nenhuma evolução", StringComparison.Ordinal)));
        f.Find("[data-historico-de-evolucoes] h2").TextContent.Should().Be("Histórico de evoluções");
        f.FindAll("[data-linha-do-tempo]").Should().ContainSingle("a linha do tempo continua, abaixo");
        f.FindAll("[data-acao=imprimir-evolucoes-da-ficha]").Should().ContainSingle("um botão de imprimir só, nas ferramentas da linha do tempo");
    }

    [Fact]
    public void O_historico_mostra_a_importada_com_o_selo_e_o_clique_abre_o_texto_inteiro()
    {
        Services.Replace(ServiceDescriptor.Scoped<IEvolucoesNaTela>(_ => new EvolucoesFixas([Daqui, Importada])));
        var t = RenderComponent<EvolucoesDaFicha>(p => p.Add(x => x.PacienteId, Guid.NewGuid()).Add(x => x.DoProfissional, true));
        Esperar(t, () => t.FindAll("[data-evolucao]").Count == 2);
        t.Find($"[data-evolucao='{Importada.AtendimentoId}']").TextContent.Should().Contain("Importado da Amplimed").And.Contain("Dra. Alfa Fictícia");
        t.Find($"[data-evolucao='{Daqui.AtendimentoId}']").TextContent.Should().NotContain("Importado");

        NaFila(t, () => t.Find($"[data-evolucao='{Importada.AtendimentoId}']").Click());
        Esperar(t, () => t.FindAll("[data-texto-anterior]").Count == 1);
        t.Find("[data-texto-anterior]").TextContent.Should().Be(TextoImportado, "o texto inteiro, sem corte");
        t.Find("[data-evolucao-anterior] [data-importado]").TextContent.Should().Contain("Importado da Amplimed");

        // O histórico dentro do pop-out: todas à vista; o clique troca a evolução lida.
        t.FindAll("[data-indice-evolucoes] [data-ir-evolucao]").Should().HaveCount(2);
        NaFila(t, () => t.Find($"[data-ir-evolucao='{Daqui.AtendimentoId}']").Click());
        Esperar(t, () => t.Find("[data-evolucao-anterior]").GetAttribute("data-evolucao-anterior") == Daqui.AtendimentoId.ToString());
        t.Find("[data-texto-anterior]").TextContent.Should().Be("Evolução fictícia feita aqui.");
    }

    private sealed class EvolucoesFixas(IReadOnlyList<EvolucaoAnterior> itens) : IEvolucoesNaTela
    {
        public Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default) =>
            Task.FromResult(new EvolucoesNaTela(ResultadoDaAcao.Feito("Evoluções lidas"), new EvolucoesDoPaciente(pacienteId, "Paciente Fictício", 40, itens)));

        public Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ModeloDaEvolucaoNaTela>>([]);

        public Task<ModeloSalvoNaTela> SalvarComoModeloAsync(Guid atendimentoId, ModeloDaEvolucaoInformado modelo, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<ModeloProntoNaTela> UsarModeloAsync(Guid atendimentoId, Guid modeloId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
