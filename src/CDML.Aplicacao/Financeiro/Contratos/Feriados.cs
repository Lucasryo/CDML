using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro;

public sealed record DadosDoFeriadoLocal(DateOnly Data, string Nome, AbrangenciaDoFeriado Abrangencia = AbrangenciaDoFeriado.Municipal);

public sealed record ItemDeFeriadoLocal(Guid Id, DateOnly Data, string Nome, AbrangenciaDoFeriado Abrangencia, string CriadoPor, DateTimeOffset CriadoEm);

/// <summary>Cadastro de feriados municipais e estaduais da clínica (os nacionais o calendário calcula).</summary>
public interface IServicoDeFeriadosLocais
{
    /// <summary>Inclui um feriado local. Mesma data duas vezes é recusado.</summary>
    Task<Resultado<Guid>> IncluirAsync(DadosDoFeriadoLocal feriado, CancellationToken ct = default);

    Task<Resultado> RemoverAsync(Guid id, CancellationToken ct = default);

    /// <summary>Os feriados locais de um ano (ou todos, em ordem de data).</summary>
    Task<IReadOnlyList<ItemDeFeriadoLocal>> ListarAsync(int? ano = null, CancellationToken ct = default);
}

/// <summary>
/// Leitura rápida e síncrona dos feriados locais cadastrados, para o calendário de dias úteis
/// (que pergunta ano a ano, de forma síncrona). Fica em memória: é carregada na partida e
/// recarregada de forma assíncrona quando o cadastro muda. <see cref="DoAno"/> nunca espera tarefa
/// assíncrona (não trava no renderizador do Blazor nem em quem tem SynchronizationContext).
/// A frente de integrações liga o <c>IFeriadosLocais</c> do calendário a esta porta.
/// </summary>
public interface IFeriadosLocaisCadastrados
{
    IReadOnlyList<Feriado> DoAno(int ano);

    /// <summary>Relê o cadastro e troca o que está em memória (depois de incluir ou remover, e na partida).</summary>
    Task RecarregarAsync(CancellationToken ct = default);
}
