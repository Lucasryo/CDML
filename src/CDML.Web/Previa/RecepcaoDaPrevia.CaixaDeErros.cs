using CDML.Aplicacao.Situacao;

namespace CDML.Web.Previa;

/// <summary>v113, caixa de erros na prévia: o serviço de verdade sobre os dados em memória (os erros da própria prévia aparecem ali).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDaCaixaDeErros CaixaDeErros(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDaCaixaDeErros(dados, usuario, relogio);
    }
}
