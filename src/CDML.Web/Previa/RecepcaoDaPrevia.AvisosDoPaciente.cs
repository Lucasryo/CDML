using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>v111: os avisos do paciente pelo portal na prévia: o motor de verdade sobre os dados fictícios (nada de serviço falso).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public CDML.Aplicacao.Portal.IServicoDosAvisosDoPaciente AvisosDoPaciente(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Portal.ServicoDosAvisosDoPaciente(dados, usuario, relogio, _calendario,
            sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>(), sp.GetService<CDML.Aplicacao.Recepcao.AvisosDaAgenda>());
    }
}
