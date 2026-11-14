using CDML.Aplicacao.Faturamento;

namespace CDML.Web.Contratos;

/// <summary>
/// A fila das senhas de autorização na tela. A regra mora no motor (FilaDeAutorizacoes, Conferencia e
/// IServicoDeGuias.InformarAutorizacaoAsync); a ligação só traduz.
/// </summary>
public interface IAutorizacoesNaTela
{
    Task<FilaDasAutorizacoes> ListarAsync(CancellationToken ct = default);

    /// <summary>Grava a senha, a data e a validade na guia. Recusado = nada gravado, com a frase junto do campo (Senha, Data, Validade).</summary>
    Task<ResultadoDaAcao> InformarAsync(Guid guiaId, DadosDaAutorizacao dados, CancellationToken ct = default);
}

/// <summary>
/// Glosas e recursos na tela: só o que o motor garante (a glosa registrada no retorno, o prazo pelo cadastro do convênio
/// e a perda aprovada). Envio de recurso, etapas e valor recuperado não existem no motor e não aparecem aqui.
/// </summary>
public interface IGlosasNaTela
{
    Task<FilaDeGlosasERecursos> ListarAsync(CancellationToken ct = default);

    /// <summary>A guia com a trilha (o histórico do painel); nula se não existe mais.</summary>
    Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default);

    /// <summary>Dá a glosa como perda (sem volta): pede Faturamento.AprovarPerda e o motivo (campo Motivo).</summary>
    Task<ResultadoDaAcao> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default);
}
