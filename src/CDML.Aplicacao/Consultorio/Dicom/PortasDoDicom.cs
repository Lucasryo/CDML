namespace CDML.Aplicacao.Consultorio.Dicom;

/// <summary>Uma imagem lida do DICOM, já com a miniatura PNG na pasta da importação.</summary>
public sealed record ImagemLidaDicom(string Id, string Legenda, string ArquivoPng, int Largura, int Altura);

public sealed record SerieLidaDicom(string Id, int? Numero, string Descricao, string Modalidade, IReadOnlyList<ImagemLidaDicom> Imagens);

public sealed record EstudoLidoDicom(string Id, string Descricao, string Modalidades, DateOnly? Data, IReadOnlyList<SerieLidaDicom> Series,
    string? NumeroDoExame = null)
{
    /// <summary>"Série 2 · Axial T2" (ou só "Série 2"; sem número, a descrição).</summary>
    public static string RotuloDaSerie(SerieLidaDicom s)
    {
        ArgumentNullException.ThrowIfNull(s);
        var desc = string.IsNullOrWhiteSpace(s.Descricao) || s.Descricao == $"Série {s.Numero}" ? null : s.Descricao.Trim();
        return s.Numero is { } n ? desc is null ? $"Série {n}" : $"Série {n} · {desc}" : desc ?? "Série";
    }
}

/// <summary>O que o zip trouxe: os estudos e o paciente que o DICOM diz (o primeiro com nome).</summary>
public sealed record LeituraDoExameDicom(IReadOnlyList<EstudoLidoDicom> Estudos, int ArquivosLidos, int ArquivosIgnorados, string? NomeNoExame,
    DateOnly? NascimentoNoExame, string? IdNoExame = null);

/// <summary>O andamento: percentual (0–100) e a frase da etapa.</summary>
public sealed record AndamentoDicom(SituacaoDaImportacaoDicom Situacao, int Percentual, string Etapa);

/// <summary>Uma recusa do zip que a pessoa resolve (passa do limite, não é zip, zip perigoso): a frase vai para a tela.</summary>
public sealed class ZipDicomRecusadoException(string mensagem) : Exception(mensagem);

/// <summary>
/// Lê o zip (com ou sem DICOMDIR) dentro da pasta da importação, com os limites de <see cref="Dominio.Consultorio.RegrasDoExameDicom"/>,
/// e gera as miniaturas PNG. O adaptador (fo-dicom) mora em CDML.Integracoes.
/// </summary>
public interface IProcessadorDeExameDicom
{
    /// <exception cref="ZipDicomRecusadoException">O zip não serve (limite, zip slip, bomba, nenhum DICOM).</exception>
    Task<LeituraDoExameDicom> ProcessarAsync(string arquivoZip, string pasta, IProgress<AndamentoDicom> progresso, CancellationToken ct);
}

/// <summary>Uma imagem para a folha em PDF: o PNG (do próprio sistema) e a legenda.</summary>
public sealed record ImagemParaPdf(byte[] Png, string Legenda);

/// <summary>A folha do exame para o PDF gerado no servidor (o mesmo padrão da folha A4 dos documentos).</summary>
public sealed record FolhaParaPdf(string Clinica, string? LinhaDaClinica, string? Rodape, IReadOnlyList<CampoDaFicha> DadosDoPaciente, string Descricao,
    string Modalidade, DateOnly? DataDoExame, string? NumeroDoExame, IReadOnlyList<Dominio.Consultorio.PaginaDoExame<ImagemParaPdf>> Paginas, DateTimeOffset GeradoEm);

/// <summary>Gera o PDF da folha (A4 em pé, "Página X de Y"). Sem serviço externo.</summary>
public interface IGeradorDePdfDoExameDicom
{
    byte[] Gerar(FolhaParaPdf folha);
}
