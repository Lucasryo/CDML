using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Recursos;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// v115: a teleconsulta na prévia. O motor de verdade (ServicoDaTeleconsulta) sobre os dados fictícios da recepção, com a sala da
/// configuração (sem Teleconsulta__Adaptador, nenhuma: a prévia não chama ninguém). Desligada por padrão, como no sistema: a
/// prévia não semeia teleconsulta nem liga o recurso.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDaTeleconsulta Teleconsulta(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDaTeleconsulta(dados, usuario, relogio, sp.GetService<ISalaDeVideo>() ?? new SemSalaDeVideo(),
            sp.GetService<ConfiguracaoDaTeleconsulta>() ?? new ConfiguracaoDaTeleconsulta(),
            sp.GetService<IServicoDeRecursos>());
    }
}
