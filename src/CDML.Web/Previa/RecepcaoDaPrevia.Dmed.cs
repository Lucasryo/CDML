using CDML.Aplicacao.Financeiro.Dmed;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>A DMED na prévia: o serviço de verdade sobre os recebimentos do balcão da prévia (dados fictícios).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IDmedNaTela Dmed(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new DmedSobreOMotor(new ServicoDaDmed(dados, usuario, relogio));
    }
}
