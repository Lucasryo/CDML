using System.Text.Json;
using System.Text.Json.Serialization;

namespace CDML.Robos.Treinamento;

/// <summary>
/// Um roteiro de vídeo de treinamento (contrato em treinamento/CONTRATO.md): o que mostrar, passo a passo, com a legenda.
/// O UX escreve; o robô de captura lê.
/// </summary>
public sealed record RoteiroDeTreinamento(
    string Id,
    string Titulo,
    string? Resumo,
    IReadOnlyList<string>? Perfis,
    int? Ordem,
    string? Categoria,
    string PerfilDaPrevia,
    IReadOnlyList<PassoDoRoteiro> Passos)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static RoteiroDeTreinamento Ler(string arquivo) =>
        JsonSerializer.Deserialize<RoteiroDeTreinamento>(File.ReadAllText(arquivo), Json)
        ?? throw new InvalidDataException($"Roteiro vazio: {arquivo}");
}

/// <summary>
/// Um passo: <c>acao</c> é abrir, clicar, digitar, escolher ou rolar. <c>menu</c> (módulo e item) usa o menu real.
/// Extensões do robô (opcionais): a ação <c>tecla</c> (texto = Escape, Enter...); <c>opcional</c> pula o passo se o alvo ou o destaque não existir (depende da semente);
/// <c>alternativa</c> é o seletor a iluminar quando o destaque não existe.
/// A ação <c>ler</c> (alvo + <c>variavel</c>) faz o mesmo num passo próprio, sem foto. Variável com "senha" no nome é segredo:
/// a tela é ofuscada (••••) antes de cada foto e o manifesto guarda •••• no lugar do valor, como em todo campo de senha.
/// <c>guardar</c> ({"usuario": "&lt;seletor&gt;"}) lê, DEPOIS da ação, o texto desses seletores em variáveis que o <c>texto</c>
/// dos passos seguintes usa como {{usuario}} (a senha provisória do portal, que só existe na hora). A ação <c>endereco</c>
/// (texto = "/portal/entrar") abre um endereço fora do menu da equipe: só para o portal do paciente, que a pessoa abre pelo
/// endereço; a foto do passo já é da tela nova.
/// </summary>
public sealed record PassoDoRoteiro(
    string Legenda,
    string? Acao,
    string? Alvo,
    string? Destaque,
    string? Texto,
    string? Espera,
    IReadOnlyList<string>? Menu,
    bool? Opcional = null,
    string? Alternativa = null,
    IReadOnlyDictionary<string, string>? Guardar = null,
    string? Variavel = null);

/// <summary>O retângulo (destaque) e o ponto (cursor) em pixels da imagem de 1920×1080.</summary>
public sealed record Retangulo(int X, int Y, int W, int H);

public sealed record Ponto(int X, int Y);

public sealed record PassoCapturado(int N, string Imagem, string? Depois, string Legenda, Retangulo? Destaque, Ponto? Cursor, string Acao, string? Texto);

/// <summary>O manifesto.json de capturas/&lt;id&gt;/, no formato do contrato.</summary>
public sealed record ManifestoDaCaptura(string Id, int Largura, int Altura, IReadOnlyList<PassoCapturado> Passos);

/// <summary>Um roteiro que não pôde ser capturado: vai para capturas/FALHAS.md e volta ao UX.</summary>
public sealed record FalhaDeCaptura(string Id, string Arquivo, int Passo, string Seletor, string Motivo, string Tela, string QuandoUtc);
