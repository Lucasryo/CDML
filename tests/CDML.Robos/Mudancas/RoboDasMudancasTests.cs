using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using CDML.Robos.Explorador;
using CDML.Web.Moldura;
using Microsoft.Playwright;

namespace CDML.Robos.Mudancas;

/// <summary>
/// O robô das mudanças (dono, 28/11/2026: "a cada PR/CI ele teste as novas features/mudanças, um teste grosso, rígido, porém ele
/// sozinho não pode passar de 5 minutos"). Contrato: Shared/CDML/guias-v88/ROBO-DAS-MUDANCAS.md.
/// As telas vêm de tools/rotas-das-mudancas.py (CDML_ROBOS_ROTAS). Em cada uma, pela prévia como Master e sempre pelo MENU:
/// 1366, 768 com toque e 390 com toque; nenhum erro de console, de rede (4xx/5xx) ou do servidor; sem rolagem de lado; toque de
/// 48 e campo de 16 px no toque; nada sobreposto nem "{chave}", undefined, null ou NaN; todo botão, aba e pílula clicado, todo
/// pop-out fechando com Esc e com o X (o foco volta), nunca pop-out sobre pop-out; formulário enviado vazio (tem de avisar) e
/// com dado fictício. Ação perigosa nunca (lista <see cref="Perigoso"/>); confirmação recebe "Cancelar".
/// O trabalho vai por fases, da mais importante para a menos: o que não coube no orçamento (4min30 do processo) sai no
/// relatório como cobertura parcial, com as telas e as fases que ficaram de fora. Defeito reprova; defeito conhecido só fica de
/// fora com uma linha em ignorados.json (motivo e validade).
/// </summary>
public sealed class RoboDasMudancasTests(AmbienteDosRobos ambiente) : RoboBase(ambiente)
{
    private const string Nome = "Robô das mudanças";

    /// <summary>Onde o robô nunca clica (pelo texto, rótulo, dica ou data-acao): apagar, desfazer, mandar para fora, sair.</summary>
    internal const string Perigoso =
        @"excluir|apagar|remover|estornar|desativar|inativar|\benviar\b|enviar (o|a|para)|publicar|\bsair\b|encerrar|zerar|redefinir|descartar|" +
        @"imprimir|baixar|exportar|assinar|gerar (o |a )?(acesso|senha)|trocar a senha|cancelar (o|a) |desfazer|recusar|bloquear|arquivar";

    private static readonly (int Largura, int Altura, bool Toque)[] Larguras = [(1366, 800, false), (768, 1024, true), (390, 844, true)];
    private static readonly string[] PerfisDoMenu = ["recepcao", "profissional", "financeiro", "gerente"];

    private readonly HashSet<string> _jaAnotados = [];
    private DateTime _prazo;
    private int _defeitos;
    private int _ignorados;
    private Ignorados _lista = Ignorados.Vazia;

    private bool TemTempo => DateTime.UtcNow < _prazo;

