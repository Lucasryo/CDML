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
/// Glosas e recursos na tela: a glosa registrada no retorno (já abatida do recebível), o prazo pelo cadastro do convênio, o
/// recurso em três passos (preparo, envio registrado, resposta) e a perda aprovada. O sistema NÃO envia nada ao convênio: a
/// pessoa recorre no portal e registra aqui a data e o protocolo. A regra mora no motor (IServicoDeGuias, FilaDeGlosas).
/// </summary>
public interface IGlosasNaTela
{
    Task<FilaDeGlosasERecursos> ListarAsync(CancellationToken ct = default);

    /// <summary>A guia com a trilha (o histórico do painel); nula se não existe mais.</summary>
    Task<DetalheDaGuia?> DetalheAsync(Guid guiaId, CancellationToken ct = default);

    /// <summary>Dá a glosa como perda (sem volta): pede Faturamento.AprovarPerda e o motivo (campo Motivo).</summary>
    Task<ResultadoDaAcao> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default);

    /// <summary>Prepara o recurso (ou reescreve a justificativa em preparo). Campo: Justificativa.</summary>
    Task<ResultadoDaAcao> PrepararRecursoAsync(Guid guiaId, string? justificativa, CancellationToken ct = default);

    /// <summary>Registra que o recurso foi feito no portal do convênio. Campos: Data, Protocolo.</summary>
    Task<ResultadoDaAcao> RegistrarEnvioAsync(Guid guiaId, DateOnly? data, string? protocolo, CancellationToken ct = default);

    /// <summary>Registra a resposta do convênio (o recuperado volta ao recebível). Campos: Data, Resultado, Valor.</summary>
    Task<ResultadoDaAcao> RegistrarRespostaAsync(Guid guiaId, DateOnly? data, CDML.Dominio.Faturamento.ResultadoDoRecurso? resultado, decimal? valor, CancellationToken ct = default);
}
