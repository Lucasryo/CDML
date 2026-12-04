using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// "Antes e depois" na tela (v111): com duas fotos na ficha, o botão abre o pop-out grande; escolhidas duas, a mais antiga fica
/// como antes, sobrepostas com o divisor (um controle deslizante de verdade: toque, mouse e setas) ou lado a lado, com as datas.
/// A permissão e o "Quem leu" são do núcleo (ConsultorioNoBancoTests.CorpoNoTempo). Dados fictícios.
/// </summary>
public class CompararFotosTelaTests : ContextoDasTelas
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Pdf = "%PDF-1.4 laudo fictício"u8.ToArray();

    public CompararFotosTelaTests() => VerComoProfissional();

    private IConsultorioNaTela Servico => Services.GetRequiredService<IConsultorioNaTela>();

    private async Task<Guid> PacienteAsync()
    {
        var fila = await Servico.FilaAsync();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var r = await Servico.IniciarAsync(linha.AgendamentoId);
        r.Ok.Should().BeTrue(r.Mensagem);
        return (await Servico.AtendimentoAsync(r.Id!.Value))!.PacienteId;
    }

    private async Task<Guid> AnexarAsync(Guid paciente, string descricao, DateOnly? data, string nome, string tipo, byte[] bytes)
    {
        var r = await Servico.AnexarAsync(new AnexoInformado(paciente, null, TipoDeAnexo.Imagem, descricao, data, nome, tipo), new MemoryStream(bytes));
        r.Ok.Should().BeTrue(r.Mensagem);
        return r.Id!.Value;
    }

    /// <summary>Só os arquivos deste teste (a prévia pode trazer outros na ficha): o componente recebe a lista de quem hospeda.</summary>
    private async Task<IReadOnlyList<AnexoNaTela>> DoTesteAsync(Guid paciente, params Guid[] ids) =>
        (await Servico.AnexosAsync(paciente)).Where(x => ids.Contains(x.Id)).ToList();

    [Fact]
    public async Task Com_menos_de_duas_fotos_o_botao_nao_aparece()
    {
        var paciente = await PacienteAsync();
        var foto = await AnexarAsync(paciente, "Lesão em agosto", new DateOnly(2026, 8, 20), "agosto.png", "image/png", Png);
        var laudo = await AnexarAsync(paciente, "Laudo fictício", null, "laudo.pdf", "application/pdf", Pdf);

        var anexos = await DoTesteAsync(paciente, foto, laudo);
        var t = RenderComponent<CompararFotos>(p => p.Add(x => x.Anexos, anexos));
        t.WaitForAssertion(() => t.Markup.Trim().Should().BeEmpty("uma foto e um PDF não fazem par"));
    }

    [Fact]
    public async Task Escolhidas_duas_fotos_o_pop_out_compara_sobreposto_com_divisor_e_lado_a_lado_com_as_datas()
    {
        var paciente = await PacienteAsync();
        var novembro = await AnexarAsync(paciente, "Lesão em novembro", new DateOnly(2026, 11, 10), "novembro.png", "image/png", Png);
        var agosto = await AnexarAsync(paciente, "Lesão em agosto", new DateOnly(2026, 8, 20), "agosto.png", "image/png", Png);
        var setembro = await AnexarAsync(paciente, "Lesão em setembro", new DateOnly(2026, 9, 15), "setembro.png", "image/png", Png);
        var laudo = await AnexarAsync(paciente, "Laudo fictício", null, "laudo.pdf", "application/pdf", Pdf);
        var anexos = await DoTesteAsync(paciente, novembro, agosto, setembro, laudo);

        var t = RenderComponent<CompararFotos>(p => p.Add(x => x.Anexos, anexos).Add(x => x.Paciente, "Paciente Fictício"));
        Esperar(t, () => t.FindAll("[data-acao=antes-e-depois]").Count == 1);
        t.FindAll("[data-flutuante]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-acao=antes-e-depois]").Click());
        Esperar(t, () => t.FindAll("[data-foto-para-comparar]").Count == 3);
        t.Find("[data-flutuante=antes-e-depois]").ClassList.Should().Contain("modal--detalhe", "pop-out grande");
        t.FindAll("[data-foto-para-comparar]").Select(b => b.GetAttribute("data-foto-para-comparar")).Should().Equal(
            [novembro.ToString(), setembro.ToString(), agosto.ToString()], "só as fotos, da mais nova para a mais antiga; o PDF não entra");

        // Sem duas escolhidas, nada abre e a tela diz o que falta.
        NaFila(t, () => t.Find($"[data-foto-para-comparar='{novembro}']").Click());
        NaFila(t, () => t.Find("[data-acao=comparar-fotos]").Click());
        Esperar(t, () => t.FindAll("[data-aviso-da-escolha]").Count == 1);
        t.FindAll("[data-antes-depois]").Should().BeEmpty();

        // A terceira escolhida entra no lugar da primeira: ficam setembro e agosto, tocadas da mais nova para a mais antiga.
        NaFila(t, () => t.Find($"[data-foto-para-comparar='{setembro}']").Click());
        NaFila(t, () => t.Find($"[data-foto-para-comparar='{agosto}']").Click());
        t.FindAll("[data-foto-para-comparar][aria-pressed=true]").Select(b => b.GetAttribute("data-foto-para-comparar")).Should().Equal(setembro.ToString(), agosto.ToString());
        NaFila(t, () => t.Find("[data-acao=comparar-fotos]").Click());
        Esperar(t, () => t.FindAll("[data-antes-depois]").Count == 1);

        var fotos = t.FindAll("[data-antes-depois] img");
        fotos.Select(i => i.GetAttribute("data-foto")).Should().Equal("antes", "depois");
        fotos.Select(i => i.GetAttribute("alt")).Should().Equal("Antes: Lesão em agosto, 20/08/2026", "Depois: Lesão em setembro, 15/09/2026");
        fotos.Should().OnlyContain(i => i.GetAttribute("src")!.StartsWith("data:image/png;base64,", StringComparison.Ordinal), "a foto vem do próprio sistema, pelo mesmo caminho do visor");
        var divisor = t.Find("[data-antes-depois-divisor]");
        (divisor.GetAttribute("type"), divisor.GetAttribute("min"), divisor.GetAttribute("max"), divisor.GetAttribute("value")).Should().Be(("range", "0", "100", "50"),
            "o divisor é um controle deslizante: arrastar, tocar e as setas do teclado são dele");
        divisor.GetAttribute("aria-label").Should().NotBeNullOrWhiteSpace();
        t.Find(".antes-depois__datas").TextContent.Should().Contain("Antes · 20/08/2026").And.Contain("Depois · 15/09/2026");

        NaFila(t, () => t.Find("#ad-modo-lado-a-lado").Click());
        Esperar(t, () => t.FindAll("[data-antes-depois-modo=lado-a-lado]").Count == 1);
        t.FindAll("[data-antes-depois-divisor]").Should().BeEmpty();
        t.Find("[data-antes-depois]").ClassList.Should().Contain("antes-depois--lado-a-lado");
        t.FindAll("[data-antes-depois] img").Select(i => i.GetAttribute("data-foto")).Should().Equal(["antes", "depois"], "as mesmas duas fotos nos dois modos: só a classe muda");
        t.Find(".antes-depois__datas").TextContent.Should().Contain("Antes · 20/08/2026").And.Contain("Depois · 15/09/2026");

        NaFila(t, () => t.Find("[data-acao=trocar-fotos]").Click());
        Esperar(t, () => t.FindAll("[data-foto-para-comparar]").Count == 3);
        t.FindAll("img").Should().BeEmpty("ao trocar, as fotos abertas saem da tela");
    }

    [Fact]
    public async Task Duas_fotos_que_passam_de_12_MB_juntas_nao_abrem_e_a_tela_diz_o_que_fazer()
    {
        var paciente = await PacienteAsync();
        var a = await AnexarAsync(paciente, "Lesão em agosto", new DateOnly(2026, 8, 20), "agosto.png", "image/png", Png);
        var b = await AnexarAsync(paciente, "Lesão em setembro", new DateOnly(2026, 9, 15), "setembro.png", "image/png", Png);
        var grandes = (await DoTesteAsync(paciente, a, b)).Select(x => x with { Tamanho = 7L * 1024 * 1024 }).ToList();

        var t = RenderComponent<CompararFotos>(p => p.Add(x => x.Anexos, grandes));
        Esperar(t, () => t.FindAll("[data-acao=antes-e-depois]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=antes-e-depois]").Click());
        Esperar(t, () => t.FindAll("[data-foto-para-comparar]").Count == 2);
        NaFila(t, () => t.Find($"[data-foto-para-comparar='{a}']").Click());
        NaFila(t, () => t.Find($"[data-foto-para-comparar='{b}']").Click());
        NaFila(t, () => t.Find("[data-acao=comparar-fotos]").Click());
        Esperar(t, () => t.FindAll("[data-aviso-da-escolha]").Count == 1);
        t.Find("[data-aviso-da-escolha]").TextContent.Should().Be(AntesEDepois.FraseDoTeto);
        t.FindAll("[data-antes-depois]").Should().BeEmpty();
        t.FindAll("img").Should().BeEmpty("nada foi aberto");
    }

    [Fact]
    public async Task Com_o_recurso_desligado_o_botao_some()
    {
        var paciente = await PacienteAsync();
        var a = await AnexarAsync(paciente, "Lesão em agosto", new DateOnly(2026, 8, 20), "agosto.png", "image/png", Png);
        var b = await AnexarAsync(paciente, "Lesão em setembro", new DateOnly(2026, 9, 15), "setembro.png", "image/png", Png);
        var anexos = await DoTesteAsync(paciente, a, b);
        ResponderSimATudo();
        VerComoMaster();
        var recursos = RenderComponent<CDML.Web.Telas.Configuracao.Recursos>();
        Esperar(recursos, () => recursos.FindAll($"[data-interruptor='{RecursosDoCorpoNoTempo.AntesEDepois}']").Count == 1);
        NaFila(recursos, () => recursos.Find($"[data-interruptor='{RecursosDoCorpoNoTempo.AntesEDepois}']").Click());
        Esperar(recursos, () => recursos.Find($"[data-interruptor='{RecursosDoCorpoNoTempo.AntesEDepois}']").GetAttribute("aria-checked") == "false");

        VerComoProfissional();
        var t = RenderComponent<CompararFotos>(p => p.Add(x => x.Anexos, anexos));
        t.WaitForAssertion(() => t.Markup.Trim().Should().BeEmpty());
    }
}
