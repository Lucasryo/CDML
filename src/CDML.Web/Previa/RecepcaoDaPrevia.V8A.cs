using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>A recepção v8 (parte A) na prévia: o motor de verdade sobre os dados fictícios em memória da recepção.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IRecepcaoV8ANaTela V8A(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new RecepcaoV8ASobreOMotor(new ServicoDaRecepcaoV8A(dados, usuario, relogio, _calendario));
    }
}