    [FatoDasMudancas]
    public async Task Passe_rigido_nas_telas_que_o_PR_mudou()
    {
        var rotas = ConfiguracaoDosRobos.RotasDasMudancas.Select(r => "/" + r.Trim().Trim('/')).Distinct().ToList();
        if (rotas.Count == 0)
        {
            Ambiente.Relatorio.Anotar($"{Nome}: nada a testar (o PR não muda tela, componente, serviço de tela nem CSS global).");
            return;
        }

        var inicioDoProcesso = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        var orcamento = ConfiguracaoDosRobos.OrcamentoDasMudancas;
        // Folga para o relatório, as capturas e fechar o navegador dentro do orçamento.
        _prazo = inicioDoProcesso + orcamento - TimeSpan.FromSeconds(12);
        _lista = Ignorados.Ler(Path.Combine(ConfiguracaoDosRobos.RaizDoRepositorio, "tests", "CDML.Robos", "Mudancas", "ignorados.json"));
        foreach (var vencido in _lista.Vencidos) Ambiente.Relatorio.Anotar($"{Nome}: ignorado VENCIDO (volta a reprovar): {vencido}");
        var cronometro = Stopwatch.StartNew();
        var cobertura = rotas.ToDictionary(r => r, _ => new List<string>());
        var entradas = new Dictionary<string, string>();
        var janelas = new Dictionary<int, Janela>();

        async Task<Janela> JanelaAsync(int largura)
        {
            if (janelas.TryGetValue(largura, out var j)) return j;
            var (l, a, t) = Larguras.First(x => x.Largura == largura);
            return janelas[largura] = await Janela.AbrirAsync(Ambiente, l, a, t);
        }

        try
        {
            // Fase 1: toda tela abre pelo menu em 1366, com as checagens da tela parada.
            foreach (var rota in rotas.TakeWhile(_ => TemTempo))
            {
                var j = await JanelaAsync(1366);
                entradas[rota] = await EntrarAsync(j, rota);
                await ConferirAsync(j, rota, "tela aberta", estaticas: true);
                cobertura[rota].Add("1366");
            }

            // Fase 2: tela a tela, na ordem de prioridade (a tela mudada antes da que só usa o serviço): o tablet e o celular com
            // toque e, em 1366, clicar em tudo (abas, pílulas, botões), pop-outs com Esc e X, formulário vazio e com dado fictício.
            // Assim a tela que o PR mudou sai inteira antes de a amostra larga começar a gastar o orçamento.
            foreach (var rota in rotas)
            {
                foreach (var largura in new[] { 768, 390 })
                {
                    if (!TemTempo) break;
                    var j = await JanelaAsync(largura);
                    await EntrarAsync(j, rota);
                    await ConferirAsync(j, rota, "tela aberta", estaticas: true);
                    cobertura[rota].Add(largura.ToString(CultureInfo.InvariantCulture));
                }

                if (!TemTempo) break;
                var j1366 = await JanelaAsync(1366);
                await EntrarAsync(j1366, rota);
                if (await ClicarTudoAsync(j1366, rota, maxCliques: 15, maxPopouts: 3, formularios: true)) cobertura[rota].Add("cliques 1366");
            }

            // Fase 3: clicar no toque (menos alvos; Esc e X dos pop-outs).
            foreach (var rota in rotas)
            {
                foreach (var largura in new[] { 768, 390 })
                {
                    if (!TemTempo) break;
                    var j = await JanelaAsync(largura);
                    await EntrarAsync(j, rota);
                    if (await ClicarTudoAsync(j, rota, maxCliques: 6, maxPopouts: 1, formularios: false)) cobertura[rota].Add($"cliques {largura}");
                }
            }

            // Fase 4: o perfil que tem o item no menu (além do Master), pelo menu dele.
            if (TemTempo) await PerfisDoMenuAsync(await JanelaAsync(1366), rotas, cobertura);

            // Fase 5: o resto do tempo, o passeio ao acaso do explorador, preso às telas do PR.
            if (TemTempo) await PassearAsync(await JanelaAsync(1366), rotas);
        }
        finally
        {
            foreach (var j in janelas.Values) await j.DisposeAsync();
        }

        var essenciais = new[] { "1366", "768", "390", "cliques 1366" };
        var faltas = cobertura.Where(c => essenciais.Except(c.Value).Any())
            .Select(c => $"`{c.Key}` (faltou: {string.Join(", ", essenciais.Except(c.Value))})").ToList();
        Ambiente.Relatorio.Anotar($"{Nome}: {rotas.Count} tela(s), {cronometro.Elapsed.TotalSeconds:0} s de passe ({(DateTime.UtcNow - inicioDoProcesso).TotalSeconds:0} s " +
                                  $"com a subida; orçamento {orcamento.TotalSeconds:0} s), {_defeitos} defeito(s), {_ignorados} ignorado(s) por ignorados.json.");
        foreach (var (rota, feito) in cobertura)
        {
            Ambiente.Relatorio.Anotar($"`{rota}`: {(feito.Count == 0 ? "nada (sem tempo)" : string.Join(" · ", feito))}" +
                                      (entradas.TryGetValue(rota, out var e) && e != "menu" ? $" — {e}" : string.Empty));
        }

        Ambiente.Relatorio.Anotar(faltas.Count == 0
            ? $"{Nome}: cobertura COMPLETA (todas as telas nas 3 larguras e com os cliques em 1366)."
            : $"{Nome}: COBERTURA PARCIAL (o orçamento acabou): {string.Join("; ", faltas)}.");

        Assert.True(_defeitos == 0, $"{Nome}: {_defeitos} defeito(s). Veja relatorio.md e as capturas em {ConfiguracaoDosRobos.PastaDeSaida}.");
    }

    // ───────────────────────────── entrar pelo menu ─────────────────────────────

    /// <summary>
    /// Abre a tela pelo MENU real, como a pessoa: o setor e a função (MenuDoSistema) e, na porta juntada, a aba da visão. Só
    /// quando a tela não está no menu do perfil, pelo endereço (anotado no relatório, nunca escondido). Devolve como entrou.
    /// </summary>
    private static readonly Dictionary<string, string> SemMenu = [];

