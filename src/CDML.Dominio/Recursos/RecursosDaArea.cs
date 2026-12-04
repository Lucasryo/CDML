using System.Text.RegularExpressions;

namespace CDML.Dominio.Recursos;

/// <summary>
/// v111 (dono, 03/12/2026: "melhorar o feature flag"): o jeito de uma área registrar os recursos dela sem mexer no arquivo de
/// outra. Crie UMA classe pública, com construtor sem parâmetros, neste projeto (por exemplo <c>RecursosDaClinica</c>), que
/// implementa esta interface; o catálogo a acha sozinho e os recursos passam a valer no menu, na rota direta, no Ctrl K e em
/// Configuração › Recursos. Nasce LIGADO por padrão; piloto é <c>LigadoPorPadrao: false</c>. Sempre com <c>NovoDesde</c> (a rodada).
/// <code>
/// public sealed class RecursosDaClinica : IRecursosDaArea
/// {
///     public const string TrocaRapida = "troca-rapida";
///     public IReadOnlyList&lt;DefinicaoDeRecurso&gt; Recursos =>
///     [
///         new(TrocaRapida, "Troca rápida", "O que faz, em uma frase.", "Recepção", "Recepção › Recepção do dia › Trocar",
///             NovoDesde: "v111", DependeDe: CatalogoDeRecursos.RecepcaoDoDia, Rotas: ["recepcao/troca-rapida"]),
///     ];
/// }
/// </code>
/// Na tela: <c>IServicoDeRecursos.EstaLigadoAsync(chave)</c>. No serviço da aplicação: <c>RecursoNoMotor.LigadoAsync</c>.
/// </summary>
public interface IRecursosDaArea
{
    IReadOnlyList<DefinicaoDeRecurso> Recursos { get; }
}

public static partial class CatalogoDeRecursos
{
    /// <summary>A forma da chave: minúsculas, números e hífen (é o que vai para o banco e nunca muda).</summary>
    public static bool ChaveValida(string chave) => chave is { Length: > 0 and <= RegraDeRecurso.ChaveMaxima } && FormaDaChave().IsMatch(chave);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex FormaDaChave();

    /// <summary>O recurso e tudo de que ele depende, de baixo para cima (a própria chave vem primeiro).</summary>
    public static IReadOnlyList<string> CadeiaDe(string chave)
    {
        var cadeia = new List<string>();
        for (var d = Achar(chave); d is not null && !cadeia.Contains(d.Chave); d = d.DependeDe is { } pai ? Achar(pai) : null) cadeia.Add(d.Chave);
        return cadeia;
    }

    /// <summary>Quem desliga junto quando este desliga: os que dependem dele, direta ou indiretamente.</summary>
    public static IReadOnlyList<DefinicaoDeRecurso> DependentesDe(string chave) =>
        Todos.Where(d => d.Chave != chave && CadeiaDe(d.Chave).Contains(chave)).ToList();

    /// <summary>
    /// O núcleo mais os recursos de cada área (toda classe com <see cref="IRecursosDaArea"/> neste projeto), na ordem do nome da
    /// classe: a lista é sempre a mesma. Chave repetida fica na lista para o teste do catálogo reprovar; na decisão vale a primeira.
    /// </summary>
    private static List<DefinicaoDeRecurso> Juntar(IEnumerable<DefinicaoDeRecurso> nucleo)
    {
        var todos = nucleo.ToList();
        var areas = typeof(IRecursosDaArea).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IRecursosDaArea).IsAssignableFrom(t))
            .OrderBy(t => t.FullName, StringComparer.Ordinal);
        foreach (var tipo in areas)
        {
            if (Activator.CreateInstance(tipo) is IRecursosDaArea area) todos.AddRange(area.Recursos);
        }

        return todos;
    }
}
