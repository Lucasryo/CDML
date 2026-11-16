using System.Reflection;
using System.Text.RegularExpressions;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>Uma permissão como a tela do gestor a mostra.</summary>
/// <param name="HerdaDe">A permissão de origem, quando esta nasceu da separação de outra (<see cref="PermissaoAttribute.HerdaDe"/>).</param>
public sealed record PermissaoDeclarada(string Codigo, string Modulo, string Area, string Rotulo, string? Descricao, PerfilDePartida PerfisDePartida, string? HerdaDe = null);

/// <summary>
/// Todas as permissões que os módulos declararam com <see cref="PermissaoAttribute"/>. Ninguém
/// registra nada: o catálogo procura nos assemblies CDML.* carregados e nos que eles referenciam.
/// Código repetido ou fora do formato "Modulo.Acao" impede a aplicação de partir, com a frase do
/// que corrigir: melhor parar no build do que gravar permissão ambígua no banco.
/// </summary>
public sealed partial class CatalogoDePermissoes
{
    private readonly Dictionary<string, PermissaoDeclarada> _porCodigo;

    public CatalogoDePermissoes(IEnumerable<Assembly> assemblies)
        : this(assemblies.Distinct().SelectMany(TiposDe))
    {
    }

    /// <summary>A partir de tipos soltos (os testes usam para provar as recusas).</summary>
    public CatalogoDePermissoes(IEnumerable<Type> tipos)
    {
        ArgumentNullException.ThrowIfNull(tipos);
        var lista = new List<PermissaoDeclarada>();
        {
            foreach (var tipo in tipos.Distinct())
            {
                foreach (var campo in tipo.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    var atributo = campo.GetCustomAttribute<PermissaoAttribute>();
                    if (atributo is null)
                    {
                        continue;
                    }

                    if (!campo.IsLiteral || campo.FieldType != typeof(string) || campo.GetRawConstantValue() is not string codigo)
                    {
                        throw new InvalidOperationException($"{tipo.FullName}.{campo.Name}: [Permissao] só vale em constante de texto (public const string).");
                    }

                    if (!FormatoDoCodigo().IsMatch(codigo))
                    {
                        throw new InvalidOperationException($"{tipo.FullName}.{campo.Name}: o código \"{codigo}\" precisa ser \"Modulo.Acao\" (letras e algarismos, sem espaço).");
                    }

                    lista.Add(new PermissaoDeclarada(codigo, codigo.Split('.')[0], atributo.Area, atributo.Rotulo, atributo.Descricao, atributo.PerfisDePartida, atributo.HerdaDe));
                }
            }
        }

        var repetidos = lista.GroupBy(p => p.Codigo, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidos.Count > 0)
        {
            throw new InvalidOperationException("Permissão declarada mais de uma vez: " + string.Join(", ", repetidos) + ". Cada código mora numa constante só.");
        }

        var orfas = lista.Where(p => p.HerdaDe is { } origem && !lista.Any(o => o.Codigo == origem && o.HerdaDe is null))
            .Select(p => $"{p.Codigo} (herda de {p.HerdaDe})").ToList();
        if (orfas.Count > 0)
        {
            throw new InvalidOperationException("Permissão que herda de outra que não existe (ou que também herda): " + string.Join(", ", orfas) + ".");
        }

        Todas = lista.OrderBy(p => p.Modulo, StringComparer.Ordinal).ThenBy(p => p.Area, StringComparer.Ordinal).ThenBy(p => p.Codigo, StringComparer.Ordinal).ToList();
        _porCodigo = Todas.ToDictionary(p => p.Codigo, StringComparer.Ordinal);
    }

    public IReadOnlyList<PermissaoDeclarada> Todas { get; }

    public IEnumerable<string> Codigos => _porCodigo.Keys;

    public bool Existe(string codigo) => _porCodigo.ContainsKey(codigo);

    public PermissaoDeclarada? Achar(string codigo) => _porCodigo.GetValueOrDefault(codigo);

    /// <summary>Os assemblies CDML.* já carregados e, a partir deles, os que eles referenciam (carregados aqui).</summary>
    public static IReadOnlyList<Assembly> AssembliesDoSistema()
    {
        var achados = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        var fila = new Queue<Assembly>(AppDomain.CurrentDomain.GetAssemblies().Where(EhDoSistema));
        fila.Enqueue(typeof(CatalogoDePermissoes).Assembly);
        fila.Enqueue(typeof(PermissaoAttribute).Assembly);
        if (Assembly.GetEntryAssembly() is { } entrada && EhDoSistema(entrada))
        {
            fila.Enqueue(entrada);
        }

        while (fila.Count > 0)
        {
            var assembly = fila.Dequeue();
            var nome = assembly.GetName().Name ?? string.Empty;
            if (!achados.TryAdd(nome, assembly))
            {
                continue;
            }

            foreach (var referencia in assembly.GetReferencedAssemblies())
            {
                if (referencia.Name is { } n && n.StartsWith("CDML.", StringComparison.Ordinal) && !n.EndsWith(".Testes", StringComparison.Ordinal) && !achados.ContainsKey(n))
                {
                    fila.Enqueue(Assembly.Load(referencia));
                }
            }
        }

        return achados.Values.Where(EhDoSistema).ToList();
    }

    // O projeto de testes fica de fora: ele declara permissões erradas de propósito.
    private static bool EhDoSistema(Assembly a) =>
        a.GetName().Name is { } nome && nome.StartsWith("CDML.", StringComparison.Ordinal) && !nome.EndsWith(".Testes", StringComparison.Ordinal);

    private static IEnumerable<Type> TiposDe(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException e)
        {
            return e.Types.OfType<Type>();
        }
    }

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*\\.[A-Z][A-Za-z0-9]*$")]
    private static partial Regex FormatoDoCodigo();
}
