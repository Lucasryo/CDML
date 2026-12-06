using Microsoft.AspNetCore.Components;

namespace CDML.Web.Design;

/// <summary>
/// v114 (LGPD, uso real): a busca de texto livre (que costuma ser o nome de um paciente) fica no fragmento do endereço
/// (<c>#busca=ana</c>), NUNCA na consulta (<c>?busca=</c>). O navegador não manda o fragmento ao servidor: nada vai para o registro
/// de acesso do Nginx, e a busca continua com o F5, o Voltar e o link copiado (o circuito lê o endereço inteiro do navegador).
/// Na pré-renderização o servidor não vê o fragmento; a tela interativa, logo depois, vê. Um <c>?busca=</c> antigo é ignorado e
/// sai do endereço na primeira escrita. O conferidor (<c>BuscaForaDaConsultaTests</c>) reprova texto livre novo na consulta.
/// </summary>
public static class BuscaNoEndereco
{
    public const string Chave = "busca";

    /// <summary>A busca do fragmento do endereço (ou nulo).</summary>
    public static string? Ler(string? uri) => DoFragmento(uri, Chave);

    /// <summary>Um texto livre levado no fragmento (a busca, o motivo pré-preenchido), ou nulo.</summary>
    public static string? DoFragmento(string? uri, string chave)
    {
        if (string.IsNullOrEmpty(uri)) return null;
        var i = uri.IndexOf('#', StringComparison.Ordinal);
        if (i < 0) return null;
        foreach (var par in uri[(i + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var igual = par.IndexOf('=', StringComparison.Ordinal);
            if (igual > 0 && string.Equals(par[..igual], chave, StringComparison.Ordinal))
            {
                var valor = Uri.UnescapeDataString(par[(igual + 1)..].Replace('+', ' '));
                return string.IsNullOrWhiteSpace(valor) ? null : valor;
            }
        }

        return null;
    }

    /// <summary>O endereço (relativo ou absoluto) com a busca no fragmento; sem busca, sem fragmento.</summary>
    public static string Com(string endereco, string? busca) => NoFragmento(endereco, Chave, busca);

    /// <summary>O endereço com um texto livre no fragmento (troca o fragmento que houver); sem texto, sem fragmento.</summary>
    public static string NoFragmento(string endereco, string chave, string? texto)
    {
        ArgumentNullException.ThrowIfNull(endereco);
        var i = endereco.IndexOf('#', StringComparison.Ordinal);
        var semFragmento = i < 0 ? endereco : endereco[..i];
        return string.IsNullOrWhiteSpace(texto) ? semFragmento : semFragmento + "#" + chave + "=" + Uri.EscapeDataString(texto.Trim());
    }

    /// <summary>
    /// A troca foi SÓ no fragmento (a mesma tela, a mesma consulta, outra busca)? O Blazor não passa de novo os parâmetros da
    /// consulta nesse caso: a tela que reaplica o endereço ouve <c>LocationChanged</c> e reaplica quando isto é verdade.
    /// </summary>
    public static bool SoOFragmentoMudou(string? antes, string depois)
    {
        ArgumentNullException.ThrowIfNull(depois);
        if (antes is null || string.Equals(antes, depois, StringComparison.Ordinal)) return false;
        static string Sem(string u) => u.IndexOf('#', StringComparison.Ordinal) is var i and >= 0 ? u[..i] : u;
        return string.Equals(Sem(antes), Sem(depois), StringComparison.Ordinal);
    }

    /// <summary>
    /// Ouve a troca SÓ do fragmento e chama <paramref name="reaplicar"/> (no contexto da tela, que passa o seu InvokeAsync).
    /// O que a própria tela escreveu (<paramref name="aplicado"/>) não é reaplicado. Descartar para de ouvir.
    /// </summary>
    public static IDisposable AoMudarSoOFragmento(NavigationManager nav, Func<string?> aplicado, Action reaplicar)
    {
        ArgumentNullException.ThrowIfNull(nav);
        ArgumentNullException.ThrowIfNull(aplicado);
        ArgumentNullException.ThrowIfNull(reaplicar);
        void Ouvir(object? _, Microsoft.AspNetCore.Components.Routing.LocationChangedEventArgs e)
        {
            if (SoOFragmentoMudou(aplicado(), e.Location)) reaplicar();
        }

        nav.LocationChanged += Ouvir;
        return new Desligar(() => nav.LocationChanged -= Ouvir);
    }

    private sealed class Desligar(Action acao) : IDisposable
    {
        public void Dispose() => acao();
    }

    /// <summary>
    /// O endereço de agora com os parâmetros trocados e a busca no fragmento. Tira um <c>?busca=</c> antigo da consulta.
    /// </summary>
    public static string NoEndereco(NavigationManager nav, IDictionary<string, object?> parametros, string? busca)
    {
        ArgumentNullException.ThrowIfNull(nav);
        ArgumentNullException.ThrowIfNull(parametros);
        parametros[Chave] = null;
        return Com(nav.GetUriWithQueryParameters(new Dictionary<string, object?>(parametros, StringComparer.Ordinal)), busca);
    }
}
