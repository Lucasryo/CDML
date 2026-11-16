using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Cadastros.Especialidades;

// O cadastro de especialidades da clínica e o catálogo inicial (docs/decisoes/especialidades-e-exames.md).

/// <summary>O formulário da especialidade. Ordem nula: vai para o fim da lista.</summary>
public sealed record DadosDaEspecialidade(string? Nome, string? TituloDoProfissional, int? Ordem);

/// <summary>Uma especialidade como a tela mostra, com quantos profissionais e tipos de atendimento ativos a usam.</summary>
public sealed record EspecialidadeNaTela(Guid EspecialidadeId, string Nome, string? TituloDoProfissional, int Ordem, bool Ativa, int Profissionais, int Tipos);

/// <summary>O que "Carregar o catálogo inicial" fez: o que criou e o que já existia (não duplica nada).</summary>
public sealed record ResumoDoCatalogo(
    IReadOnlyList<string> EspecialidadesCriadas,
    IReadOnlyList<string> EspecialidadesQueJaExistiam,
    IReadOnlyList<string> TiposCriados,
    IReadOnlyList<string> TiposQueJaExistiam)
{
    public int Criados => EspecialidadesCriadas.Count + TiposCriados.Count;

    public int JaExistiam => EspecialidadesQueJaExistiam.Count + TiposQueJaExistiam.Count;
}

public interface IServicoDeEspecialidades
{
    /// <summary>As especialidades na ordem da clínica. Lê quem vê a recepção ou o faturamento (a escolha aparece nos dois).</summary>
    Task<IReadOnlyList<EspecialidadeNaTela>> ListarAsync(bool incluirInativas = false, CancellationToken ct = default);

    Task<Resultado<Guid>> CriarAsync(DadosDaEspecialidade dados, CancellationToken ct = default);

    /// <summary>Renomear leva o nome novo, no mesmo salvamento, a tudo que guardava o antigo (profissional, tipo, espera, retenção, retorno).</summary>
    Task<Resultado> AlterarAsync(Guid especialidadeId, DadosDaEspecialidade dados, CancellationToken ct = default);

    /// <summary>Desativar não apaga: sai da escolha; o que já foi gravado com ela continua.</summary>
    Task<Resultado> DefinirAtivaAsync(Guid especialidadeId, bool ativa, CancellationToken ct = default);

    /// <summary>Cria, do catálogo versionado, as especialidades e os exames que faltam. Idempotente: o que já existe (pelo nome) fica como está.</summary>
    Task<Resultado<ResumoDoCatalogo>> CarregarCatalogoInicialAsync(CancellationToken ct = default);
}
