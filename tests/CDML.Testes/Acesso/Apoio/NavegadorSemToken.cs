using System.Net;
using System.Text.RegularExpressions;

namespace CDML.Testes.Acesso.Apoio;

public sealed partial class NavegadorDeTeste
{
    /// <summary>Um POST com o cookie da sessão, mas SEM os campos escondidos da página (sem o token antiforgery).</summary>
    public async Task<Resposta> EnviarSemFormularioAsync(string caminho)
    {
        using var conteudo = new FormUrlEncodedContent([new KeyValuePair<string, string>("x", "1")]);
        using var resposta = await _cliente.PostAsync(caminho, conteudo);
        return await LerAsync(resposta);
    }

    /// <summary>
    /// Envia só o formulário da última página cujo action é o caminho, com os campos escondidos DELE, como o navegador faz. Numa
    /// página com vários formulários (a moldura tem o "Sair"), <see cref="EnviarAsync"/> mandaria o token duas vezes.
    /// </summary>
    public async Task<Resposta> EnviarOFormularioAsync(string caminho)
    {
        var formulario = Regex.Match(UltimaPagina, $"<form[^>]*action=\"{Regex.Escape(caminho)}\"[^>]*>(.*?)</form>", RegexOptions.Singleline);
        if (!formulario.Success)
        {
            throw new InvalidOperationException($"A última página não tem formulário para {caminho}.");
        }

        using var conteudo = new FormUrlEncodedContent(CamposEscondidos(formulario.Groups[1].Value));
        using var resposta = await _cliente.PostAsync(caminho, conteudo);
        return await LerAsync(resposta);
    }
}
