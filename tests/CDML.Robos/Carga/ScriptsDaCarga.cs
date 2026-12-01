namespace CDML.Robos.Carga;

/// <summary>O que roda dentro da página na prova de carga: a condição de "tela pronta" e o vigia do circuito.</summary>
internal static class ScriptsDaCarga
{
    public const int EsperaDaTela = 30_000;

    /// <summary>Tela pronta: o caminho certo, o marcador (ou o título) presente e nenhum esqueleto carregando dentro do main.</summary>
    public const string Pronta = """
        a => {
          const p = location.pathname;
          if (a.prefixo ? !p.startsWith(a.caminho) : p !== a.caminho) return false;
          const main = document.querySelector('main');
          if (!main || main.querySelector('[data-estado=carregando]')) return false;
          if (a.marcador && !document.querySelector(a.marcador)) return false;
          if (a.titulo) { const h = main.querySelector('h1'); if (!h || !h.innerText.trim().startsWith(a.titulo)) return false; }
          return true;
        }
        """;

    /// <summary>
    /// O vigia na página, gravado no sessionStorage (sobrevive ao recarregar sozinho quando o servidor recusa o circuito): a queda
    /// ("Reconectando…"), a volta, a reconexão que falhou ou foi recusada e o "Algo falhou nesta tela".
    /// </summary>
    public const string VigiaDoCircuito = """
        (() => {
          const chave = '__carga';
          const anotar = (t, d) => { try { const l = JSON.parse(sessionStorage.getItem(chave) || '[]'); l.push({ t, d: d || '', em: Date.now() }); sessionStorage.setItem(chave, JSON.stringify(l)); } catch (e) { } };
          const ligar = () => {
            const m = document.getElementById('components-reconnect-modal');
            if (m && !m.__carga) {
              m.__carga = true;
              let antes = m.className;
              new MutationObserver(() => {
                const c = m.className, tem = (s, x) => s.indexOf(x) >= 0;
                if (c === antes) return;
                if (tem(c, 'components-reconnect-show') && !tem(antes, 'components-reconnect-show')) anotar('queda', location.pathname);
                if (tem(c, 'components-reconnect-failed') && !tem(antes, 'components-reconnect-failed')) anotar('reconexao-falhou', location.pathname);
                if (tem(c, 'components-reconnect-rejected')) anotar('reconexao-recusada', location.pathname);
                if (tem(c, 'components-reconnect-hide') && tem(antes, 'components-reconnect-show')) anotar('reconectou', location.pathname);
                antes = c;
              }).observe(m, { attributes: true, attributeFilter: ['class'] });
            }
            const e = document.getElementById('blazor-error-ui');
            if (e) {
              const visivel = getComputedStyle(e).display !== 'none';
              if (visivel && !e.__cargaVisto) anotar('algo-falhou', location.pathname);
              e.__cargaVisto = visivel;
            }
          };
          if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', ligar); else ligar();
          setInterval(ligar, 500);
        })();
        """;
}
