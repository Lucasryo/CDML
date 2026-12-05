using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace CDML.Aplicacao.Situacao;

/// <summary>Um erro visto, já sem nada de pessoa: o que vai para a caixa.</summary>
public sealed record ErroVisto(string Assinatura, string Tipo, string Local, string Pilha, string Tela, string Versao, long Vezes, DateTimeOffset PrimeiraVez, DateTimeOffset UltimaVez);

/// <summary>
/// v113 (caixa de erros): tira de uma exceção só o que é do PROGRAMA. Lê o tipo (e os tipos de dentro) e a pilha, método por método,
/// sem número de linha e sem valor de argumento. NUNCA lê <c>Message</c>, <c>Data</c> nem <c>ToString()</c> da exceção: é ali
/// que um nome de paciente ou um texto digitado poderia vir. A assinatura (o que agrupa) é o resumo do tipo com os métodos do CDML
/// no caminho; a mesma falha em duas versões cai no mesmo grupo.
/// </summary>
public static class AssinaturaDoErro
{
    private const int MetodosNoMaximo = 12;
    private const int TiposNoMaximo = 4;

    public static ErroVisto De(Exception erro, string tela, string versao, DateTimeOffset quando)
    {
        ArgumentNullException.ThrowIfNull(erro);
        var tipos = new List<string>();
        for (var e = erro; e is not null && tipos.Count < TiposNoMaximo; e = e.InnerException) tipos.Add(e.GetType().Name);
        var tipo = string.Join(" > ", tipos);

        // O caminho do erro mais de dentro primeiro (é onde quebrou); os de fora completam.
        var metodos = new List<string>();
        var cadeia = new List<Exception>();
        for (var e = erro; e is not null && cadeia.Count < TiposNoMaximo; e = e.InnerException) cadeia.Add(e);
        cadeia.Reverse();
        foreach (var e in cadeia)
        {
            foreach (var quadro in new StackTrace(e, false).GetFrames())
            {
                if (Metodo(quadro) is { } m && (metodos.Count == 0 || metodos[^1] != m)) metodos.Add(m);
            }
        }

        var nossos = metodos.Where(m => m.StartsWith("CDML.", StringComparison.Ordinal)).Take(MetodosNoMaximo).ToList();
        var caminho = nossos.Count > 0 ? nossos : metodos.Take(5).ToList();
        var local = caminho.Count > 0 ? Curto(caminho[0]) : "(sem pilha)";
        var pilha = string.Join("\n", caminho);
        var assinatura = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tipo + "\n" + pilha))).ToLowerInvariant();
        return new ErroVisto(assinatura, tipo, local, pilha, string.IsNullOrWhiteSpace(tela) ? "/" : tela, versao, 1, quando, quando);
    }

    /// <summary>"Espaço.Classe.Metodo", sem argumentos; o método assíncrono e a função local voltam ao nome que está no código.</summary>
    private static string? Metodo(StackFrame quadro)
    {
        var metodo = quadro.GetMethod();
        if (metodo?.DeclaringType is not { } tipo) return null;
        var nome = metodo.Name;
        // Método assíncrono ou iterador: a classe gerada "<ReceberAsync>d__12" e o método "MoveNext".
        while (tipo.Name.StartsWith('<') && tipo.DeclaringType is { } fora)
        {
            var fim = tipo.Name.IndexOf('>', StringComparison.Ordinal);
            if (nome == "MoveNext" && fim > 1) nome = tipo.Name[1..fim];
            tipo = fora;
        }

        // Função local ou lambda: "<ReceberAsync>b__3" ou "<ReceberAsync>g__Somar|3".
        if (nome.StartsWith('<'))
        {
            var fim = nome.IndexOf('>', StringComparison.Ordinal);
            if (fim > 1) nome = nome[1..fim];
        }

        return $"{tipo.FullName ?? tipo.Name}.{nome}";
    }

    /// <summary>"CDML.Aplicacao.Recepcao.ServicoDoBalcao.ReceberAsync" vira "ServicoDoBalcao.ReceberAsync".</summary>
    public static string Curto(string metodo)
    {
        var partes = metodo.Split('.');
        return partes.Length <= 2 ? metodo : string.Join('.', partes[^2..]);
    }
}
