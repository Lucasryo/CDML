using CDML.Aplicacao.Recepcao;
using CDML.Web.Design;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// U5 (teste de uso 01/12): na lista do dia, só o "Chegou" da linha de agora (ou da próxima) é botão cheio; os outros ficam em
/// contorno. Uma ação principal por vista. A escolha mora em RotulosDaRecepcao.ChegadaEmDestaque (testada); aqui só se liga.
/// Arquivo à parte: a RecepcaoDoDia.razor é grande e não cresce (conferir-tamanho).
/// </summary>
public partial class RecepcaoDoDia
{
    private bool PodeChegar(AgendamentoNaTela a) => a.Aberto && a.Data == Relogio.Hoje && Usuario.Pode(P.RegistrarChegada);

    private string TipoDoChegou(AgendamentoNaTela a, DateTimeOffset agora) =>
        _leitura.Dado is { } fila && RotulosDaRecepcao.ChegadaEmDestaque(fila.Itens, TimeOnly.FromDateTime(Formato.NaClinica(agora).DateTime), PodeChegar) == a.AgendamentoId
            ? "principal" : "secundario";
}
