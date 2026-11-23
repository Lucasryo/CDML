using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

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
            // Documento sem atendimento (Documentos › Novo documento): a folha abre pelo id do documento.
            return item.Tipo switch
            {
                TipoNoHistorico.Prescricao => $"consultorio/imprimir/documento/{item.Id}?doc=receita",
                TipoNoHistorico.Atestado => $"consultorio/imprimir/documento/{item.Id}?doc=atestado",
                TipoNoHistorico.PedidoDeExame => $"consultorio/imprimir/documento/{item.Id}?doc=exames",
                TipoNoHistorico.Documento => $"consultorio/documento/{item.Id}",
                TipoNoHistorico.DocumentoImportado => $"consultorio/importado/{item.Id}",
                _ => null,
            };
        }

        return item.Tipo switch
        {
            // Dono, 20/11/2026: o atendimento e a evolução (com os adendos) também saem em folha A4.
            TipoNoHistorico.Atendimento => $"consultorio/atendimento/{at}/folha",
            TipoNoHistorico.Evolucao => $"consultorio/atendimento/{at}/folha/evolucao",
            TipoNoHistorico.Prescricao => $"consultorio/imprimir/{at}?doc=receita&id={item.Id}",
            TipoNoHistorico.Atestado => $"consultorio/imprimir/{at}?doc=atestado&id={item.Id}",
            TipoNoHistorico.PedidoDeExame => $"consultorio/imprimir/{at}?doc=exames",
            TipoNoHistorico.Documento => $"consultorio/documento/{item.Id}",
            TipoNoHistorico.DocumentoImportado => $"consultorio/importado/{item.Id}",
            _ => null,
        };
    }

    /// <summary>
    /// A 2ª via de um documento da central (B1): a MESMA página limpa da 1ª via, montada do registro original da emissão (que não
    /// muda depois de emitido), com a marca "2ª via" (o "/2a-via" no caminho). Nulo quando o documento não tem origem conhecida (então vale o conteúdo congelado).
    /// </summary>
    public static string? SegundaVia(DocumentoNaCentral d)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.OrigemId is not { } origem)
        {
            return null;
        }

        return d.Tipo switch
        {
            TipoNaCentral.Receita when d.AtendimentoId is { } at => $"consultorio/imprimir/{at}/2a-via?doc=receita&id={origem}",
            TipoNaCentral.Atestado when d.AtendimentoId is { } at => $"consultorio/imprimir/{at}/2a-via?doc=atestado&id={origem}",
            TipoNaCentral.PedidoDeExame when d.AtendimentoId is { } at => $"consultorio/imprimir/{at}/2a-via?doc=exames&id={origem}",
            TipoNaCentral.DeclaracaoDeComparecimento when d.AtendimentoId is { } at => $"consultorio/imprimir/{at}/2a-via?doc=declaracao",
            TipoNaCentral.Receita => $"consultorio/imprimir/documento/{origem}/2a-via?doc=receita",
            TipoNaCentral.Atestado => $"consultorio/imprimir/documento/{origem}/2a-via?doc=atestado",
            TipoNaCentral.PedidoDeExame => $"consultorio/imprimir/documento/{origem}/2a-via?doc=exames",
            TipoNaCentral.Laudo or TipoNaCentral.Encaminhamento or TipoNaCentral.TermoDeConsentimento or TipoNaCentral.ReceitaDeControleEspecial
                => $"consultorio/documento/{origem}/2a-via",
            _ => null,
        };
    }
}
