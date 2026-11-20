namespace CDML.Web.Moldura;

/// <summary>
/// O título da tela aberta, para a barra de cima do celular (D023 do dossiê, 20/11/2026): antes ela mostrava o nome da seção do
/// menu ("Meu dia") em telas que eram outra coisa (a Receita, o atendimento da Maria). A tela diz o título junto com o
/// endereço; a barra só mostra o título quando o endereço é o da tela atual, para nunca ficar o da tela anterior. Sem título,
/// a barra fica só com o símbolo da marca.
/// </summary>
public sealed class TituloDaTela
{
    private string? _caminho;

    public string? Titulo { get; private set; }

    /// <summary>Avisa a barra de cima que o título mudou.</summary>
    public event Action? Mudou;

    public void Definir(string caminho, string? titulo)
    {
        var limpo = string.IsNullOrWhiteSpace(titulo) ? null : titulo.Trim();
        if (_caminho == caminho && Titulo == limpo) return;
        (_caminho, Titulo) = (caminho, limpo);
        Mudou?.Invoke();
    }

    /// <summary>O título, se for o da tela deste endereço; nulo se ainda é o da tela anterior.</summary>
    public string? Para(string caminho) => _caminho == caminho ? Titulo : null;

    /// <summary>O caminho do endereço, sem a consulta e sem a âncora: a mesma tela com outro filtro tem o mesmo título.</summary>
    public static string Caminho(string uri) => new Uri(uri).AbsolutePath;
}
