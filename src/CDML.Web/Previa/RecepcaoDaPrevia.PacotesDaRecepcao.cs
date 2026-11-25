using CDML.Aplicacao.Financeiro.Particular;

namespace CDML.Web.Previa;

/// <summary>
/// Os pacotes de sessões da recepção na prévia (dono, 25/11/2026): o serviço de verdade sobre os dados fictícios da recepção, o
/// mesmo que a chegada e o "atendido" usam para baixar a sessão. O sino lê daqui o "pacote acabando".
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public ServicoDePacotes PacotesDaRecepcao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDePacotes(dados, usuario, relogio, _calendario);
    }
}
