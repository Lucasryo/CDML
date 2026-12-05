using AngleSharp.Dom;

namespace CDML.Testes.Telas;

/// <summary>
/// v114: o botão principal travado que leva ao que falta (Botao.LevaA) não usa mais o atributo disabled: continua recebendo o clique
/// e o foco (aria-disabled="true") para levar a pessoa até o campo que falta. Para os testes, "travado" é um ou outro: a ação não
/// roda. Os botões sem LevaA seguem com disabled, como sempre.
/// </summary>
public static class BotaoTravado
{
    public static bool Travado(this IElement botao)
    {
        ArgumentNullException.ThrowIfNull(botao);
        return botao.HasAttribute("disabled") || botao.GetAttribute("aria-disabled") == "true" && botao.HasAttribute("data-leva-a");
    }
}