    private static async Task<string> EntrarAsync(Janela j, string rota)
    {
        var p = j.Pagina;
        await FecharTudoAsync(j);
        j.Passos.Clear();
        j.Passos.Add($"ver como {j.Perfil}, {j.Largura} px{(j.Toque ? " com toque" : string.Empty)}");
        var alvo = rota.Trim('/');
        var item = MenuDoSistema.Grupos
            .SelectMany(g => g.Itens.Select(i => (g.Titulo, Item: i)))
            .FirstOrDefault(x => x.Item.Enderecos.Any(e => e.Split('?')[0].Trim('/') == alvo));
        var como = "menu";
        if (SemMenu.TryGetValue($"{j.Perfil}|{rota}", out var antes))
        {
            como = antes;   // o menu já não levou a esta tela neste perfil: não gasta o tempo de novo
        }
        else if (item.Item is null)
        {
            como = "aberta pelo endereço: a tela não está no menu";
        }
        else
        {
            j.Passos.Add($"menu {item.Titulo} > {item.Item.Rotulo}");
            try
            {
                // Tela sem a moldura (o painel da TV, a impressão): a pessoa volta ao Início para usar o menu.
                if (await p.Locator("[data-menu-do-sistema] [data-setor]").CountAsync() == 0)
                {
                    j.Passos.Add("Início (a tela anterior não tem o menu)");
                    await p.GotoAsync("/");
                    await ChecagensRigidas.AssentarAsync(p);
                }

                await Menu.ClicarAsync(p, $"{item.Titulo} > {item.Item.Rotulo}");
                await ChecagensRigidas.AssentarAsync(p);
                if (Caminho(p) != alvo)
                {
                    var aba = p.Locator($"[data-porta] a[href='{alvo}'], [data-porta] a[href='/{alvo}']");
                    if (await aba.CountAsync() > 0 && await aba.First.IsVisibleAsync())
                    {
                        j.Passos.Add($"aba da porta → {rota}");
                        await aba.First.ClickAsync();
                        await p.WaitForFunctionAsync("r => location.pathname.replace(/^\\/|\\/$/g, '') === r", alvo, new() { Timeout = 15_000 });
                    }
                    else
                    {
                        como = $"aberta pelo endereço: o item \"{item.Item.Rotulo}\" levou a /{Caminho(p)} e a aba de {rota} não apareceu";
                    }
                }
            }
            catch (Exception ex) when (ex is ItemForaDoMenuException or PlaywrightException or TimeoutException)
            {
                como = $"aberta pelo endereço: o menu não levou ({Curto(ex.Message)})";
            }
        }

        if (como != "menu")
        {
            SemMenu[$"{j.Perfil}|{rota}"] = como;
            j.Passos.Add($"abrir {rota} pelo endereço");
            await p.GotoAsync(rota);
        }

        await ChecagensRigidas.AssentarAsync(p);
        return como;
    }

    private static string Caminho(IPage p) => new Uri(p.Url).AbsolutePath.Trim('/');

    // ───────────────────────────── conferir e anotar ─────────────────────────────

    /// <summary>O que o Vigia vê (console, 5xx, servidor, "Algo falhou", NaN, rolagem) e a rede 4xx; com as checagens da tela parada.</summary>
    private static async Task<List<string>> ProblemasAsync(Janela j, bool estaticas)
    {
        var p = j.Pagina;
        var problemas = new List<string>(await j.Vigia.ConferirAsync(p));
        lock (j.Rede)
        {
            problemas.AddRange(j.Rede);
            j.Rede.Clear();
        }

        if (estaticas && !p.IsClosed)
        {
            problemas.AddRange(await TelaCortada.CortadoPelaJanelaAsync(p));
            problemas.AddRange(await ChecagensRigidas.TextoSobrepostoAsync(p));
            problemas.AddRange(await ChecagensRigidas.ChavesNaTelaAsync(p));
            if (j.Toque)
            {
                problemas.AddRange(await TelaCortada.AlvosPequenosAsync(p));
                problemas.AddRange(await ChecagensRigidas.CamposMenoresQue16Async(p));
            }
        }

        return problemas.Distinct().ToList();
    }

    private async Task ConferirAsync(Janela j, string rota, string etapa, bool estaticas, IEnumerable<string>? mais = null)
    {
        var problemas = await ProblemasAsync(j, estaticas);
        if (mais is not null) problemas.AddRange(mais);
        await AnotarAsync(j, rota, etapa, problemas);
    }

    /// <summary>Guarda o defeito (uma vez por tela, largura e frase), com a captura e os passos; o conhecido sai por ignorados.json.</summary>
    private async Task AnotarAsync(Janela j, string rota, string etapa, IReadOnlyList<string> problemas)
    {
        var novos = new List<string>();
        foreach (var problema in problemas)
        {
            if (_lista.Ignora(rota, problema))
            {
                _ignorados++;
                continue;
            }

            if (_jaAnotados.Add($"{rota}|{j.Largura}|{j.Perfil}|{problema}")) novos.Add(problema);
        }

        if (novos.Count == 0) return;
        _defeitos += novos.Count;
        string? captura = null;
        if (!j.Pagina.IsClosed)
        {
            captura = Path.Combine(Ambiente.Relatorio.PastaDasCapturas, $"mudancas-{rota.Trim('/').Replace('/', '-')}-{j.Largura}-{DateTime.UtcNow:HHmmssfff}.png");
            try
            {
                await j.Pagina.ScreenshotAsync(new() { Path = captura, FullPage = false, Timeout = 10_000 });
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                captura = null;
            }
        }

        var tela = $"{rota} ({etapa}{(j.Perfil == "master" ? string.Empty : $", ver como {j.Perfil}")})";
        Ambiente.Relatorio.Registrar(new Achado(Nome, tela, j.Largura, novos, j.Passos.TakeLast(15).ToList(), captura,
            j.Pagina.IsClosed ? null : j.Pagina.Url));
    }

    // ───────────────────────────── clicar em tudo ─────────────────────────────

