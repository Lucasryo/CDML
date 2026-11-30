using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CDML.Web.Moldura;

/// <summary>Um passo da pessoa antes do problema: a hora, a tela (sem número) e a ação (o data-acao, nunca o texto).</summary>
public sealed record PassoDoRelato(string Quando, string Onde, string Acao);

/// <summary>Uma caixa do desenho da tela: posição, tamanho e o tipo (botão, campo, título…). Nenhum texto.</summary>
public sealed record CaixaDoDesenho(int X, int Y, int Largura, int Altura, string Tipo);

/// <summary>O relato gravado (o código) ou recusado (a frase para a pessoa).</summary>
public sealed record ResultadoDoRelato(string? Codigo, string? Recusa);

/// <summary>
/// O freio de cada circuito (v98, revisão da Qualidade): no máximo 1 relato a cada 30 s e 10 por hora. Scoped: um por pessoa
/// conectada.
/// </summary>
public sealed class FreioDosRelatos
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(30);
    public const int PorHora = 10;
    private readonly List<DateTimeOffset> _enviados = [];

    /// <summary>A frase da recusa, ou nula se pode mandar agora.</summary>
    public string? Recusa(DateTimeOffset agora)
    {
        _enviados.RemoveAll(e => agora - e >= TimeSpan.FromHours(1));
        if (_enviados.Count > 0 && agora - _enviados[^1] < Intervalo) return "Você acabou de mandar um relato. Espere meio minuto para mandar outro.";
        return _enviados.Count >= PorHora ? "Você já mandou 10 relatos nesta hora. Tente mais tarde." : null;
    }

    public void Contar(DateTimeOffset agora) => _enviados.Add(agora);
}

/// <summary>O que o navegador junta (cdml.relato): os passos, o desenho da tela e o tamanho da janela.</summary>
public sealed record ColetaDoNavegador(IReadOnlyList<PassoDoRelato> Passos, IReadOnlyList<CaixaDoDesenho> Caixas, int Largura, int Altura);

/// <summary>
/// v98 (plano "páginas grandes", item 15): "Algo não funcionou?". Guarda o relato da pessoa numa pasta do servidor
/// (Relatos:Pasta; sem banco, sem migração) e devolve um código para ela citar. Nada de dado de paciente: o endereço perde os
/// números e o que vem depois do "?"; a ação só vale como chave (data-acao); o "print" é um desenho de caixas, sem nenhum texto;
/// CPF, telefone e e-mail digitados no comentário viram "•••". O Servidor lê a pasta e avisa a equipe.
/// </summary>
public sealed partial class RelatosDeProblema(string? pasta, ILogger<RelatosDeProblema> log)
{
    private static readonly JsonSerializerOptions Indentado = new() { WriteIndented = true };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Relato de problema {Codigo} na tela {Tela} ({Perfil})")]
    private static partial void Relatado(ILogger logger, string codigo, string tela, string perfil);

    public const int MaximoDePassos = 12;
    public const int MaximoDeCaixas = 400;
    public const int MaximoDoComentario = 600;

    /// <summary>Acima disto a pasta recusa relatos novos (disco do servidor): 2.000 arquivos ou 50 MB.</summary>
    public const int MaximoDeArquivos = 2000;
    public const long MaximoDeBytes = 50L * 1024 * 1024;
    public const string FraseDaPastaCheia = "Recebemos muitos relatos agora; tente mais tarde.";
    public const string FraseSemPasta = "O envio de relatos não está ligado neste servidor. Avise o suporte por telefone.";

    [LoggerMessage(Level = LogLevel.Warning, Message = "Relato recusado: {Motivo}")]
    private static partial void Recusado(ILogger logger, string motivo);

    /// <summary>
    /// A pasta dos relatos: Relatos:Pasta (na produção, /var/lib/cdml/relatos, fora da pasta da versão). Sem ela, só em
    /// Development cai em "relatos" ao lado do sistema; fora dele, nula (o relato é recusado com aviso no log, nunca cai na
    /// pasta da versão, que é do root e some com ela). Sem ambiente (testes), a pasta temporária.
    /// </summary>
    public static string? PastaDe(IServiceProvider sp)
    {
        ArgumentNullException.ThrowIfNull(sp);
        if (sp.GetService<IConfiguration>()?["Relatos:Pasta"] is { Length: > 0 } configurada) return configurada;
        return sp.GetService<IWebHostEnvironment>() is { } ambiente
            ? (ambiente.IsDevelopment() ? Path.Combine(ambiente.ContentRootPath, "relatos") : null)
            : Path.Combine(Path.GetTempPath(), "cdml-relatos");
    }

    public string? Pasta { get; } = pasta;

