using CDML.Aplicacao.Portas;
using CDML.Dominio.Recursos;

namespace CDML.Web.Moldura;

/// <summary>Uma novidade da versão para a pessoa: o nome, uma frase e, quando há tela para abrir, o endereço do "Ver agora".</summary>
public sealed record NovidadeDaVersao(string Chave, string Nome, string Frase, string? Destino);

/// <summary>
/// v111, "O que há de novo": o que entrou na versão atual, DA ÁREA de quem está na tela. Nada é escrito à mão: a lista sai do
/// catálogo de recursos (<see cref="DefinicaoDeRecurso.NovoDesde"/> igual à versão atual), então o recurso que outra área
/// registrar aparece sozinho. Regras:
/// <list type="bullet">
/// <item>Versão atual: o maior número entre os <c>NovoDesde</c> do catálogo ("v111" vem depois de "v98").</item>
/// <item>Só recurso LIGADO para a pessoa, e com tudo de que ele depende ligado.</item>
/// <item>Só da área dela: recurso com rota, quem abre alguma rota dele; sem rota, quem vê no menu o setor da área
/// (<see cref="SetorDaArea"/>). A área "Equipe" é de todos.</item>
/// <item>"Ver agora" leva à primeira rota que a pessoa abre; sem rota, à tela citada no "onde" do catálogo ou à entrada do setor.</item>
/// </list>
/// As dicas por tela (<see cref="Novidades"/>) continuam como eram: são outra coisa (um lugar da tela, guardado no navegador).
/// </summary>
public static class NovidadesDaVersao
{
    private const string AreaDeTodos = "Equipe";

    /// <summary>A aba de Configuração › Recursos e o setor do menu que a mostra. "Equipe" não tem setor: vale para todos.</summary>
    private static readonly Dictionary<string, string> Setores = new(StringComparer.Ordinal)
    {
        ["Recepção"] = "Recepção",
        ["Portal"] = "Recepção",
        ["Consultório"] = "Consultório",
        ["Financeiro"] = "Financeiro",
        ["Faturamento"] = "Convênios",
        ["Gestão"] = "Gestão",
        ["Análise"] = "Gestão",
        ["Configuração"] = "Configuração",
    };

    /// <summary>As visões das portas juntadas, pelo rótulo: o "onde" do catálogo cita a tela pelo nome ("Pacientes para voltar").</summary>
    private static readonly IReadOnlyList<VisaoDaPorta> Visoes =
        [.. PortasDaClinica.Todos.Concat(PortasDoFinanceiro.Todos).Concat(PortasDaConfiguracao.Todos).Concat(PortasDaAnaliseEGestao.Todos).SelectMany(g => g.Visoes)];

    public static string? SetorDaArea(string area) => area is not null && Setores.TryGetValue(area, out var s) ? s : null;

