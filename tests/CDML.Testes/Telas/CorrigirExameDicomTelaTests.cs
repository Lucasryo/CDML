using Bunit;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Financeiro;
using CDML.Web.Telas.Consultorio.Dicom;
using CDML.Web.Contratos;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas;

/// <summary>
/// v118 (A8, "errei e agora"): o exame de imagem guardado no paciente errado. Na ficha, o menu "…" do exame tem "Mover para outro
/// paciente" e "Remover…" (sem volta, separado), só quando o motor diz que a pessoa corrige (quem guardou ou o Master). Cada erro
/// fica junto do campo dele; ao confirmar, o pop-out fecha e a lista relê. A regra (quem, motivo, portal, PDF refeito) é do motor:
/// CorrigirExameDicomNoBancoTests. Dados fictícios.
/// </summary>
public class CorrigirExameDicomTelaTests : ContextoDasTelas
{
    private readonly DicomFalso _dicom = new();

    public CorrigirExameDicomTelaTests() => Services.Replace(ServiceDescriptor.Scoped<IServicoDeExamesDicom>(_ => _dicom));

    private IRenderedComponent<ExamesDicomDaFicha> Ficha()
    {
        var t = RenderComponent<ExamesDicomDaFicha>(p => p.Add(x => x.PacienteId, DicomFalso.Paciente).Add(x => x.Paciente, "Paciente Errada Fictícia"));
        Esperar(t, () => t.FindAll("[data-exame-dicom]").Count == _dicom.Exames.Count);
        return t;
    }

    private static void AbrirItem(IRenderedFragment t, Guid exame, string item)
    {
        NaFila(t, () => t.Find($"[data-menu-da-linha='dicom-{exame}']").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu]").Count > 0);
        NaFila(t, () => t.Find($"[data-item-do-menu={item}]").Click());
    }

    [Fact]
    public void O_menu_so_aparece_no_exame_que_a_pessoa_corrige_e_remover_fica_separado()
    {
        var t = Ficha();
        t.FindAll($"[data-exame-dicom='{DicomFalso.DeOutraPessoa}'] [data-menu-da-linha]").Should().BeEmpty("quem não guardou nem é Master não vê o menu");

        NaFila(t, () => t.Find($"[data-menu-da-linha='dicom-{DicomFalso.Meu}']").Click());
        Esperar(t, () => t.FindAll("[data-item-do-menu]").Count > 0);
        t.FindAll("[data-item-do-menu]").Select(i => i.GetAttribute("data-item-do-menu")).Should().Equal("mover-dicom", "remover-dicom");
        t.Find("[data-item-do-menu=remover-dicom]").HasAttribute("data-sem-volta").Should().BeTrue("remover não se desfaz: fica separado, em vermelho");
    }

    [Fact]
    public async Task Mover_pede_o_paciente_e_o_motivo_junto_do_campo_e_ao_confirmar_fecha_e_rele_a_lista()
    {
        var helena = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var t = Ficha();
        AbrirItem(t, DicomFalso.Meu, "mover-dicom");
        Esperar(t, () => t.FindAll("[data-dicom-mover]").Count == 1);

        NaFila(t, () => t.Find("[data-acao=confirmar-mover-dicom]").Click());
        Esperar(t, () => t.FindAll("[data-dicom-mover] [data-erro-campo]").Count == 1);
        t.Find("[data-dicom-mover] [data-erro-campo]").TextContent.Should().Contain("Escolha o paciente certo.");
        _dicom.Movidos.Should().BeEmpty("sem paciente nada vai ao motor");

        NaFila(t, () => t.Find("[data-dicom-mover] [data-busca-paciente]").Input("Helena"));
        Esperar(t, () => t.FindAll($"[data-achado='{helena.PacienteId}']").Count == 1);
        NaFila(t, () => t.Find($"[data-achado='{helena.PacienteId}']").Click());
        Esperar(t, () => t.FindAll("[data-dicom-mover] [data-erro-campo]").Count == 0);   // escolhido, a frase sai
        NaFila(t, () => t.Find("[data-acao=confirmar-mover-dicom]").Click());
        Esperar(t, () => t.FindAll("#dm-motivo-erro").Count == 1);
        t.Find("#dm-motivo-erro").TextContent.Should().Contain("Diga por que", "o motor recusa sem motivo e a frase fica junto do motivo");

        NaFila(t, () => t.Find("#dm-motivo").Input("Guardado na paciente errada"));
        NaFila(t, () => t.Find("[data-acao=confirmar-mover-dicom]").Click());
        Esperar(t, () => t.FindAll("[data-dicom-mover]").Count == 0);
        _dicom.Movidos.Should().ContainSingle().Which.Should().Be((DicomFalso.Meu, helena.PacienteId, "Guardado na paciente errada"));
        Esperar(t, () => t.FindAll($"[data-exame-dicom='{DicomFalso.Meu}']").Count == 0);
    }