    /// <summary>
    /// Clica em cada aba, pílula e botão visível do conteúdo (no máximo <paramref name="maxCliques"/>, até 2 por família, para
    /// variar), conferindo depois de cada um. Pop-out novo: Esc, X, foco e formulário. Devolve verdadeiro quando terminou a tela.
    /// </summary>
    private async Task<bool> ClicarTudoAsync(Janela j, string rota, int maxCliques, int maxPopouts, bool formularios)
    {
        var p = j.Pagina;
        var feitos = new HashSet<string>();
        var familias = new Dictionary<string, int>();
        int cliques = 0, popouts = 0;
        while (cliques < maxCliques)
        {
            if (!TemTempo) return false;
            var alvo = await MarcarProximoAsync(p, feitos, familias);
            if (alvo is null) return true;
            feitos.Add(alvo.Assinatura);
            familias[alvo.Familia] = familias.GetValueOrDefault(alvo.Familia) + 1;
            cliques++;
            var antes = Caminho(p);
            var (abertosAntes, _) = await ChecagensRigidas.CamadasAsync(p);
            j.Passos.Add($"clicar em {alvo.Descricao}");
            try
            {
                await p.Locator("[data-robo-mudanca]").First.ClickAsync(new() { Timeout = 4_000 });
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                j.Passos.Add("  (o elemento não aceitou o clique: segue)");
                continue;
            }

            await ChecagensRigidas.AssentarAsync(p);
            var (abertos, confirmacao) = await ChecagensRigidas.CamadasAsync(p);
            var extra = new List<string>();
            if (abertos > 1 && !confirmacao) extra.Add($"pop-out sobre pop-out: {abertos} abertos depois de clicar em {alvo.Descricao}");
            var vistos = await ProblemasAsync(j, estaticas: abertos > abertosAntes);
            vistos.AddRange(extra);
            await AnotarAsync(j, rota, $"depois de clicar em {alvo.Descricao}", vistos);
            // Exceção no circuito: a tela morre (o que vier depois seria efeito, não defeito novo). Recarrega e segue.
            if (await QuebrouAsync(p) || vistos.Any(v => Regex.IsMatch(v, @"CircuitHost|Unhandled exception|System\.\w*Exception")))
            {
                j.Passos.Add("  a tela quebrou: recarregar (como a pessoa) e seguir");
                await p.ReloadAsync();
                await ChecagensRigidas.AssentarAsync(p);
                await j.Vigia.ConferirAsync(p);   // o que veio da recarga já foi contado no defeito acima
                lock (j.Rede) j.Rede.Clear();
                continue;
            }

            if (Caminho(p) != antes)
            {
                j.Passos.Add($"  levou a /{Caminho(p)}: voltar");
                await FecharTudoAsync(j);
                await p.GoBackAsync();
                await ChecagensRigidas.AssentarAsync(p);
                if (Caminho(p) != antes) await EntrarAsync(j, rota);
                continue;
            }

            if (abertos > abertosAntes)
            {
                if (confirmacao)
                {
                    await ResponderCancelarAsync(j);
                }
                else if (popouts < maxPopouts)
                {
                    popouts++;
                    await ProvarPopoutAsync(j, rota, alvo.Descricao, formularios);
                }

                await FecharTudoAsync(j);
            }
        }

        return true;
    }

    private sealed record Alvo(string Assinatura, string Familia, string Descricao);

    /// <summary>Marca (data-robo-mudanca) o próximo alvo ainda não clicado: abas e pílulas primeiro, depois os botões, na ordem da tela.</summary>
    private static async Task<Alvo?> MarcarProximoAsync(IPage p, HashSet<string> feitos, Dictionary<string, int> familias)
    {
        var r = await p.EvaluateAsync<string[]?>(
            """
            ([feitos, cheias, perigoso]) => {
              document.querySelectorAll('[data-robo-mudanca]').forEach(e => e.removeAttribute('data-robo-mudanca'));
              const proibe = new RegExp(perigoso, 'i');
              const vis = e => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e);
                return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none' && !e.closest('[inert], [hidden], [aria-hidden=true]'); };
              const raiz = document.querySelector('main') || document.body;
              const todos = [...raiz.querySelectorAll('[role=tab], .segmento, [data-valor], button, [role=button], summary')]
                .filter(e => !e.matches('a[href]') && !e.closest('a[href], [data-porta], [data-mapa-do-menu], .veu, #blazor-error-ui'))
                .filter(e => !e.disabled && e.getAttribute('aria-disabled') !== 'true' && vis(e));
              const ehAba = e => e.matches('[role=tab], .segmento, [data-valor]');
              const ordem = [...todos.filter(ehAba), ...todos.filter(e => !ehAba(e))];
              const vistos = {};
              for (const e of ordem) {
                const texto = (e.getAttribute('aria-label') || e.innerText || e.title || '').trim().replace(/\s+/g, ' ').slice(0, 50);
                const acao = e.getAttribute('data-acao') || '';
                if (proibe.test(texto) || proibe.test(acao) || proibe.test(e.title || '')) continue;
                const base = `${e.tagName}|${acao}|${texto}`;
                vistos[base] = (vistos[base] || 0) + 1;
                const assinatura = `${base}|${vistos[base]}`;
                if (feitos.includes(assinatura)) continue;
                const familia = acao || (e.className || '').toString().split(' ')[0] || e.tagName;
                if (cheias.includes(familia)) continue;
                e.setAttribute('data-robo-mudanca', '');
                const tipo = ehAba(e) ? 'aba' : 'botão';
                return [assinatura, familia, `${tipo} "${texto || acao || e.tagName.toLowerCase()}"`];
              }
              return null;
            }
            """, new object[] { feitos.ToArray(), familias.Where(f => f.Value >= 2).Select(f => f.Key).ToArray(), Perigoso });
        return r is { Length: 3 } ? new Alvo(r[0], r[1], r[2]) : null;
    }