    /// <summary>O número da rodada: "v111" é 111, "v98" é 98; sem número, nulo.</summary>
    public static int? Numero(string? versao)
    {
        if (string.IsNullOrWhiteSpace(versao)) return null;
        var digitos = new string(versao.SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digitos, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    /// <summary>
    /// A versão atual: o <c>NovoDesde</c> de maior número do catálogo; nula se nenhum recurso tem rodada. v114: o piloto que nasce
    /// desligado (<c>LigadoPorPadrao: false</c>) não conta: sozinho numa rodada, ele esvaziava a lista de novidades de todo mundo.
    /// </summary>
    public static string? VersaoAtual(IEnumerable<DefinicaoDeRecurso>? catalogo = null) =>
        (catalogo ?? CatalogoDeRecursos.Todos).Where(d => d.LigadoPorPadrao && Numero(d.NovoDesde) is not null).OrderByDescending(d => Numero(d.NovoDesde)).Select(d => d.NovoDesde).FirstOrDefault();

    /// <summary>As novidades da versão atual para quem vê estes setores e abre estes endereços. Com o próprio recurso desligado, nenhuma.</summary>
    /// <param name="grupos">O menu da pessoa (permissão e recursos já aplicados).</param>
    /// <param name="podeAbrir">A pessoa abre este endereço? (a permissão da tela e o recurso da rota).</param>
    public static IReadOnlyList<NovidadeDaVersao> Para(IReadOnlyList<DefinicaoDeRecurso> catalogo, IReadOnlySet<string> desligados, IReadOnlyList<GrupoDoMenu> grupos,
        Func<string, bool> podeAbrir)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        ArgumentNullException.ThrowIfNull(desligados);
        ArgumentNullException.ThrowIfNull(grupos);
        ArgumentNullException.ThrowIfNull(podeAbrir);
        if (desligados.Contains(RecursosDaGestaoV111.OQueHaDeNovo) || VersaoAtual(catalogo) is not { } versao) return [];
        var porChave = catalogo.GroupBy(d => d.Chave, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var lista = new List<NovidadeDaVersao>();
        foreach (var d in catalogo.Where(d => d.NovoDesde == versao && d.Chave != RecursosDaGestaoV111.OQueHaDeNovo))
        {
            if (!Ligado(d, porChave, desligados)) continue;
            if (d.Rotas is { Count: > 0 } rotas)
            {
                // Com rota: é da área de quem abre a tela.
                if (rotas.Select(r => r.Trim('/')).FirstOrDefault(podeAbrir) is { } rota) lista.Add(new NovidadeDaVersao(d.Chave, d.Nome, d.Descricao, rota));
                continue;
            }

            if (d.Area == AreaDeTodos)
            {
                // De todos; mas se o "onde" cita uma tela que a pessoa não abre, não é dela.
                if (TelaCitada(d, grupos, podeAbrir) is var (cita, destino) && (!cita || destino is not null)) lista.Add(new NovidadeDaVersao(d.Chave, d.Nome, d.Descricao, destino));
                continue;
            }

            if (SetorDaArea(d.Area) is not { } setor || grupos.FirstOrDefault(g => g.Titulo == setor) is not { } grupo) continue;
            // O "onde" cita uma tela e a pessoa não a abre: a novidade não é dela (nada de "Ver agora" para a entrada do setor).
            var (citada, tela) = TelaCitada(d, grupos, podeAbrir);
            if (citada && tela is null) continue;
            lista.Add(new NovidadeDaVersao(d.Chave, d.Nome, d.Descricao, tela ?? MenuDoSistema.Entrada(grupo).Href));
        }

        return lista;
    }

    /// <summary>As novidades de quem está na tela, com o menu e os desligados que a moldura já leu (nenhuma ida ao banco).</summary>
    public static IReadOnlyList<NovidadeDaVersao> ParaAPessoa(IUsuarioAtual usuario, IReadOnlyList<GrupoDoMenu> grupos, IReadOnlySet<string> desligados)
    {
        ArgumentNullException.ThrowIfNull(usuario);
        return Para(CatalogoDeRecursos.Todos, desligados, grupos, e => PermissaoDasTelas.PodeAbrir(usuario, e) && RotasDosRecursos.Abre(e, desligados));
    }

    /// <summary>Ligado para a pessoa, e tudo de que depende também (desligar o pai desliga o filho).</summary>
    private static bool Ligado(DefinicaoDeRecurso d, Dictionary<string, DefinicaoDeRecurso> porChave, IReadOnlySet<string> desligados)
    {
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        for (var x = d; x is not null && vistos.Add(x.Chave); x = x.DependeDe is { } pai && porChave.TryGetValue(pai, out var p) ? p : null)
        {
            if (desligados.Contains(x.Chave)) return false;
        }

        return true;
    }

    /// <summary>
    /// A tela que o "onde" do catálogo cita ("Recepção › Pacientes para voltar › Sugeridos"): a visão de uma porta ou a função do
    /// menu com esse nome, se a pessoa abre. A mais específica (a última citada) vence. Nula se nenhuma parte é uma tela dela.
    /// </summary>
    private static (bool Cita, string? Destino) TelaCitada(DefinicaoDeRecurso d, IReadOnlyList<GrupoDoMenu> grupos, Func<string, bool> podeAbrir)
    {
        foreach (var parte in d.Onde.Split('›', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            if (Visoes.FirstOrDefault(v => v.Rotulo == parte && podeAbrir(v.Endereco)) is { } visao) return (true, visao.Endereco);
            if (grupos.SelectMany(g => g.Itens).FirstOrDefault(i => i.Rotulo == parte && !i.Fase2) is { } item) return (true, item.Href);
            // A parte é uma tela do sistema (visão de porta ou função do menu inteiro), mas não uma que a pessoa abre: a mais específica decide.
            if (Visoes.Any(v => v.Rotulo == parte) || MenuDoSistema.Grupos.SelectMany(g => g.Itens).Any(i => i.Rotulo == parte && !i.Fase2)) return (true, null);
        }

        return (false, null);
    }
}
