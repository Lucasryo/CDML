using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Cadastros.Profissionais;

/// <summary>Um cadastro que parece ser o da pessoa que está sendo cadastrada: "Já existe: Fulano · CRM … · N agendamentos".</summary>
/// <param name="MesmoRegistro">O mesmo conselho, número e UF: não dá para cadastrar outro; só usar este.</param>
public sealed record ProfissionalParecido(Guid ProfissionalId, string Nome, string Registro, bool Ativo, int Agendamentos, bool TemAcesso, bool MesmoRegistro);

/// <summary>Dois cadastros ativos que parecem a mesma pessoa (o aviso "possível duplicado" da Equipe).</summary>
public sealed record ParDeDuplicados(Guid ProfissionalId, Guid ParecidoComId, string ParecidoComNome);

/// <summary>O que passa na junção, contado, e o que a impede (nulo: pode).</summary>
/// <param name="Passam">O que muda de cadastro, com a contagem ("agendamentos", 312).</param>
/// <param name="Avisos">O que o Master precisa saber antes de confirmar (os dois têm acesso; o que fica já tem preço próprio…).</param>
public sealed record PrevisaoDaJuncao(Guid FicaId, string FicaNome, string FicaRegistro, Guid SaiId, string SaiNome, string SaiRegistro,
    IReadOnlyList<(string OQue, int Quantos)> Passam, IReadOnlyList<string> Avisos, string? Impedimento);

/// <summary>
/// v111 (dono, 04/12/2026): o fim do profissional duplicado. Procura parecidos enquanto se cadastra, avisa na Equipe e junta dois
/// cadastros num só, como a mescla de pacientes: o que apontava para o que sai passa para o que fica; nada se apaga.
/// </summary>
public interface IProfissionaisDuplicados
{
    /// <summary>Faturamento.Ver ou Acesso.Gerenciar. Os cadastros parecidos com o que foi digitado (o que está em branco não conta).</summary>
    Task<IReadOnlyList<ProfissionalParecido>> ParecidosAsync(string? nome, string? conselho, string? numero, string? uf, Guid? exceto = null, CancellationToken ct = default);

    /// <summary>Faturamento.Ver ou Acesso.Gerenciar. Os pares de cadastros (ao menos um ativo) que parecem a mesma pessoa.</summary>
    Task<IReadOnlyList<ParDeDuplicados>> PossiveisDuplicadosAsync(CancellationToken ct = default);

    /// <summary>Acesso.Gerenciar (o Master). O que vai mudar, contado, antes de confirmar.</summary>
    Task<Resultado<PrevisaoDaJuncao>> PreverAsync(Guid ficaId, Guid saiId, CancellationToken ct = default);

    /// <summary>Acesso.Gerenciar. Junta: tudo de <paramref name="saiId"/> passa para <paramref name="ficaId"/>; o que sai fica desativado. Campo: motivo.</summary>
    Task<Resultado> JuntarAsync(Guid ficaId, Guid saiId, string? motivo, CancellationToken ct = default);

    /// <summary>Faturamento.Configurar ou Acesso.Gerenciar. "É outra pessoa": o aviso dos dois não volta; fica na trilha.</summary>
    Task<Resultado> SaoPessoasDiferentesAsync(Guid profissionalId, Guid outroId, CancellationToken ct = default);
}