    private static async Task<bool> QuebrouAsync(IPage p) =>
        !p.IsClosed && await p.EvaluateAsync<bool>(
            "() => { const e = document.querySelector('#blazor-error-ui'); return !!e && getComputedStyle(e).display !== 'none' && e.offsetParent !== null; }");

    // ───────────────────────────── pop-outs ─────────────────────────────

    /// <summary>
    /// O pop-out que o clique abriu: a tela com ele aberto (as checagens paradas), fecha com Esc (até 2: o primeiro pode fechar
    /// uma escolha lá dentro) e o foco volta ao botão; abre de novo e fecha com o X; no 1366, o formulário vazio e com dado fictício.
    /// </summary>
    private async Task ProvarPopoutAsync(Janela j, string rota, string descricao, bool formularios)
    {
        var p = j.Pagina;
        await ConferirAsync(j, rota, $"pop-out de {descricao}", estaticas: true);

        j.Passos.Add("Esc");
        if (!await FecharComEscAsync(p))
        {
            var foco = await p.EvaluateAsync<string>("() => { const a = document.activeElement; if (!a || a === document.body) return 'nada (body)'; const d = (a.getAttribute('aria-label') || a.innerText || '').trim().slice(0, 30); return a.tagName.toLowerCase() + (a.id ? '#' + a.id : '') + (d ? ` \"${d}\"` : '') + (a.closest('.sobreposto') ? ', dentro do pop-out' : ', FORA do pop-out'); }");
            await AnotarAsync(j, rota, $"pop-out de {descricao}", [$"o pop-out de {descricao} não fecha com Esc (foco em {foco})"]);
            await FecharTudoAsync(j);
        }
        else if (!await FocoVoltouAsync(p))
        {
            await AnotarAsync(j, rota, $"pop-out de {descricao}", [$"o foco não volta para {descricao} depois de fechar o pop-out com Esc"]);
        }

        if (!TemTempo || !await ReabrirAsync(j, descricao)) return;
        j.Passos.Add("X (Fechar)");
        var xis = p.Locator(".sobreposto .flutua__fechar button, .sobreposto [aria-label=Fechar]:not(.veu)").Last;
        if (await xis.CountAsync() == 0 || !await xis.IsVisibleAsync())
        {
            await AnotarAsync(j, rota, $"pop-out de {descricao}", [$"o pop-out de {descricao} não tem o X (Fechar) à vista"]);
        }
        else
        {
            try
            {
                await xis.ClickAsync(new() { Timeout = 4_000 });
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // o X não aceitou o clique: a conferência abaixo diz que não fechou
            }

            if (!await EsperarFechadoAsync(p))
            {
                await AnotarAsync(j, rota, $"pop-out de {descricao}", [$"o pop-out de {descricao} não fecha com o X"]);
            }
        }

        await FecharTudoAsync(j);
        if (!formularios || !TemTempo || !await ReabrirAsync(j, descricao)) return;
        await ProvarFormularioAsync(j, rota, descricao);
    }

    private static async Task<bool> ReabrirAsync(Janela j, string descricao)
    {
        var p = j.Pagina;
        var gatilho = p.Locator("[data-robo-mudanca]");
        if (await gatilho.CountAsync() == 0 || !await gatilho.First.IsVisibleAsync()) return false;
        j.Passos.Add($"clicar de novo em {descricao}");
        try
        {
            await gatilho.First.ClickAsync(new() { Timeout = 4_000 });
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            return false;
        }

        await ChecagensRigidas.AssentarAsync(p);
        return (await ChecagensRigidas.CamadasAsync(p)).Abertos > 0;
    }

    private static async Task<bool> FecharComEscAsync(IPage p)
    {
        for (var vez = 0; vez < 2; vez++)
        {
            await p.Keyboard.PressAsync("Escape");
            if (await EsperarFechadoAsync(p)) return true;
        }

        return false;
    }