    /// <summary>Grava o relato (JSON e o desenho em SVG, só o dono lê: 0600 numa pasta 0700) e devolve o código; ou a recusa.</summary>
    public async Task<ResultadoDoRelato> GravarAsync(string tela, string perfil, string? comentario, ColetaDoNavegador coleta, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(coleta);
        if (Pasta is not { } pastaDoServidor)
        {
            Recusado(log, "Relatos:Pasta não definida fora do Development");
            return new(null, FraseSemPasta);
        }

        if (Cheia(pastaDoServidor))
        {
            Recusado(log, $"pasta cheia (mais de {MaximoDeArquivos} arquivos ou {MaximoDeBytes / (1024 * 1024)} MB)");
            return new(null, FraseDaPastaCheia);
        }

        var codigo = $"R-{agora:yyyyMMdd-HHmm}-{Convert.ToHexString(Guid.NewGuid().ToByteArray(), 0, 2)}";
        var relato = new
        {
            Codigo = codigo,
            Quando = agora.ToString("O", CultureInfo.InvariantCulture),
            Tela = LimparCaminho(tela),
            Perfil = LimparAcao(perfil),
            Comentario = LimparTexto(comentario),
            Passos = coleta.Passos.TakeLast(MaximoDePassos).Select(p => new PassoDoRelato(LimparHora(p.Quando), LimparCaminho(p.Onde), LimparAcao(p.Acao))).ToList(),
            Janela = new { coleta.Largura, coleta.Altura },
        };
        if (OperatingSystem.IsWindows()) Directory.CreateDirectory(pastaDoServidor);
        else Directory.CreateDirectory(pastaDoServidor, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await GravarArquivoAsync(Path.Combine(pastaDoServidor, codigo + ".json"), JsonSerializer.Serialize(relato, Indentado));
        await GravarArquivoAsync(Path.Combine(pastaDoServidor, codigo + ".svg"), Desenho(coleta));
        Relatado(log, codigo, relato.Tela, relato.Perfil);
        return new(codigo, null);
    }

    private static bool Cheia(string pasta)
    {
        if (!Directory.Exists(pasta)) return false;
        var arquivos = new DirectoryInfo(pasta).GetFiles();
        return arquivos.Length >= MaximoDeArquivos || arquivos.Sum(a => a.Length) >= MaximoDeBytes;
    }

    private static async Task GravarArquivoAsync(string caminho, string conteudo)
    {
        var opcoes = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) opcoes.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        await using var arquivo = new FileStream(caminho, opcoes);
        await using var escrita = new StreamWriter(arquivo, new UTF8Encoding(false));
        await escrita.WriteAsync(conteudo);
    }

    /// <summary>O endereço sem o que vem depois do "?" ou do "#" e com todo número ou identificador trocado por ":id".</summary>
    public static string LimparCaminho(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho)) return "/";
        var c = caminho.Split('?', '#')[0];
        if (Uri.TryCreate(c, UriKind.Absolute, out var u)) c = u.AbsolutePath;
        c = Identificador().Replace(c, ":id");
        return Numero().Replace(c, ":id");
    }

    /// <summary>A ação só vale como chave curta (data-acao): letras minúsculas, números e hífen. Qualquer outra coisa é "toque".</summary>
    public static string LimparAcao(string? acao) =>
        acao is { Length: > 0 and <= 40 } && ChaveDeAcao().IsMatch(acao) && !Identificador().IsMatch(acao) && !SoNumeros().IsMatch(acao) ? acao : "toque";

    /// <summary>O comentário sem CPF, telefone e e-mail, e com no máximo 600 caracteres.</summary>
    public static string? LimparTexto(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        if (t.Length > MaximoDoComentario) t = t[..MaximoDoComentario];
        t = Email().Replace(t, "•••");
        t = Cpf().Replace(t, "•••");
        return Telefone().Replace(t, "•••");
    }

    private static string LimparHora(string? quando) => quando is { Length: 8 } && Hora().IsMatch(quando) ? quando : "--:--:--";

    /// <summary>O "print": cada caixa vira um retângulo, com a cor do tipo. Nenhum elemento de texto entra no desenho.</summary>
    public static string Desenho(ColetaDoNavegador coleta)
    {
        ArgumentNullException.ThrowIfNull(coleta);
        var largura = Math.Clamp(coleta.Largura, 320, 3840);
        var altura = Math.Clamp(coleta.Altura, 320, 4320);
        var svg = new StringBuilder();
        svg.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {largura} {altura}\" width=\"{largura}\" height=\"{altura}\">");
        svg.Append(CultureInfo.InvariantCulture, $"<rect width=\"{largura}\" height=\"{altura}\" fill=\"#FFFFFF\"/>");
        foreach (var c in coleta.Caixas.Take(MaximoDeCaixas))
        {
            var (preenche, linha) = CorDoTipo(c.Tipo);
            svg.Append(CultureInfo.InvariantCulture,
                $"<rect x=\"{Math.Max(0, c.X)}\" y=\"{Math.Max(0, c.Y)}\" width=\"{Math.Max(1, c.Largura)}\" height=\"{Math.Max(1, c.Altura)}\" rx=\"4\" fill=\"{preenche}\" stroke=\"{linha}\"/>");
        }

        return svg.Append("</svg>").ToString();
    }

    private static (string Preenche, string Linha) CorDoTipo(string? tipo) => tipo switch
    {
        "botao" => ("#EAF6FB", "#017CA7"),
        "campo" => ("#FFFFFF", "#83878B"),
        "titulo" => ("#1D2022", "#1D2022"),
        "aviso" => ("#FFF3D5", "#855904"),
        "erro" => ("#FEE9E5", "#C21B0D"),
        "janela" => ("none", "#1D2022"),
        _ => ("#EEF0F3", "#D1D5D8"),
    };

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Identificador();

    [GeneratedRegex(@"(?<=/)\d+(?=/|$)")]
    private static partial Regex Numero();

    [GeneratedRegex(@"\d{3,}")]
    private static partial Regex SoNumeros();

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex ChaveDeAcao();

    [GeneratedRegex(@"[\w.+-]+@[\w-]+\.[\w.]+")]
    private static partial Regex Email();

    [GeneratedRegex(@"\d{3}\.?\d{3}\.?\d{3}-?\d{2}")]
    private static partial Regex Cpf();

    [GeneratedRegex(@"\(?\d{2}\)?\s?9?\d{4}[-\s]?\d{4}")]
    private static partial Regex Telefone();

    [GeneratedRegex(@"^\d{2}:\d{2}:\d{2}$")]
    private static partial Regex Hora();
}