    [Fact]
    public void Remover_pede_o_motivo_e_ao_confirmar_o_exame_sai_da_lista_e_voltar_nao_grava()
    {
        var t = Ficha();
        AbrirItem(t, DicomFalso.Meu, "remover-dicom");
        Esperar(t, () => t.FindAll("[data-dicom-remover]").Count == 1);
        NaFila(t, () => t.FindAll("#dicom-remover-pe button").Single(b => b.TextContent.Trim() == "Voltar").Click());
        Esperar(t, () => t.FindAll("[data-dicom-remover]").Count == 0);
        _dicom.Removidos.Should().BeEmpty("voltar não grava");

        AbrirItem(t, DicomFalso.Meu, "remover-dicom");
        Esperar(t, () => t.FindAll("[data-dicom-remover]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=confirmar-remover-dicom]").Click());
        Esperar(t, () => t.FindAll("#dr-motivo-erro").Count == 1);
        _dicom.Removidos.Should().BeEmpty();

        NaFila(t, () => t.Find("#dr-motivo").Input("Exame duplicado"));
        NaFila(t, () => t.Find("[data-acao=confirmar-remover-dicom]").Click());
        Esperar(t, () => t.FindAll("[data-dicom-remover]").Count == 0);
        _dicom.Removidos.Should().Equal((DicomFalso.Meu, "Exame duplicado"));
        Esperar(t, () => t.FindAll($"[data-exame-dicom='{DicomFalso.Meu}']").Count == 0);
        t.FindAll($"[data-exame-dicom='{DicomFalso.DeOutraPessoa}']").Should().HaveCount(1);
    }

    /// <summary>O motor de mentira: só a lista, o mover e o remover (com a mesma recusa do motivo vazio do motor de verdade).</summary>
    private sealed class DicomFalso : IServicoDeExamesDicom
    {
        public static readonly Guid Paciente = Guid.NewGuid(), Meu = Guid.NewGuid(), DeOutraPessoa = Guid.NewGuid();

        public List<ExameDicomNaLista> Exames { get; } =
        [
            new(Meu, "Ressonância fictícia do joelho", "MR", new DateOnly(2026, 12, 1), 2, 0, Guid.NewGuid(), true, "Joana Fictícia",
                new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero), PodeCorrigir: true),
            new(DeOutraPessoa, "Raio-X fictício do tórax", "CR", new DateOnly(2026, 11, 20), 1, 0, Guid.NewGuid(), false, "Outra Pessoa Fictícia",
                new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero)),
        ];

        public List<(Guid, Guid, string)> Movidos { get; } = [];
        public List<(Guid, string)> Removidos { get; } = [];

        public Task<IReadOnlyList<ExameDicomNaLista>> ExamesAsync(Guid pacienteId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ExameDicomNaLista>>([.. Exames]);

        public Task<Resultado> MoverAsync(Guid exameId, Guid pacienteId, string? motivo, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(motivo)) return Task.FromResult(Resultado.Falha("Diga por que (ex.: exame de outro paciente).", "motivo"));
            Movidos.Add((exameId, pacienteId, motivo));
            Exames.RemoveAll(e => e.Id == exameId);
            return Task.FromResult(Resultado.Ok());
        }

        public Task<Resultado> RemoverAsync(Guid exameId, string? motivo, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(motivo)) return Task.FromResult(Resultado.Falha("Diga por que (ex.: exame de outro paciente).", "motivo"));
            Removidos.Add((exameId, motivo));
            Exames.RemoveAll(e => e.Id == exameId);
            return Task.FromResult(Resultado.Ok());
        }

        public Task<Resultado<Guid>> ReceberAsync(Guid? pacienteId, Guid? atendimentoId, Stream zip, string nomeDoArquivo, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ImportacaoDicomNaTela?> ImportacaoAsync(Guid importacaoId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Stream?> MiniaturaAsync(Guid importacaoId, string imagemId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Resultado<ExameDicomGuardado>> GuardarAsync(Guid importacaoId, EscolhaDoExameDicom escolha, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Resultado> CancelarAsync(Guid importacaoId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<SugestaoDePacienteDicom?> SugerirPacienteAsync(Guid importacaoId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Resultado> EscolherPacienteAsync(Guid importacaoId, Guid pacienteId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ExameDicomRecente>> RecentesAsync(int quantos = 30, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<FolhaDoExameDicom?> FolhaAsync(Guid exameId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Stream?> ImagemAsync(Guid exameId, int ordem, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Stream?> PdfAsync(Guid exameId, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
