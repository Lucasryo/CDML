namespace CDML.Dominio.Recursos;

/// <summary>Os recursos que o Design e UX liga e desliga em Configuração › O que a clínica usa (v111).</summary>
public sealed class RecursosDoDesign : IRecursosDaArea
{
    public const string PergunteAoCdml = "pergunte-ao-cdml";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(PergunteAoCdml, "Pergunte ao CDML",
            "No Ctrl K, a pessoa digita como fala (\"quanto recebi ontem\", \"quem faltou hoje\") e recebe o número e o botão da tela já filtrada. Regras fixas no próprio sistema: não usa serviço de fora nem inteligência artificial, e só responde o que o perfil pode ver.",
            "Equipe", "Ctrl K, em todas as telas", NovoDesde: "v111"),
    ];
}
