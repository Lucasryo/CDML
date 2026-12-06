using System.Diagnostics.Metrics;

namespace CDML.Web.Situacao;

/// <summary>
/// v113 (medidores do sistema): os medidores próprios do CDML, no padrão do .NET (System.Diagnostics.Metrics). Quem lê é o
/// <see cref="SituacaoDoSistema"/>, dentro do próprio processo: nada sai do servidor e não há programa novo. Qualquer ferramenta
/// que entenda os medidores do .NET (dotnet-counters, OpenTelemetry) também os enxerga pelo nome, sem mudar o código.
/// Nenhum medidor leva dado de pessoa: a "tela" é o molde do endereço, sem identificador (<see cref="TelaDe"/>).
/// </summary>
public static class Medidores
{
    public const string Nome = "CDML.Sistema";
    public const string DasSessoes = "cdml.sessoes.abertas";
    public const string DoTempoDaTela = "cdml.tela.tempo";
    public const string DosErros = "cdml.erros";
    public const string DoTempoDoPedido = "cdml.http.tempo";

    private static readonly Meter Medidor = new(Nome);

    /// <summary>As sessões do Blazor abertas agora (uma por aba com o sistema aberto).</summary>
    public static readonly UpDownCounter<int> Sessoes = Medidor.CreateUpDownCounter<int>(DasSessoes, "{sessão}", "Sessões do Blazor abertas agora");

    /// <summary>Quanto o servidor levou para responder a cada ação da pessoa numa tela (clique, digitação, troca de tela).</summary>
    public static readonly Histogram<double> TempoDaTela = Medidor.CreateHistogram<double>(DoTempoDaTela, "ms", "Tempo de resposta do servidor a cada ação, por tela");

    /// <summary>
    /// Quanto o servidor levou para responder a cada pedido HTTP fora do circuito do Blazor (a primeira carga de uma página, /saude,
    /// DICOM, treinamento, portal, webhook, entrada), por molde da rota ("rota") e classe do código ("classe": 2xx, 3xx, 4xx, 5xx).
    /// Quem mede é o <see cref="MedidorDosPedidos"/>.
    /// </summary>
    public static readonly Histogram<double> TempoDoPedido = Medidor.CreateHistogram<double>(DoTempoDoPedido, "ms", "Tempo de resposta de cada pedido HTTP fora do circuito, por rota e classe do código");

    /// <summary>Os erros não tratados, por tela.</summary>
    public static readonly Counter<long> Erros = Medidor.CreateCounter<long>(DosErros, "{erro}", "Erros não tratados, por tela");

    /// <summary>A tela da ação que o servidor está respondendo agora (segue a chamada assíncrona); a caixa de erros lê daqui.</summary>
    public static readonly AsyncLocal<string?> TelaAgora = new();

    /// <summary>
    /// O molde do endereço, sem nada de pessoa: só o caminho (nunca o que vem depois de "?"), e todo trecho que não é uma palavra
    /// fixa de rota (só letras minúsculas e hífen; com maiúscula já não é) vira "{id}": código do paciente, número, chave de acesso do portal.
    /// "/pacientes/3f2b…/evolucoes" vira "/pacientes/{id}/evolucoes".
    /// </summary>
    public static string TelaDe(string? endereco)
    {
        if (string.IsNullOrWhiteSpace(endereco)) return "/";
        // No Linux, "/recepcao/caixa?dia=…" também passa por endereço absoluto (de arquivo): só http(s) conta como endereço inteiro.
        var caminho = Uri.TryCreate(endereco, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.AbsolutePath : endereco;
        caminho = caminho.Split('?', '#')[0];
        var partes = caminho.Split('/', StringSplitOptions.RemoveEmptyEntries).Take(8).Select(p => PalavraDeRota(p) ? p : "{id}");
        return "/" + string.Join('/', partes);
    }

    private static bool PalavraDeRota(string parte) =>
        parte.Length is > 0 and <= 40 && char.IsAsciiLetterLower(parte[0]) && parte.All(c => char.IsAsciiLetterLower(c) || c == '-');
}
