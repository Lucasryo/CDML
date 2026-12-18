namespace CDML.Web.Moldura;

/// <summary>Uma visão de uma porta juntada: id, rótulo da aba e o endereço (rota relativa, sem a barra inicial) da tela.</summary>
public sealed record VisaoDaPorta(string Id, string Rotulo, string Endereco);

/// <summary>Uma porta do menu que junta várias telas (dono, 28/11/2026). O menu mostra um item só; cada tela mostra as abas.</summary>
public sealed record GrupoDeVisoes(string Id, string Nome, IReadOnlyList<VisaoDaPorta> Visoes)
{
    /// <summary>Verdadeiro quando o endereço é uma das visões (o item do menu fica aceso em todas elas).</summary>
    public bool Contem(string endereco)
    {
        var caminho = endereco.Split('?', '#')[0].Trim('/');
        return Visoes.Any(v => string.Equals(v.Endereco.Split('?')[0].Trim('/'), caminho, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// As portas juntadas da Análise, da Gestão e da Configuração de dados (Chefe CDML, v88). As outras áreas declaram as delas
/// em arquivo próprio (um arquivo por área: nada de dois agentes no mesmo arquivo, lição 9).
/// </summary>
public static class PortasDaAnaliseEGestao
{
    public static readonly GrupoDeVisoes NumerosERelatorios = new("numeros", "Números e relatórios",
    [
        new("indicadores", "Indicadores", "indicadores"),
        new("relatorios", "Relatórios e RDO", "relatorios"),
        new("satisfacao", "Satisfação", CDML.Dominio.Recursos.RecursosDoPortalDepois.RotaDaSatisfacao),   // v111: só Master e Gerente (Satisfacao.Ver)
        new("metas", "Metas", CDML.Dominio.Recursos.RecursosDaGestaoV111.RotaDasMetas),   // v111
    ]);

    public static readonly GrupoDeVisoes Auditoria = new("auditoria", "Auditoria",
    [
        new("acoes", "Ações no sistema", "gestao/auditoria"),
        new("leituras", "Quem leu o prontuário", "gestao/leituras-do-prontuario"),
        new("situacao", "Situação do sistema", CDML.Dominio.Recursos.RecursosDaQualidade.RotaDaSituacao),   // v113: só o Master (Gestao.VerSituacao)
        new("erros", "Erros do sistema", CDML.Dominio.Recursos.RecursosDaQualidade.RotaDosErros),   // v113: idem
        new("recusas", "Recusas", CDML.Dominio.Recursos.RecursosDaQualidade.RotaDasRecusas),   // v114 (Bloco 3i): idem
    ]);

    public static readonly GrupoDeVisoes DadosEIntegracoes = new("dados", "Dados e integrações",
    [
        new("importar", "Importar", "configuracao/importar"),
        new("exportar", "Exportar", "configuracao/exportar"),
        new("integracoes", "Integrações", "configuracao/integracoes"),
    ]);

    // v122 (Chefe, 17/12/2026): as duas portas novas da Gestão, só para quem tem Gestão › ver o resultado / a produção.
    public static readonly GrupoDeVisoes ResultadoEProjecao = new("resultado", "Resultado e projeção",
    [
        new("resultado", "Resultado do mês", CDML.Dominio.Recursos.RecursosDaGestaoV122.RotaDoResultado),
        new("projecao", "Projeção de caixa", CDML.Dominio.Recursos.RecursosDaGestaoV122.RotaDaProjecao),
    ]);

    public static readonly GrupoDeVisoes ProducaoEAgenda = new("producao", "Produção e agenda",
    [
        new("producao", "Produção", CDML.Dominio.Recursos.RecursosDaGestaoV122.RotaDaProducao),
        new("agenda", "Ocupação e faltas", CDML.Dominio.Recursos.RecursosDaGestaoV122.RotaDaAgenda),
        new("ranking", "Ranking dos atendimentos", CDML.Dominio.Recursos.RecursosDaGestaoV122.RotaDoRanking),
    ]);

    public static IReadOnlyList<GrupoDeVisoes> Todos { get; } = [NumerosERelatorios, ResultadoEProjecao, ProducaoEAgenda, Auditoria, DadosEIntegracoes];
}
