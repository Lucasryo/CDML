using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Aplicacao.Treinamento;

/// <summary>
/// Treinamento (dono, 21/11/2026): os vídeos que ensinam o sistema, um conjunto por perfil. Todo perfil da equipe nasce com a
/// permissão; o Painel de chamada (a conta da TV) não.
/// </summary>
public static class PermissoesDoTreinamento
{
    [Permissao("Treinamento", "ver os vídeos", Descricao = "Abrir a aba Treinamento e assistir aos vídeos do próprio perfil.",
        PerfisDePartida = PerfilDePartida.Financeiro | PerfilDePartida.Recepcao | PerfilDePartida.Profissional | PerfilDePartida.Enfermagem)]
    public const string Ver = "Treinamento.Ver";
}

/// <summary>Um vídeo do catálogo instalado no servidor (catalogo.json, gerado junto com os vídeos).</summary>
/// <param name="Perfis">Os nomes dos perfis que veem o vídeo ("Recepção", "Profissional"…). Vazio: todos.</param>
/// <param name="Video">O nome do arquivo do vídeo, na pasta do treinamento. Os três nomes são relativos e ficam dentro dela.</param>
public sealed record VideoDoTreinamento(string Id, string Titulo, string? Resumo, IReadOnlyList<string> Perfis, string? Categoria, int Ordem,
    int DuracaoEmSegundos, string Video, string? Poster, string? Legendas);

public enum ArquivoDoTreinamento
{
    Video,
    Poster,
    Legendas,
}

/// <summary>O catálogo dos vídeos, lido da pasta do servidor (Treinamento__Pasta). Sem pasta ou sem catálogo: lista vazia.</summary>
public interface ICatalogoDoTreinamento
{
    /// <summary>Falso quando o catálogo não existe ou não pôde ser lido: a tela diz que os vídeos não foram instalados.</summary>
    bool Instalado { get; }

    IReadOnlyList<VideoDoTreinamento> Videos();

    /// <summary>O caminho completo do arquivo do vídeo, só se ele existe e fica DENTRO da pasta; nulo em qualquer outro caso.</summary>
    string? Caminho(string id, ArquivoDoTreinamento arquivo);
}

/// <summary>O que a tela mostra: os vídeos da pessoa e se ela pode ver os de todos os perfis (Master e Gerente).</summary>
/// <param name="Perfil">O nome do perfil da pessoa, quando lido.</param>
public sealed record TreinamentoDaPessoa(bool Instalado, bool VeTodos, string? Perfil, IReadOnlyList<VideoDoTreinamento> Videos);

/// <summary>As regras de quem vê o quê, sem banco: testáveis sozinhas.</summary>
public static class RegrasDoTreinamento
{
    /// <summary>Os perfis que o filtro do Master e do Gerente oferece, na ordem da tela.</summary>
    public static readonly IReadOnlyList<string> PerfisConhecidos =
        [Perfil.NomeRecepcao, Perfil.NomeProfissional, Perfil.NomeEnfermagem, Perfil.NomeFinanceiro, Perfil.NomeGerente, Perfil.NomeMaster];

    /// <summary>
    /// Master (todas as permissões) e Gerente veem todos. Perfil criado pela clínica, com um nome que nenhum vídeo cita, também
    /// vê todos: melhor que uma aba vazia. Perfil desconhecido (não lido): todos.
    /// </summary>
    public static bool VeTodos(string? perfil, bool todasAsPermissoes, IEnumerable<VideoDoTreinamento> videos)
    {
        ArgumentNullException.ThrowIfNull(videos);
        if (todasAsPermissoes || string.IsNullOrWhiteSpace(perfil)) return true;
        if (Igual(perfil, Perfil.NomeGerente) || Igual(perfil, Perfil.NomeMaster) || Igual(perfil, Perfil.NomeGestor)) return true;
        return !videos.Any(v => v.Perfis.Any(p => Igual(p, perfil)));
    }

    /// <summary>O vídeo vale para o perfil: sem perfis declarados, vale para todos.</summary>
    public static bool ValePara(VideoDoTreinamento video, string? perfil, bool veTodos)
    {
        ArgumentNullException.ThrowIfNull(video);
        return veTodos || video.Perfis.Count == 0 || video.Perfis.Any(p => Igual(p, perfil));
    }

