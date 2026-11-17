using CDML.Aplicacao.Consultorio;

namespace CDML.Web.Telas.Consultorio.Documentos;

/// <summary>
/// Para onde o "Reimprimir" da ficha leva cada item do histórico: a mesma página limpa da emissão, com o conteúdo gravado.
/// Nulo para o que não se imprime (evolução, adendo, ficha estruturada, anexo).
/// </summary>
public static class Reimpressao
{
    public static string? Endereco(ItemDoHistorico item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.AtendimentoId is not { } at)
        {
            return null;
        }

        return item.Tipo switch
        {
            TipoNoHistorico.Prescricao => $"consultorio/imprimir/{at}?doc=receita&id={item.Id}",
            TipoNoHistorico.Atestado => $"consultorio/imprimir/{at}?doc=atestado&id={item.Id}",
            TipoNoHistorico.PedidoDeExame => $"consultorio/imprimir/{at}?doc=exames",
            TipoNoHistorico.Documento => $"consultorio/documento/{item.Id}",
            _ => null,
        };
    }
}
