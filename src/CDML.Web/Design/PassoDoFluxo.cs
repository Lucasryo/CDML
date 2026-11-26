namespace CDML.Web.Design;

/// <summary>Onde um passo do fluxo guiado está: falta fazer, feito, ou a pessoa pulou (pular só adia; o passo continua faltando).</summary>
public enum SituacaoNoFluxo
{
    Falta,
    Feito,
    Pulado,
}

/// <summary>Um passo da lista do fluxo guiado (FluxoGuiado com Passos): o nome curto e a situação, que vem de quem conhece a regra.</summary>
public sealed record PassoDoFluxo(string Id, string Nome, SituacaoNoFluxo Situacao = SituacaoNoFluxo.Falta);

/// <summary>
/// Uma linha conferida do fluxo (ConferidosDoFluxo): o que o sistema já checou ("CPF confere") ou já fez ("R$ 280,00 recebido"),
/// com o detalhe em cinza. Ok falso é o que não confere: o texto diz o que fazer.
/// </summary>
public sealed record ItemConferido(string Texto, string? Apoio = null, bool Ok = true);
