using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;
using CDML.Web.Telas.Consultorio;
using CDML.Web.Telas.Recepcao;
using FluentAssertions;
using Microsoft.AspNetCore.Components.Forms;
using CDML.Web.Contratos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v100 (dono, 01/12/2026), a tela: a recepção anexa os exames do paciente ao horário (no fim do guia de Agendar, no detalhe da
/// Recepção do dia e no pop-out da Agenda), vários de uma vez, e o médico os vê no atendimento, com miniatura, abrindo grande no
/// visor. Arquivo grande e tipo errado voltam com a frase; sem permissão, o bloco não aparece. Sobre a prévia. Dados fictícios.
/// </summary>
public class ExamesTrazidosTelaTests : ContextoDasTelas
{
    private static readonly byte[] Pdf = "%PDF-1.4 exame fictício"u8.ToArray();

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static IRenderedComponent<InputFile> Campo(IRenderedFragment t, string id) =>
        t.FindComponents<InputFile>().Single(c => c.Instance.AdditionalAttributes?.TryGetValue("id", out var v) == true && (string)v == id);

    private IRenderedComponent<ExamesDoAgendamento> Bloco(Guid? agendamento = null) =>
        RenderComponent<ExamesDoAgendamento>(p => p.Add(x => x.AgendamentoId, agendamento ?? Guid.NewGuid()).Add(x => x.PacienteId, Guid.NewGuid()).Add(x => x.Id, "t"));

    [Fact]
    public void Na_recepcao_do_dia_o_detalhe_anexa_varios_exames_de_uma_vez_e_lista_com_quem_enviou()
    {
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "recepcao").Should().BeTrue();
        var t = RenderComponent<RecepcaoDoDia>();
        Esperar(t, () => t.FindAll("tr[data-linha]").Count > 0);
        NaFila(t, () => t.FindAll("tr[data-linha]")[0].Click());
        Esperar(t, () => t.FindAll("[data-exames-do-agendamento]").Count == 1);
        t.Find("[data-exames-do-agendamento]").GetAttribute("data-exames-do-agendamento").Should().Be("0");

        NaFila(t, () => Campo(t, "rd-exames-arquivos").UploadFiles(
            InputFileContent.CreateFromBinary(Pdf, "hemograma-ficticio.pdf", contentType: "application/pdf"),
            InputFileContent.CreateFromBinary(Png, "foto-do-exame.png", contentType: "image/png")));

        Esperar(t, () => t.Find("[data-exames-do-agendamento]").GetAttribute("data-exames-do-agendamento") == "2");
        var itens = t.FindAll("[data-exames-do-agendamento] [data-exame]");
        itens.Select(i => i.TextContent).Should().Contain(x => x.Contains("hemograma-ficticio")).And.Contain(x => x.Contains("foto-do-exame"));
        itens.Should().OnlyContain(i => i.TextContent.Contains(CDML.Web.Previa.BancoDaPrevia.Usuaria));
        // A recepção vê as evoluções por permissão (nasce com ela): vê também os exames, numa aba nova, com a leitura registrada.
        t.FindAll("[data-exames-do-agendamento] a[data-acao=ver-exame]").Should().HaveCount(2)
            .And.OnlyContain(a => a.GetAttribute("href")!.StartsWith("consultorio/anexos/", StringComparison.Ordinal) && a.GetAttribute("target") == "_blank");
        t.FindAll("[data-exames-erros]").Should().BeEmpty();
    }

    [Fact]
    public void Arquivo_grande_e_tipo_errado_voltam_com_a_frase_e_o_resto_entra()
    {
        var t = Bloco();
        Esperar(t, () => t.FindAll("[data-exames-do-agendamento]").Count == 1);
        var grande = new byte[ExamesDoAgendamento.TamanhoMaximo + 1];
        Pdf.CopyTo(grande, 0);
        NaFila(t, () => Campo(t, "t-exames-arquivos").UploadFiles(
            InputFileContent.CreateFromBinary(grande, "exame-enorme.pdf", contentType: "application/pdf"),
            InputFileContent.CreateFromText("não é exame", "anotacao.txt"),
            InputFileContent.CreateFromBinary(Pdf, "laudo-ficticio.pdf", contentType: "application/pdf")));

        Esperar(t, () => t.FindAll("[data-exames-erros]").Count == 1);
        var erros = t.Find("[data-exames-erros]").TextContent;
        erros.Should().Contain("exame-enorme.pdf: passa de 10 MB").And.Contain($"anotacao.txt: {ArquivoAceito.FraseDoFormato}");
        t.Find("[data-exames-do-agendamento]").GetAttribute("data-exames-do-agendamento").Should().Be("1", "o PDF certo entrou");
    }

    [Fact]
    public void No_toque_ha_o_fotografar_com_a_camera_e_o_campo_aceita_varios()
    {
        var t = Bloco();
        Esperar(t, () => t.FindAll("[data-exames-camera]").Count == 1);
        var camera = t.Find("[data-exames-camera] input[type=file]");
        (camera.GetAttribute("capture"), camera.GetAttribute("accept")).Should().Be(("environment", "image/jpeg,image/png"));
        var arquivos = t.Find("[data-exames-arquivos]");
        arquivos.HasAttribute("multiple").Should().BeTrue();
        arquivos.GetAttribute("accept").Should().Be(".pdf,.jpg,.jpeg,.png");
    }

    [Fact]
    public void Sem_permissao_de_anexar_nem_de_abrir_o_bloco_nao_aparece()
    {
        Services.GetRequiredService<CDML.Web.Previa.VerComoNaPrevia>().Escolher(CDML.Web.Previa.UsuarioDaPrevia.IdFixo, "financeiro").Should().BeTrue();
        var t = Bloco();
        // Espera a leitura terminar (o bloco vazio antes da leitura não prova nada).
        var lido = typeof(ExamesDoAgendamento).GetField("_exames", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        t.WaitForState(() => lido.GetValue(t.Instance) is not null);
        t.FindAll("[data-exames-do-agendamento]").Should().BeEmpty();
        t.FindComponents<InputFile>().Should().BeEmpty();
    }

    [Fact]
    public async Task No_atendimento_o_medico_ve_as_miniaturas_e_abre_o_exame_grande_no_visor()
    {
        var falso = new SoDoAtendimento();
        Services.Replace(ServiceDescriptor.Scoped<IServicoDosExamesTrazidos>(_ => falso));
        VerComoProfissional();
        var consultorio = Services.GetRequiredService<IConsultorioNaTela>();
        var paciente = Guid.NewGuid();
        var horario = Guid.NewGuid();
        var pdf = await consultorio.AnexarAsync(new AnexoInformado(paciente, null, TipoDeAnexo.ResultadoDeExame, "hemograma-ficticio", null, "hemograma-ficticio.pdf",
            "application/pdf", horario), new MemoryStream(Pdf));
        var foto = await consultorio.AnexarAsync(new AnexoInformado(paciente, null, TipoDeAnexo.ResultadoDeExame, "foto-do-exame", null, "foto-do-exame.png", "image/png", horario),
            new MemoryStream(Png));
        pdf.Ok.Should().BeTrue(pdf.Mensagem);
        foto.Ok.Should().BeTrue(foto.Mensagem);
        var anexos = await consultorio.AnexosAsync(paciente);
        falso.Itens = anexos;

        var t = RenderComponent<ExamesTrazidosNoAtendimento>(p => p.Add(x => x.AtendimentoId, Guid.NewGuid()));
        Esperar(t, () => t.FindAll("[data-exame-trazido]").Count == 2);
        t.Find("[data-exames-trazidos]").GetAttribute("data-exames-trazidos").Should().Be("2");
        t.FindAll(".exames-trazidos__miniatura img").Single().GetAttribute("src").Should().StartWith("consultorio/anexos/").And.EndWith("/miniatura");

        var doPdf = anexos.Single(a => a.TipoDeConteudo == "application/pdf").Id;
        NaFila(t, () => t.Find($"[data-exame-trazido='{doPdf}']").Click());
        Esperar(t, () => t.FindAll("[data-visor=pdf]").Count == 1);
    }

    /// <summary>Os exames de um horário (a regra de quem vê é do motor; aqui só o desenho do atendimento).</summary>
    private sealed class SoDoAtendimento : IServicoDosExamesTrazidos
    {
        public IReadOnlyList<AnexoNaTela> Itens { get; set; } = [];

        public Task<ExamesDoHorario> DoAgendamentoAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(new ExamesDoHorario(false, true, Itens));

        public Task<IReadOnlyList<AnexoNaTela>> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default) => Task.FromResult(Itens);

        public Task<Resultado> ApagarAsync(Guid anexoId, string? motivo, CancellationToken ct = default) => Task.FromResult(Resultado.Ok());

        public Task<ArquivoDoAnexo?> MiniaturaAsync(Guid anexoId, CancellationToken ct = default) => Task.FromResult<ArquivoDoAnexo?>(null);
    }
}
