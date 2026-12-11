using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Previa;

/// <summary>
/// O exame DICOM na prévia (rodada v84): o serviço de verdade (<see cref="ServicoDeExamesDicom"/>) sobre os dados fictícios e os arquivos
/// em memória da prévia. Na prévia rodando (tools/previa.sh), a fila e o segundo plano são os do sistema (AddDicom: o zip é lido de
/// verdade); nos testes de tela, sem o segundo plano, a fila é só da prévia e nada é processado.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private static readonly Lazy<FilaDeExamesDicom> FilaDosTestes = new(() => new FilaDeExamesDicom());

    public IServicoDeExamesDicom ExamesDicom(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var servico = new ServicoDeExamesDicom(dados, usuario, relogio, ArquivosEmMemoria,
            sp.GetService<FilaDeExamesDicom>() ?? FilaDosTestes.Value,
            sp.GetService<IGeradorDePdfDoExameDicom>() ?? new CDML.Integracoes.Dicom.PdfDoExameDicom());
        return new DicomNaMemoria(servico, dados);
    }

    /// <summary>
    /// O banco grava as imagens junto com o exame (filhas do ExameDicom); a memória da prévia só guarda o que foi adicionado. Depois de
    /// guardar, as imagens entram na tabela delas, para a folha A4 e as imagens abrirem na prévia como abrem no sistema.
    /// </summary>
    private sealed class DicomNaMemoria(ServicoDeExamesDicom servico, DadosEmMemoria dados) : IServicoDeExamesDicom
    {
        public async Task<Resultado<ExameDicomGuardado>> GuardarAsync(Guid importacaoId, EscolhaDoExameDicom escolha, CancellationToken ct = default)
        {
            var r = await servico.GuardarAsync(importacaoId, escolha, ct);
            if (r.Sucesso && r.Valor is { } g && dados.Ler<ExameDicom>().FirstOrDefault(e => e.Id == g.ExameId) is { } exame)
            {
                foreach (var img in exame.Imagens.Where(i => !dados.Ler<ImagemDoExameDicom>().Any(x => ReferenceEquals(x, i)))) dados.Por(img);
            }
            return r;
        }

        public Task<Resultado<Guid>> ReceberAsync(Guid? pacienteId, Guid? atendimentoId, Stream zip, string nomeDoArquivo, CancellationToken ct = default) =>
            servico.ReceberAsync(pacienteId, atendimentoId, zip, nomeDoArquivo, ct);
        public Task<ImportacaoDicomNaTela?> ImportacaoAsync(Guid importacaoId, CancellationToken ct = default) => servico.ImportacaoAsync(importacaoId, ct);
        public Task<Stream?> MiniaturaAsync(Guid importacaoId, string imagemId, CancellationToken ct = default) => servico.MiniaturaAsync(importacaoId, imagemId, ct);
        public Task<Resultado> CancelarAsync(Guid importacaoId, CancellationToken ct = default) => servico.CancelarAsync(importacaoId, ct);
        public Task<SugestaoDePacienteDicom?> SugerirPacienteAsync(Guid importacaoId, CancellationToken ct = default) => servico.SugerirPacienteAsync(importacaoId, ct);
        public Task<Resultado> EscolherPacienteAsync(Guid importacaoId, Guid pacienteId, CancellationToken ct = default) => servico.EscolherPacienteAsync(importacaoId, pacienteId, ct);
        public Task<IReadOnlyList<ExameDicomRecente>> RecentesAsync(int quantos = 30, CancellationToken ct = default) => servico.RecentesAsync(quantos, ct);
        public Task<IReadOnlyList<ExameDicomNaLista>> ExamesAsync(Guid pacienteId, CancellationToken ct = default) => servico.ExamesAsync(pacienteId, ct);
        public Task<FolhaDoExameDicom?> FolhaAsync(Guid exameId, CancellationToken ct = default) => servico.FolhaAsync(exameId, ct);
        public Task<Stream?> ImagemAsync(Guid exameId, int ordem, CancellationToken ct = default) => servico.ImagemAsync(exameId, ordem, ct);
        public Task<Stream?> PdfAsync(Guid exameId, CancellationToken ct = default) => servico.PdfAsync(exameId, ct);
        public Task<Resultado> MoverAsync(Guid exameId, Guid pacienteId, string? motivo, CancellationToken ct = default) => servico.MoverAsync(exameId, pacienteId, motivo, ct);
        public Task<Resultado> RemoverAsync(Guid exameId, string? motivo, CancellationToken ct = default) => servico.RemoverAsync(exameId, motivo, ct);
    }
}
