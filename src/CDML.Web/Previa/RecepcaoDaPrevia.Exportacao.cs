using CDML.Aplicacao.Implantacao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>A exportação na prévia: o serviço de verdade sobre os dados fictícios da prévia.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IExportacaoNaTela Exportacao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ExportacaoSobreOMotor(new ServicoDaExportacaoCompleta(dados, usuario, relogio));
    }
}
