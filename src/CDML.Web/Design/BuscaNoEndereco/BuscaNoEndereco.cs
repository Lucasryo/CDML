using Microsoft.AspNetCore.Components;

namespace CDML.Web.Design;

/// <summary>
/// v114 (LGPD, uso real): texto livre (a busca, que costuma ser o nome de um paciente; o motivo da devolução) NUNCA vai na
/// consulta do endereço (<c>?busca=</c>), que chega ao servidor e fica no registro de acesso do Nginx.
/// <list type="bullet">
/// <item>A busca DIGITADA fica só no estado da tela (o circuito): a tela escreve o endereço sem ela e sem fragmento. O F5 perde
/// a busca digitada (decisão do Chefe: estado no circuito ou fragmento).</item>
/// <item>O fragmento (<c>#busca=ana</c>), que o navegador não manda, só LEVA a busca de uma tela para outra (o Receber da ficha,
/// a folha da Auditoria, as portas de Contas): a tela de chegada lê na abertura (o circuito recebe o endereço inteiro).</item>
/// <item>Por quê não escrever o fragmento com NavigateTo: no Blazor 10 a navegação que muda SÓ o fragmento troca o endereço no
/// navegador e não avisa o .NET (Nav.Uri fica velho). Endereço SEM fragmento avisa.</item>
/// </list>
/// Um <c>?busca=</c> antigo é ignorado e sai do endereço na primeira escrita. O conferidor (<c>BuscaForaDaConsultaTests</c>)
/// reprova texto livre novo na consulta.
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
    /// O endereço mudou só no fragmento (a mesma tela e a mesma consulta)? Acontece quando a tela aberta com <c>#busca=</c> vai
    /// para o próprio endereço sem ele (o menu desta mesma tela): o .NET é avisado, mas o Blazor não passa de novo os parâmetros
    /// da consulta (iguais). A tela que reaplica o endereço ouve com <see cref="AoMudarSoOFragmento"/>.
    /// </summary>
    public static bool SoOFragmentoMudou(string? antes, string depois)
    {
        ArgumentNullException.ThrowIfNull(depois);
        if (antes is null || string.Equals(antes, depois, StringComparison.Ordinal)) return false;
        static string Sem(string u) => u.IndexOf('#', StringComparison.Ordinal) is var i and >= 0 ? u[..i] : u;
        return string.Equals(Sem(antes), Sem(depois), StringComparison.Ordinal);
    }

    /// <summary>
    /// Ouve a navegação avisada que só tirou ou trocou o fragmento e chama <paramref name="reaplicar"/> (no contexto da tela, que
    /// passa o seu InvokeAsync). O que a própria tela escreveu (<paramref name="aplicado"/>) não é reaplicado. Descartar para de
    /// ouvir. A troca para OUTRO fragmento no mesmo endereço não chega aqui (o Blazor 10 não avisa); as telas não fazem isso.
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
    /// O endereço de agora com os parâmetros trocados, SEM a busca (nem na consulta: tira um <c>?busca=</c> antigo; nem no
    /// fragmento). <paramref name="busca"/> só para levar a outra visão com a consulta trocada (o Ver títulos do convênio).
    /// </summary>
    public static string NoEndereco(NavigationManager nav, IDictionary<string, object?> parametros, string? busca = null)
    {
        ArgumentNullException.ThrowIfNull(nav);
        ArgumentNullException.ThrowIfNull(parametros);
        parametros[Chave] = null;
        return Com(nav.GetUriWithQueryParameters(new Dictionary<string, object?>(parametros, StringComparer.Ordinal)), busca);
    }
}