    /// <summary>Espera, pelo estado, não haver pop-out aberto (até 3 s, a animação de saída inclusive).</summary>
    private static async Task<bool> EsperarFechadoAsync(IPage p)
    {
        try
        {
            await p.WaitForFunctionAsync(
                "() => ![...document.querySelectorAll('.sobreposto')].some(e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; })",
                null, new() { Timeout = 3_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private static async Task<bool> FocoVoltouAsync(IPage p)
    {
        try
        {
            // cdml.devolverFoco roda depois do desenho: espera o foco chegar (estado), até 2 s.
            await p.WaitForFunctionAsync(
                "() => { const g = document.querySelector('[data-robo-mudanca]'); const a = document.activeElement; return !g || !g.isConnected || a === g || g.contains(a); }",
                null, new() { Timeout = 2_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    /// <summary>
    /// O formulário do pop-out: o principal clicado com os campos como vieram (vazio) tem de avisar no campo, mudar de passo ou
    /// fechar; depois, com dado fictício em cada campo vazio, de novo. Erro, exceção ou tela quebrada é defeito.
    /// </summary>
    private async Task ProvarFormularioAsync(Janela j, string rota, string descricao)
    {
        var p = j.Pagina;
        var janela = p.Locator(".sobreposto").Last;
        var principal = janela.Locator(".botao--principal").Last;
        if (await principal.CountAsync() == 0 || !await principal.IsVisibleAsync() || !await principal.IsEnabledAsync()) return;
        var rotulo = (await principal.InnerTextAsync()).Trim();
        if (Regex.IsMatch(rotulo, Perigoso, RegexOptions.IgnoreCase))
        {
            j.Passos.Add($"  formulário: \"{rotulo}\" é ação perigosa, não envia");
            return;
        }

        var passoAntes = await PassoAsync(janela);
        var textoAntes = await janela.InnerTextAsync();
        j.Passos.Add($"enviar vazio: \"{rotulo}\"");
        await principal.ClickAsync(new() { Timeout = 4_000 });
        await ChecagensRigidas.AssentarAsync(p);
        var extra = new List<string>();
        var aberto = await janela.CountAsync() > 0 && await janela.IsVisibleAsync();
        // Mudou alguma coisa no pop-out (resultado de busca, passo novo, mensagem): não é "nada aconteceu".
        if (aberto && await PassoAsync(janela) == passoAntes && await janela.InnerTextAsync() == textoAntes)
        {
            var avisos = await janela.Locator(".erro-msg, [aria-invalid=true], [role=alert], [data-erro-campo], [data-erro], .aviso--erro").CountAsync();
            var ocupado = await principal.CountAsync() > 0 && !await principal.IsEnabledAsync();
            if (avisos == 0 && !ocupado) extra.Add($"enviar \"{rotulo}\" vazio no pop-out de {descricao}: nada aconteceu e nenhum aviso no campo");
        }

        await ConferirAsync(j, rota, $"formulário vazio de {descricao}", estaticas: false, extra);
        if (!aberto || !TemTempo || await QuebrouAsync(p)) return;

        var preenchidos = await PreencherFicticioAsync(janela);
        if (preenchidos == 0) return;
        if (await principal.CountAsync() == 0 || !await principal.IsVisibleAsync() || !await principal.IsEnabledAsync()) return;
        j.Passos.Add($"preencher {preenchidos} campo(s) com dado fictício e enviar: \"{rotulo}\"");
        await principal.ClickAsync(new() { Timeout = 4_000 });
        await ChecagensRigidas.AssentarAsync(p);
        await ConferirAsync(j, rota, $"formulário com dado fictício de {descricao}", estaticas: false);
    }

    private static async Task<string?> PassoAsync(ILocator janela) =>
        await janela.Locator("[data-passo]").CountAsync() > 0 ? await janela.Locator("[data-passo]").First.GetAttributeAsync("data-passo") : null;

    /// <summary>O preenchedor genérico: só campos vazios, só dado fictício (Fictícia, @exemplo.invalid, (00) 9…, hoje).</summary>
    private static async Task<int> PreencherFicticioAsync(ILocator janela)
    {
        var campos = janela.Locator("input:visible:not([type=hidden]):not([type=checkbox]):not([type=radio]):not([type=file]):not([readonly]):not([disabled]), textarea:visible:not([readonly]), select:visible:not([disabled])");
        var n = Math.Min(await campos.CountAsync(), 8);
        var feitos = 0;
        var hoje = Apoio.ConfiguracaoDosRobos.AgoraDaClinica.ToOffset(TimeSpan.FromHours(-3));
        for (var i = 0; i < n; i++)
        {
            var c = campos.Nth(i);
            try
            {
                var tag = await c.EvaluateAsync<string>("e => e.tagName.toLowerCase()");
                if (tag == "select")
                {
                    if (string.IsNullOrEmpty(await c.InputValueAsync()) && await c.Locator("option").CountAsync() > 1)
                    {
                        await c.SelectOptionAsync(new SelectOptionValue { Index = 1 }, new() { Timeout = 2_000 });
                        feitos++;
                    }

                    continue;
                }

                if (!string.IsNullOrEmpty(await c.InputValueAsync())) continue;
                var tipo = (await c.GetAttributeAsync("type") ?? "text").ToLowerInvariant();
                var dica = ((await c.GetAttributeAsync("placeholder")) ?? string.Empty) + " " + ((await c.GetAttributeAsync("id")) ?? string.Empty);
                var valor = tipo switch
                {
                    "email" => "ficticia@exemplo.invalid",
                    "tel" => "(00) 90000-0000",
                    "number" => "1",
                    "date" => hoje.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    "time" => "10:00",
                    _ when dica.Contains("dd/mm", StringComparison.OrdinalIgnoreCase) || dica.Contains("data", StringComparison.OrdinalIgnoreCase)
                        => hoje.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                    _ when dica.Contains("valor", StringComparison.OrdinalIgnoreCase) || dica.Contains("R$", StringComparison.Ordinal) => "10,00",
                    _ when dica.Contains("telefone", StringComparison.OrdinalIgnoreCase) || dica.Contains("celular", StringComparison.OrdinalIgnoreCase) => "(00) 90000-0000",
                    _ when dica.Contains("mail", StringComparison.OrdinalIgnoreCase) => "ficticia@exemplo.invalid",
                    _ => "Fictícia BR-robo",
                };
                await c.FillAsync(valor, new() { Timeout = 2_000 });
                await c.PressAsync("Tab", new() { Timeout = 2_000 });   // o Blazor grava o valor ao sair do campo
                feitos++;
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // campo que sumiu ou trocou: segue
            }
        }

        return feitos;
    }

    /// <summary>Confirmação (diálogo que pede escolha): o robô responde sempre "Cancelar".</summary>
    private static async Task ResponderCancelarAsync(Janela j)
    {
        var p = j.Pagina;
        var nao = p.Locator(".sobreposto [role=alertdialog] button").Filter(new() { HasTextRegex = new Regex(@"^\s*(Cancelar|Voltar|Não|Agora não)\s*$") });
        j.Passos.Add("confirmação: Cancelar");
        if (await nao.CountAsync() > 0) await nao.Last.ClickAsync(new() { Timeout = 4_000 });
        await EsperarFechadoAsync(p);
    }

    /// <summary>Fecha o que estiver aberto: Esc, o X, o véu e, por fim, recarrega (nunca deixa pop-out para a próxima ação).</summary>
    private static async Task FecharTudoAsync(Janela j)
    {
        var p = j.Pagina;
        for (var vez = 0; vez < 3 && (await ChecagensRigidas.CamadasAsync(p)).Abertos > 0; vez++)
        {
            try
            {
                if ((await ChecagensRigidas.CamadasAsync(p)).Confirmacao)
                {
                    await ResponderCancelarAsync(j);
                    continue;
                }

                await p.Keyboard.PressAsync("Escape");
                if (await EsperarFechadoAsync(p)) break;
                var xis = p.Locator(".sobreposto .flutua__fechar button, .sobreposto [aria-label=Fechar]:not(.veu)").Last;
                if (await xis.CountAsync() > 0 && await xis.IsVisibleAsync()) await xis.ClickAsync(new() { Timeout = 3_000 });
                else if (await p.Locator(".sobreposto .veu").CountAsync() > 0)
                    await p.Locator(".sobreposto .veu").Last.ClickAsync(new() { Force = true, Position = new() { X = 4, Y = 4 }, Timeout = 3_000 });
                await EsperarFechadoAsync(p);
            }
            catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
            {
                // tenta o próximo jeito
            }
        }

        if ((await ChecagensRigidas.CamadasAsync(p)).Abertos > 0)
        {
            j.Passos.Add("  o pop-out não fechou: recarregar");
            await p.ReloadAsync();
            await ChecagensRigidas.AssentarAsync(p);
        }
    }

    // ───────────────────────────── perfis e passeio ─────────────────────────────

    /// <summary>Para cada tela, o primeiro perfil (além do Master) que tem o item no menu: abre pelo menu dele e confere.</summary>
    private async Task PerfisDoMenuAsync(Janela j, IReadOnlyList<string> rotas, Dictionary<string, List<string>> cobertura)
    {
        var faltam = rotas.ToList();
        foreach (var perfil in PerfisDoMenu)
        {
            if (!TemTempo || faltam.Count == 0) break;
            await FecharTudoAsync(j);
            await j.Pagina.GotoAsync($"/previa/ver-como?perfil={perfil}");
            await ChecagensRigidas.AssentarAsync(j.Pagina);
            j.Perfil = perfil;
            var funcoes = (await ItensDoMenu.ListarAsync(j.Pagina)).Select(i => i.Caminho.Split(" > ").Last()).ToHashSet();
            foreach (var rota in faltam.ToList())
            {
                if (!TemTempo) break;
                var alvo = rota.Trim('/');
                var item = MenuDoSistema.Grupos.SelectMany(g => g.Itens).FirstOrDefault(i => i.Enderecos.Any(e => e.Split('?')[0].Trim('/') == alvo));
                if (item is null || !funcoes.Contains(item.Rotulo)) continue;
                var como = await EntrarAsync(j, rota);
                if (como != "menu") continue;   // a visão da porta não é deste perfil
                faltam.Remove(rota);
                await ConferirAsync(j, rota, "tela aberta", estaticas: true);
                cobertura[rota].Add($"ver como {perfil}");
            }
        }

        j.Perfil = "master";
        await j.Pagina.GotoAsync("/previa/ver-como?perfil=master");
        await ChecagensRigidas.AssentarAsync(j.Pagina);
    }

    /// <summary>O resto do tempo: o explorador (as mesmas ações dele), preso às telas do PR e sem ação perigosa.</summary>
    private async Task PassearAsync(Janela j, IReadOnlyList<string> rotas)
    {
        var semente = ConfiguracaoDosRobos.Semente;
        var sorte = new Random(semente);
        var acoes = 0;
        await EntrarAsync(j, rotas[sorte.Next(rotas.Count)]);
        while (TemTempo)
        {
            var aqui = "/" + Caminho(j.Pagina);
            if (!rotas.Contains(aqui)) await EntrarAsync(j, rotas[sorte.Next(rotas.Count)]);
            aqui = "/" + Caminho(j.Pagina);
            j.Passos.Add(await ExploradorTests.AgirAsync(j.Pagina, sorte, aqui, rotas, Perigoso));
            acoes++;
            await ChecagensRigidas.AssentarAsync(j.Pagina);
            await ConferirAsync(j, aqui, "passeio ao acaso", estaticas: false);
            if (await QuebrouAsync(j.Pagina)) await EntrarAsync(j, rotas[sorte.Next(rotas.Count)]);
        }

        Ambiente.Relatorio.Anotar($"{Nome}: passeio ao acaso com {acoes} ações nas telas do PR (semente {semente}; repita com CDML_ROBOS_SEMENTE={semente}).");
    }

    private static string Curto(string texto) => texto.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() is { } t && t.Length > 120 ? t[..120] + "…" : texto.Split('\n')[0];

    // ───────────────────────────── a janela de uma largura ─────────────────────────────

    /// <summary>Um navegador numa largura (o mesmo para todas as telas: a navegação pelo menu é a da pessoa), com o vigia e a rede.</summary>
    private sealed class Janela : IAsyncDisposable
    {
        private IBrowserContext _contexto = null!;

        public IPage Pagina { get; private set; } = null!;

        public Vigia Vigia { get; private set; } = null!;

        public int Largura { get; private init; }

        public bool Toque { get; private init; }

        public string Perfil { get; set; } = "master";

        public List<string> Passos { get; } = [];

        /// <summary>Respostas 4xx e janelas do navegador (alert/confirm) desde a última conferência.</summary>
        public List<string> Rede { get; } = [];

        public static async Task<Janela> AbrirAsync(AmbienteDosRobos ambiente, int largura, int altura, bool toque)
        {
            var j = new Janela { Largura = largura, Toque = toque };
            j._contexto = await ambiente.Navegador.NewContextAsync(new()
            {
                BaseURL = ambiente.Servidor.Endereco,
                StorageStatePath = ambiente.ArquivoDaSessao,
                ViewportSize = new() { Width = largura, Height = altura },
                HasTouch = toque,
                IsMobile = toque && largura < 600,
                Locale = "pt-BR",
                TimezoneId = "America/Sao_Paulo",
            });
            j._contexto.SetDefaultTimeout(8_000);
            j.Pagina = await j._contexto.NewPageAsync();
            j._contexto.Page += async (_, nova) => { if (nova != j.Pagina) await nova.CloseAsync(); };
            j.Vigia = new Vigia(j.Pagina, ambiente.Servidor);
            j.Pagina.Response += (_, r) =>
            {
                if (r.Status is >= 400 and < 500)
                {
                    lock (j.Rede) j.Rede.Add($"HTTP {r.Status} em {new Uri(r.Url).PathAndQuery}");
                }
            };
            j.Pagina.Dialog += async (_, d) =>
            {
                lock (j.Rede) j.Rede.Add($"janela do navegador apareceu: \"{d.Message}\"");
                await d.DismissAsync();
            };
            await j.Pagina.GotoAsync("/previa/ver-como?perfil=master");
            await ChecagensRigidas.AssentarAsync(j.Pagina);
            await j.Vigia.ConferirAsync(j.Pagina);   // a entrada não é de nenhuma tela do PR
            lock (j.Rede) j.Rede.Clear();
            return j;
        }

        public async ValueTask DisposeAsync() => await _contexto.DisposeAsync();
    }
}

/// <summary>
/// Defeito conhecido que o robô das mudanças não reprova (tests/CDML.Robos/Mudancas/ignorados.json): a tela (ou "*"), um pedaço
/// da frase do problema, o motivo e a validade. Vencido, volta a reprovar (e o relatório avisa).
/// </summary>
public sealed class Ignorados
{
    public static readonly Ignorados Vazia = new([]);

    private readonly IReadOnlyList<Linha> _linhas;

    private Ignorados(IReadOnlyList<Linha> linhas) => _linhas = linhas;

    public sealed record Linha(string Tela, string Problema, string Motivo, DateOnly Validade);

    public IEnumerable<string> Vencidos => _linhas.Where(l => l.Validade < Hoje).Select(l => $"{l.Tela}: \"{l.Problema}\" (venceu em {l.Validade:dd/MM/yyyy}; {l.Motivo})");

    private static DateOnly Hoje => DateOnly.FromDateTime(ConfiguracaoDosRobos.AgoraDaClinica.ToOffset(TimeSpan.FromHours(-3)).DateTime);

    public bool Ignora(string tela, string problema) =>
        _linhas.Any(l => l.Validade >= Hoje && (l.Tela == "*" || string.Equals(l.Tela.Trim('/'), tela.Trim('/'), StringComparison.OrdinalIgnoreCase))
                         && problema.Contains(l.Problema, StringComparison.OrdinalIgnoreCase));

    public static Ignorados Ler(string arquivo)
    {
        if (!File.Exists(arquivo)) return Vazia;
        using var doc = JsonDocument.Parse(File.ReadAllText(arquivo));
        var linhas = new List<Linha>();
        foreach (var e in doc.RootElement.GetProperty("ignorados").EnumerateArray())
        {
            linhas.Add(new Linha(e.GetProperty("tela").GetString()!, e.GetProperty("problema").GetString()!, e.GetProperty("motivo").GetString()!,
                DateOnly.ParseExact(e.GetProperty("validade").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }

        return new Ignorados(linhas);
    }
}
