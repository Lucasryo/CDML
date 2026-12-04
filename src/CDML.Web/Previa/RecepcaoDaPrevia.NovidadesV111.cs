using CDML.Aplicacao.Recursos;

namespace CDML.Web.Previa;

/// <summary>v111, "O que há de novo" na prévia: o serviço de verdade sobre os dados fictícios (a marca de visto fica em memória).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IServicoDeNovidades NovidadesV111(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDeNovidades(dados, usuario, relogio);
    }
}
