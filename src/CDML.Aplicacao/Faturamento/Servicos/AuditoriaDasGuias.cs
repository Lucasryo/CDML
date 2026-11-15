using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>Uma guia (rascunho ou pronta) já conferida: as pendências (bloqueiam) e os avisos (não bloqueiam) da conferência.</summary>
public sealed record GuiaConferida(Guid GuiaId, long Numero, string Paciente, DateOnly DataDoAtendimento, Guid ConvenioId, string Convenio, decimal Valor, SituacaoDaGuia Situacao,
    IReadOnlyList<PendenciaDaGuia> Pendencias, IReadOnlyList<AvisoDaGuia> Avisos);

/// <summary>
/// A auditoria das guias, num lugar só: junta o que a conferência achou em cada guia por regra (o código da pendência ou do
/// aviso) e convênio, e conta os números do topo. Não decide nada de novo: toda pendência bloqueia e todo aviso é atenção,
/// como na conferência.
/// </summary>
public static class AuditoriaDasGuias
{
    private static readonly Dictionary<string, string> Regras = new()
    {
        [CodigosDePendencia.ConvenioPausado] = "Convênio pausado",
        [CodigosDePendencia.ConvenioEncerrado] = "Convênio encerrado",
        [CodigosDePendencia.AtendimentoFuturo] = "Data do atendimento no futuro",
        [CodigosDePendencia.CarteirinhaAusente] = "Carteirinha não informada",
        [CodigosDePendencia.CarteirinhaVencida] = "Carteirinha vencida antes do atendimento",
        [CodigosDePendencia.AutorizacaoAusente] = "Autorização exigida sem senha",
        [CodigosDePendencia.AutorizacaoVencida] = "Senha vencida antes do atendimento",
        [CodigosDePendencia.DataDaAutorizacaoAusente] = "Autorização sem data",
        [CodigosDePendencia.ItemSemPreco] = "Procedimento sem preço na tabela do convênio",
        [CodigosDePendencia.ConsultaComMaisDeUmItem] = "Guia de consulta com mais de um procedimento",
        [CodigosDePendencia.TipoDeConsultaAusente] = "Tipo da consulta não informado",
        [CodigosDePendencia.TipoDeAtendimentoAusente] = "Tipo de atendimento não informado",
        [CodigosDePendencia.ProfissionalIncompleto] = "Profissional incompleto",
        [CodigosDePendencia.ConselhoInvalido] = "Conselho do profissional fora da tabela do TISS",
        [CodigosDePendencia.UfInvalida] = "UF do conselho inválida",
        [CodigosDePendencia.CboInvalido] = "CBO do profissional inválido",
        [CodigosDePendencia.NumeroNoConselhoLongo] = "Número no conselho longo demais",
        [CodigosDePendencia.ValorAcimaDoLimite] = "Valor acima do que o TISS aceita",
        [CodigosDeAviso.PossivelRepeticao] = "Possível guia repetida",
        [CodigosDeAviso.PrecoAlterado] = "Preço mudou na tabela desde a última conferência",
    };

    /// <summary>A regra em uma frase geral, pelo código. Código sem frase cadastrada aparece como veio (e o teste reprova).</summary>
    public static string Regra(string codigo) => Regras.TryGetValue(codigo, out var frase) ? frase : codigo;

    /// <summary>
    /// Os achados (as que bloqueiam primeiro; dentro de cada efeito, a que segura mais guias primeiro) e os números do topo.
    /// Uma guia entra uma vez em cada regra que a segura, com a primeira frase daquela regra para ela.
    /// </summary>
    public static ResultadoDaAuditoria Montar(IEnumerable<GuiaConferida> guias)
    {
        ArgumentNullException.ThrowIfNull(guias);
        var todas = guias.ToList();
        var ocorrencias = todas.SelectMany(g =>
            g.Pendencias.GroupBy(p => p.Codigo).Select(p => (Codigo: p.Key, Efeito: EfeitoDaRegra.Bloqueia, Guia: g, Frase: p.First().Texto))
                .Concat(g.Avisos.GroupBy(a => a.Codigo).Select(a => (Codigo: a.Key, Efeito: EfeitoDaRegra.Atencao, Guia: g, Frase: a.First().Texto))));
        var achados = ocorrencias.GroupBy(o => (o.Codigo, o.Efeito, o.Guia.ConvenioId))
            .Select(x => new AchadoDaAuditoria(x.Key.Codigo, Regra(x.Key.Codigo), x.Key.Efeito, x.Key.ConvenioId, x.First().Guia.Convenio,
                x.OrderBy(o => o.Guia.Numero).Select(o => new GuiaNaAuditoria(o.Guia.GuiaId, o.Guia.Numero, o.Guia.Paciente, o.Guia.DataDoAtendimento, o.Guia.Valor, o.Frase)).ToList()))
            .OrderBy(a => a.Efeito).ThenByDescending(a => a.Guias.Count).ThenBy(a => a.Regra, StringComparer.Ordinal).ThenBy(a => a.Convenio, StringComparer.Ordinal)
            .ToList();
        var sem = todas.Where(g => g.Pendencias.Count == 0).ToList();
        var com = todas.Where(g => g.Pendencias.Count > 0).ToList();
        return new ResultadoDaAuditoria(
            new ResumoDaAuditoria(todas.Count, todas.Select(g => g.ConvenioId).Distinct().Count(), sem.Count, sem.Sum(g => g.Valor), sem.Count(g => g.Situacao == SituacaoDaGuia.Pronta),
                com.Count, com.Sum(g => g.Valor), todas.Count(g => g.Avisos.Count > 0)),
            achados);
    }
}
