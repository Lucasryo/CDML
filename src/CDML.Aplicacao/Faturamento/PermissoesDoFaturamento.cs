using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Faturamento;

/// <summary>Permissões do faturamento de convênios. O catálogo de acessos as acha pelo atributo.</summary>
public static class PermissoesDoFaturamento
{
    /// <summary>Ver guias, convênios, tabela de preço e totais.</summary>
    [Permissao("Faturamento", "ver", PerfisDePartida = PerfilDePartida.Faturamento | PerfilDePartida.Financeiro)]
    public const string Ver = "Faturamento.Ver";

    /// <summary>Criar, editar, conferir e cancelar guias.</summary>
    [Permissao("Guias", "lançar", PerfisDePartida = PerfilDePartida.Faturamento)]
    public const string Lancar = "Faturamento.Lancar";

    /// <summary>Dar baixa com o número do portal, corrigir o número e registrar o retorno da operadora.</summary>
    [Permissao("Guias", "baixar", PerfisDePartida = PerfilDePartida.Faturamento)]
    public const string Baixar = "Faturamento.Baixar";

    /// <summary>Convênios, regras, prazos e tabela de preço.</summary>
    [Permissao("Convênios e preços", "configurar")]
    public const string Configurar = "Faturamento.Configurar";

    /// <summary>Dar glosa como perda (exceção ao recurso). Só a gestora, pelo contexto da cliente.</summary>
    [Permissao("Glosas", "aprovar perda")]
    public const string AprovarPerda = "Faturamento.AprovarPerda";
}
