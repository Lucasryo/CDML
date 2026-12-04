using System.Text.RegularExpressions;
using CDML.Robos.Apoio;
using FluentAssertions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace CDML.Robos.Roteiro;

/// <summary>
/// Lição 17 do CI ("o robô não pode depender do dia nem da hora"): o "Faltou" da Recepção do dia só existe depois do horário
/// marcado (B30). De manhã cedo, antes do primeiro horário em aberto da prévia (a rodada v111 rodou às 08:36 de Brasília), ninguém
/// passou do horário e a tela, certa, não tem "Faltou" nenhum: o robô que procurava a linha com o botão estourava o prazo sem
/// defeito no sistema. Aqui o robô confere a regra pelo relógio da clínica antes de seguir.
/// </summary>
public static partial class FaltaNoRelogio
{
    /// <summary>
    /// Há linha com "Faltou" (a de <paramref name="comFalta"/>)? Sem nenhuma, prova que é a hora e não defeito: toda linha em aberto
    /// (com o "Chegou") tem horário marcado e ele ainda não chegou. Uma linha em aberto já passada do horário e sem "Faltou" reprova.
    /// Devolve falso quando o resto do roteiro não cabe agora (o caminho inteiro fica provado nas rodadas depois do primeiro horário).
    /// </summary>
    public static async Task<bool> HaQuemPassouDoHorarioAsync(Sessao s, ILocator comFalta)
    {
        var p = s.Pagina;
        await Expect(p.Locator("main [data-linha]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        if (await comFalta.CountAsync() > 0) return true;

        var agora = TimeOnly.FromDateTime(Ajuda.Agora.DateTime);
        var horarios = await p.Locator("main [data-linha]").Filter(new() { Has = p.Locator("[data-acao-rapida=chegada]") }).Locator("[data-horario]").AllInnerTextsAsync();
        foreach (var texto in horarios)
        {
            var hora = Horario().Match(texto);
            hora.Success.Should().BeTrue($"às {agora:HH:mm} não há \"Faltou\" na tela, e uma linha em aberto sem horário (\"{texto.Trim()}\") já deveria ter o botão");
            TimeOnly.ParseExact(hora.Value, "HH:mm", Ajuda.PtBr).Should().BeAfter(agora, $"a linha das {hora.Value} passou do horário às {agora:HH:mm} e não tem o \"Faltou\"");
        }

        s.Passo($"às {agora:HH:mm} ninguém em aberto passou do horário ({horarios.Count} em aberto, todos mais tarde): não há falta a registrar; o resto do roteiro não cabe agora");
        return false;
    }

    [GeneratedRegex(@"\d{2}:\d{2}")]
    private static partial Regex Horario();
}