    /// <summary>A lista da pessoa, na ordem do catálogo (ordem, depois título).</summary>
    public static IReadOnlyList<VideoDoTreinamento> Visiveis(IEnumerable<VideoDoTreinamento> videos, string? perfil, bool veTodos) =>
        videos.Where(v => ValePara(v, perfil, veTodos)).OrderBy(v => v.Ordem).ThenBy(v => v.Titulo, StringComparer.CurrentCulture).ToList();

    /// <summary>"1 min 20 s", "45 s", "2 min".</summary>
    public static string Duracao(int segundos)
    {
        if (segundos <= 0) return string.Empty;
        var (m, s) = (segundos / 60, segundos % 60);
        return m == 0 ? $"{s} s" : s == 0 ? $"{m} min" : $"{m} min {s} s";
    }

    private static bool Igual(string? a, string? b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>O treinamento para quem está na tela (ou na requisição do vídeo).</summary>
public interface IServicoDoTreinamento
{
    Task<TreinamentoDaPessoa> ParaQuemEstaAquiAsync(CancellationToken ct = default);

    /// <summary>O arquivo, só se a pessoa pode ver aquele vídeo; nulo em qualquer outro caso (sem permissão, outro perfil, fora da pasta).</summary>
    Task<string?> ArquivoAsync(string id, ArquivoDoTreinamento arquivo, CancellationToken ct = default);
}

public sealed class ServicoDoTreinamento(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICatalogoDoTreinamento catalogo)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoTreinamento
{
    public async Task<TreinamentoDaPessoa> ParaQuemEstaAquiAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDoTreinamento.Ver)) return new TreinamentoDaPessoa(catalogo.Instalado, false, null, []);
        var todos = catalogo.Videos();
        var (perfil, todasAsPermissoes) = await PerfilAsync(ct).ConfigureAwait(false);
        var veTodos = RegrasDoTreinamento.VeTodos(perfil, todasAsPermissoes, todos);
        return new TreinamentoDaPessoa(catalogo.Instalado, veTodos, perfil, RegrasDoTreinamento.Visiveis(todos, perfil, veTodos));
    }

    public async Task<string?> ArquivoAsync(string id, ArquivoDoTreinamento arquivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(id) || !Usuario.Pode(PermissoesDoTreinamento.Ver)) return null;
        var pessoa = await ParaQuemEstaAquiAsync(ct).ConfigureAwait(false);
        return pessoa.Videos.Any(v => v.Id == id) ? catalogo.Caminho(id, arquivo) : null;
    }

    /// <summary>O nome do perfil da pessoa. Sem usuário ou sem perfil lido: nulo (a regra mostra todos: vídeo de treinamento não é dado sensível).</summary>
    private async Task<(string? Perfil, bool TodasAsPermissoes)> PerfilAsync(CancellationToken ct)
    {
        if (Usuario.Id is not { } id) return (null, false);
        var linha = await Dados.PrimeiroAsync(
            from u in Dados.Ler<Usuario>()
            join p in Dados.Ler<Perfil>() on u.PerfilId equals p.Id
            where u.Id == id
            select new { p.Nome, p.TodasAsPermissoes }, ct).ConfigureAwait(false);
        return linha is null ? (null, false) : (linha.Nome, linha.TodasAsPermissoes);
    }
}

public static class RegistroDoTreinamento
{
    public static IServiceCollection AddTreinamento(this IServiceCollection servicos)
    {
        servicos.TryAddScoped<ServicoDoTreinamento>();
        servicos.TryAddScoped<IServicoDoTreinamento>(sp => sp.GetRequiredService<ServicoDoTreinamento>());
        return servicos;
    }
}

/// <summary>O catálogo sem vídeos: a prévia e os testes sem pasta.</summary>
public sealed class CatalogoVazioDoTreinamento : ICatalogoDoTreinamento
{
    public static readonly CatalogoVazioDoTreinamento Instancia = new();

    public bool Instalado => false;

    public IReadOnlyList<VideoDoTreinamento> Videos() => [];

    public string? Caminho(string id, ArquivoDoTreinamento arquivo) => null;
}
