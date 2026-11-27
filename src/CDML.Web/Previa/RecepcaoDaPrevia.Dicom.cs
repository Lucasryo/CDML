using CDML.Aplicacao.Consultorio.Dicom;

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
        return new ServicoDeExamesDicom(dados, usuario, relogio, ArquivosEmMemoria,
            sp.GetService<FilaDeExamesDicom>() ?? FilaDosTestes.Value,
            sp.GetService<IGeradorDePdfDoExameDicom>() ?? new CDML.Integracoes.Dicom.PdfDoExameDicom());
    }
}
