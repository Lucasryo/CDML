using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>Os termos do "?" da Agenda (UI 10). Fora do .razor, que já passa do tamanho.</summary>
public static class AjudaDaAgenda
{
    public static readonly IReadOnlyList<TermoDaAjuda> Termos =
    [
        new("Do comando · confira", "o pop-out veio preenchido pela frase escrita no Ctrl K (\"marcar Ana amanhã 14h com Dra. Lia\"). Confira o que tem alerta; nada é gravado sem o seu clique."),
    ];
}
