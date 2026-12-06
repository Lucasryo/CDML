using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>O orçamento enviado ao portal na prévia: o motor de verdade sobre os dados fictícios, com o PIX estático da prévia.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public CDML.Aplicacao.Portal.IServicoDoOrcamentoNoPortal OrcamentoNoPortal(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Portal.ServicoDoOrcamentoNoPortal(dados, usuario, relogio, _calendario, Pix(sp), sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>());
    }
}
