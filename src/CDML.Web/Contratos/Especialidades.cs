using CDML.Aplicacao.Cadastros.Especialidades;

namespace CDML.Web.Contratos;

// As especialidades da clínica na tela (docs/decisoes/especialidades-e-exames.md). As formas de leitura são as do motor
// (CDML.Aplicacao.Cadastros.Especialidades). As ações devolvem ResultadoDaAcao: recusado = nada gravado, frase junto do campo.

/// <summary>O que "Carregar o catálogo inicial" devolveu: o resultado e, quando deu certo, o resumo (criados × já existiam).</summary>
public sealed record CatalogoNaTela(ResultadoDaAcao Resultado, ResumoDoCatalogo? Resumo);

public interface IEspecialidadesNaTela
{
    /// <summary>As especialidades na ordem da clínica (ativas primeiro). É daqui que toda tela tira a escolha da especialidade.</summary>
    Task<IReadOnlyList<EspecialidadeNaTela>> ListarAsync(bool incluirInativas = false, CancellationToken ct = default);

    /// <summary>Cria (sem Id) ou altera. Campos: Nome, Titulo, Ordem.</summary>
    Task<ResultadoDaAcao> SalvarAsync(Guid? especialidadeId, DadosDaEspecialidade dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> AtivarAsync(Guid especialidadeId, bool ativa, CancellationToken ct = default);

    Task<CatalogoNaTela> CarregarCatalogoInicialAsync(CancellationToken ct = default);

    /// <summary>v89: a especialidade fica sem profissional ligado, de propósito (sai da pendência do Termine a configuração).</summary>
    Task<ResultadoDaAcao> DispensarLigacaoAsync(Guid especialidadeId, bool dispensada, CancellationToken ct = default);
}
