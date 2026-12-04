using CDML.Aplicacao.Recepcao.RiscoDeFalta;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>v111, "Confirmar primeiro" na prévia: o motor de verdade sobre os dados fictícios.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IRiscoDeFaltaNaTela RiscoDeFalta(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RiscoDeFaltaSobreOMotor(new ServicoDoRiscoDeFalta(dados, usuario, relogio, _calendario, sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>()));
    }
}
