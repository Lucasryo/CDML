using Microsoft.Playwright;

namespace CDML.Robos.Apoio;

/// <summary>
/// O que os dois robôs vigiam o tempo todo, em qualquer tela: erro no navegador, resposta 5xx, falha no
/// registro do servidor, o aviso "Algo falhou nesta tela", a conexão com o servidor caída, conta que virou
/// NaN, "R$ -0,00" e a rolagem de lado (a regra dos 1024 px).
/// </summary>
public sealed class Vigia
{
    /// <summary>Texto que nunca deveria chegar à tela: sobra de conta ou de código.</summary>
    private const string TextoQueDenunciaDefeito = @"\bNaN\b|\bundefined\b|\bnull\b|Infinity|R\$\s*-\s*0,00|System\.[A-Z]\w+Exception|\{0\}";

    private readonly ServidorDosRobos _servidor;
    private readonly List<string> _problemas = [];

    public Vigia(IPage pagina, ServidorDosRobos servidor)
    {
        _servidor = servidor;
        pagina.Console += (_, m) =>
        {
            if (m.Type == "error")
            {
                Anotar("console: " + Curto(m.Text));
            }
        };
        pagina.PageError += (_, e) => Anotar("erro de script: " + Curto(e));
        pagina.Response += (_, r) =>
        {
            if (r.Status >= 500)
            {
                Anotar($"HTTP {r.Status} em {new Uri(r.Url).PathAndQuery}");
            }
        };
        _servidor.FalhasNovas(); // o que veio antes deste robô não é dele
    }

    /// <summary>Olha a tela agora e devolve (e esvazia) tudo o que achou desde a última conferência.</summary>
    public async Task<IReadOnlyList<string>> ConferirAsync(IPage pagina)
    {
        if (!pagina.IsClosed)
        {
            var estado = await pagina.EvaluateAsync<EstadoDaTela>(
                """
                (padrao) => {
                  const visivel = (seletor) => { const e = document.querySelector(seletor); return !!e && getComputedStyle(e).display !== 'none' && e.offsetParent !== null; };
                  const texto = document.body ? document.body.innerText : '';
                  const achado = texto.match(new RegExp(padrao));
                  return {
                    falhaNaTela: visivel('#blazor-error-ui'),
                    parteQuebrada: [...document.querySelectorAll('[data-parte-quebrada]')].filter(e => e.offsetParent !== null).map(e => e.getAttribute('data-parte-quebrada')).join(', ') || null,
                    semConexao: visivel('#components-reconnect-modal') && !!document.querySelector('#components-reconnect-modal.components-reconnect-failed, #components-reconnect-modal.components-reconnect-rejected'),
                    rolagemDeLado: Math.max(document.documentElement.scrollWidth, window.innerWidth) > document.documentElement.clientWidth + 1, // no celular (isMobile) a janela cresce junto com a página: compara com a largura da tela
                    textoSuspeito: achado ? texto.substring(Math.max(0, achado.index - 40), achado.index + 40).replace(/\s+/g, ' ') : null
                  };
                }
                """, TextoQueDenunciaDefeito);
            if (estado.FalhaNaTela) Anotar("a tela mostrou \"Algo falhou nesta tela\"");
            // v98 (item 7): a parte que quebra vira aviso e o resto segue; para o robô, continua sendo defeito.
            if (estado.ParteQuebrada is { } parte) Anotar($"uma parte da tela quebrou: {parte}");
            if (estado.SemConexao) Anotar("a conexão com o servidor caiu e não voltou");
            if (estado.RolagemDeLado) Anotar($"rolagem de lado em {pagina.ViewportSize?.Width} px");
            if (estado.TextoSuspeito is { } t) Anotar($"texto suspeito na tela: \"…{t}…\"");
        }

        foreach (var falha in _servidor.FalhasNovas())
        {
            Anotar(falha);
        }

        lock (_problemas)
        {
            var copia = _problemas.Distinct().ToList();
            _problemas.Clear();
            return copia;
        }
    }

    private void Anotar(string problema)
    {
        lock (_problemas)
        {
            _problemas.Add(problema);
        }
    }

    private static string Curto(string texto) => texto.Length > 300 ? texto[..300] + "…" : texto;

    /// <summary>O que o script devolve (o Playwright preenche pelas propriedades).</summary>
    private sealed class EstadoDaTela
    {
        public bool FalhaNaTela { get; set; }

        public string? ParteQuebrada { get; set; }

        public bool SemConexao { get; set; }

        public bool RolagemDeLado { get; set; }

        public string? TextoSuspeito { get; set; }
    }
}
