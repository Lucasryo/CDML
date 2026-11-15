using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Analise;

/// <summary>
/// As permissões da análise. Ver os Indicadores (e a meta dentro deles) segue as permissões de ver do financeiro e do
/// faturamento; aqui fica só o que é da análise. Sem perfil de partida: o Gestor (que tem todas) é quem informa a meta, e
/// o gestor pode dar a permissão a outra pessoa na tela de acessos.
/// </summary>
public static class PermissoesDaAnalise
{
    /// <summary>Informar e alterar a meta de receita da semana e do mês.</summary>
    [Permissao("Indicadores", "definir a meta de receita",
        Descricao = "Informar e alterar a meta de receita semanal e mensal. Cada mudança fica no histórico, com o motivo.")]
    public const string DefinirMeta = "Analise.DefinirMeta";
}
