namespace CDML.Aplicacao.Gestao;

/// <summary>De onde vem a linha: a trilha das ações, o registro de quem leu o prontuário ou a trilha de acesso.</summary>
public enum FonteDaAuditoria
{
    Acao = 1,
    LeituraDoProntuario = 2,
    Acesso = 3,
}

/// <summary>A área da ação, para o filtro e o selo da linha.</summary>
public enum AreaDaAuditoria
{
    Agenda = 1,
    Financeiro = 2,
    Faturamento = 3,
    Estornos = 4,
    Prontuario = 5,
    Acesso = 6,
    Cadastros = 7,
    Relacionamento = 8,
    Outros = 9,
}

/// <summary>
/// O filtro da auditoria: o período (obrigatório, até <see cref="ConsultasDaAuditoria.PeriodoMaximoEmDias"/> dias), a pessoa que
/// fez, a área, o paciente e o texto. <paramref name="Pagina"/> começa em 1.
/// </summary>
public sealed record FiltroDaAuditoria(DateOnly De, DateOnly Ate, Guid? UsuarioId = null, AreaDaAuditoria? Area = null, Guid? PacienteId = null,
    string? Busca = null, int Pagina = 1, int PorPagina = 50);

/// <summary>
/// Uma linha da auditoria. <paramref name="Texto"/> já vem sem conteúdo clínico (<see cref="RegrasDaAuditoria.TextoSemDadoClinico"/>);
/// <paramref name="Antes"/> e <paramref name="Depois"/>, quando o registro traz a troca ("ligado → desligado").
/// </summary>
public sealed record LinhaDaAuditoria(string Chave, FonteDaAuditoria Fonte, DateTimeOffset Quando, string Quem, Guid? QuemId, AreaDaAuditoria Area,
    string Acao, string Texto, string? Entidade, Guid? EntidadeId, Guid? PacienteId, string? Paciente, string? Motivo, string? Antes, string? Depois,
    string? Origem);

public sealed record PaginaDaAuditoria(IReadOnlyList<LinhaDaAuditoria> Itens, int Total, int Pagina, int PorPagina)
{
    public int Paginas => Math.Max(1, (Total + PorPagina - 1) / PorPagina);
}

/// <summary>Quem aparece no filtro "Pessoa": os usuários do sistema, ativos ou não.</summary>
public sealed record PessoaDaAuditoria(Guid Id, string Nome, bool Ativo);

/// <summary>A auditoria da clínica (Gestão › Auditoria). Pede <see cref="PermissoesDaGestao.VerAuditoria"/>.</summary>
public interface IConsultasDaAuditoria
{
    /// <summary>Uma página da linha do tempo, da mais nova à mais antiga, com o total do filtro.</summary>
    Task<PaginaDaAuditoria> ListarAsync(FiltroDaAuditoria filtro, CancellationToken ct = default);

    /// <summary>
    /// Tudo o que o filtro acha (até <see cref="ConsultasDaAuditoria.MaximoNaExportacao"/> linhas), para o CSV e o PDF. A exportação
    /// fica na própria trilha (quem exportou e o filtro).
    /// </summary>
    Task<IReadOnlyList<LinhaDaAuditoria>> ExportarAsync(FiltroDaAuditoria filtro, string formato, CancellationToken ct = default);

    Task<IReadOnlyList<PessoaDaAuditoria>> PessoasAsync(CancellationToken ct = default);

    /// <summary>Os pacientes cujo nome tem o termo (com ou sem acento), para o filtro "Paciente". Até 20.</summary>
    Task<IReadOnlyList<PessoaDaAuditoria>> PacientesAsync(string termo, CancellationToken ct = default);
}
