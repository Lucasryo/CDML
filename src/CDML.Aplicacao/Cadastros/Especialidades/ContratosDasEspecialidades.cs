using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Cadastros.Especialidades;

// O cadastro de especialidades da clínica e o catálogo inicial (docs/decisoes/especialidades-e-exames.md).

/// <summary>O formulário da especialidade. Ordem nula: vai para o fim da lista.</summary>
/// <param name="Profissionais">v89: quem atende, escolhido entre os profissionais cadastrados (vários). Nulo: não mexe na ligação.</param>
public sealed record DadosDaEspecialidade(string? Nome, string? TituloDoProfissional, int? Ordem, IReadOnlyList<Guid>? Profissionais = null);

/// <summary>Uma especialidade como a tela mostra, com quantos profissionais e tipos de atendimento ativos a usam.</summary>
/// <param name="Profissionais">Os profissionais ativos que atendem: os ligados (v89) e os que têm esta como especialidade no cadastro.</param>
/// <param name="Ligados">v89: os profissionais escolhidos em "Quem atende".</param>
/// <param name="TextoALigar">v89: o texto antigo que não bateu com nenhum profissional (pendência).</param>
/// <param name="QuemAtende">v90: UMA fonte para a escolha, o apoio, a contagem e o Agendar: os ligados + quem tem a especialidade no cadastro (ativos).</param>
/// <param name="NomesQueAtendem">v90: os nomes de <paramref name="QuemAtende"/>, em ordem, para a linha de apoio da lista.</param>
public sealed record EspecialidadeNaTela(Guid EspecialidadeId, string Nome, string? TituloDoProfissional, int Ordem, bool Ativa, int Profissionais, int Tipos,
    IReadOnlyList<Guid>? Ligados = null, string? TextoALigar = null, bool LigacaoDispensada = false, IReadOnlyList<Guid>? QuemAtende = null, IReadOnlyList<string>? NomesQueAtendem = null)
{
    /// <summary>Pendência do passo "Ligar as especialidades a quem atende": ativa, com texto a ligar, sem ninguém ligado e não dispensada.</summary>
    public bool FaltaLigar => Ativa && TextoALigar is not null && (Ligados is null || Ligados.Count == 0) && !LigacaoDispensada;
}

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

    /// <summary>v89: a especialidade fica sem profissional de propósito (sai da pendência do Termine a configuração).</summary>
    Task<Resultado> DispensarLigacaoAsync(Guid especialidadeId, bool dispensada, CancellationToken ct = default);

    /// <summary>Cria, do catálogo versionado, as especialidades e os exames que faltam. Idempotente: o que já existe (pelo nome) fica como está.</summary>
    Task<Resultado<ResumoDoCatalogo>> CarregarCatalogoInicialAsync(CancellationToken ct = default);
}
