using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>A notificação que a substância exige (Portaria SVS/MS 344/1998).</summary>
public enum NotificacaoExigida
{
    /// <summary>Listas A1, A2 e A3: notificação de receita A (amarela).</summary>
    Amarela = 1,

    /// <summary>Listas B1 e B2: notificação de receita B (azul).</summary>
    Azul = 2,
}

/// <summary>
/// A regra da notificação de receita, num lugar só (requisito legal L6). A notificação amarela (A) e a azul (B) têm numeração
/// dada pela Vigilância Sanitária e saem do talonário oficial: o sistema NÃO as emite em papel comum. Receita simples e receita
/// de controle especial que levam uma dessas substâncias são recusadas, com a frase do que fazer. Não há "emitir mesmo assim":
/// é exigência sanitária, não alerta clínico.
/// <para>
/// A lista é das substâncias mais prescritas em consultório, pelo nome genérico (DCB). Conferir com a lista vigente da Portaria
/// 344 (Anvisa) antes de cada publicação; a lista muda por resolução. Ficaram de fora as que têm adendo de exceção em
/// associação (codeína, tramadol), que seguem a receita de controle especial.
/// </para>
/// <para>
/// Limite: a conferência é pelo nome do princípio ativo; o nome comercial passa. O médico confere (decisão em
/// docs/decisoes/prontuario-e-receitas-controladas.md).
/// </para>
/// </summary>
public static class RegrasDaNotificacaoDeReceita
{
    private static readonly (string Substancia, string Lista, NotificacaoExigida Notificacao)[] Substancias =
    [
        // A1 e A2: entorpecentes.
        ("morfina", "A1", NotificacaoExigida.Amarela),
        ("metadona", "A1", NotificacaoExigida.Amarela),
        ("oxicodona", "A1", NotificacaoExigida.Amarela),
        ("fentanila", "A1", NotificacaoExigida.Amarela),
        ("fentanil", "A1", NotificacaoExigida.Amarela),
        ("petidina", "A1", NotificacaoExigida.Amarela),
        ("meperidina", "A1", NotificacaoExigida.Amarela),
        ("buprenorfina", "A1", NotificacaoExigida.Amarela),
        ("hidromorfona", "A1", NotificacaoExigida.Amarela),
        ("tapentadol", "A1", NotificacaoExigida.Amarela),

        // A3: psicotrópicos.
        ("metilfenidato", "A3", NotificacaoExigida.Amarela),
        ("lisdexanfetamina", "A3", NotificacaoExigida.Amarela),
        ("anfetamina", "A3", NotificacaoExigida.Amarela),

        // B1: psicotrópicos (benzodiazepínicos, barbitúricos e afins).
        ("diazepam", "B1", NotificacaoExigida.Azul),
        ("clonazepam", "B1", NotificacaoExigida.Azul),
        ("alprazolam", "B1", NotificacaoExigida.Azul),
        ("lorazepam", "B1", NotificacaoExigida.Azul),
        ("bromazepam", "B1", NotificacaoExigida.Azul),
        ("midazolam", "B1", NotificacaoExigida.Azul),
        ("clobazam", "B1", NotificacaoExigida.Azul),
        ("cloxazolam", "B1", NotificacaoExigida.Azul),
        ("flunitrazepam", "B1", NotificacaoExigida.Azul),
        ("nitrazepam", "B1", NotificacaoExigida.Azul),
        ("estazolam", "B1", NotificacaoExigida.Azul),
        ("fenobarbital", "B1", NotificacaoExigida.Azul),
        ("zolpidem", "B1", NotificacaoExigida.Azul),
        ("zopiclona", "B1", NotificacaoExigida.Azul),
        ("eszopiclona", "B1", NotificacaoExigida.Azul),

        // B2: anorexígenos.
        ("anfepramona", "B2", NotificacaoExigida.Azul),
        ("femproporex", "B2", NotificacaoExigida.Azul),
        ("mazindol", "B2", NotificacaoExigida.Azul),
        ("sibutramina", "B2", NotificacaoExigida.Azul),
    ];

    /// <summary>A primeira substância do item que exige notificação; nula quando nenhuma.</summary>
    public static (string Substancia, string Lista, NotificacaoExigida Notificacao)? Exigida(string item)
    {
        var palavras = RegrasDaAlergia.Palavras(item);
        foreach (var s in Substancias)
        {
            if (palavras.Contains(s.Substancia))
            {
                return s;
            }
        }

        return null;
    }

    /// <summary>
    /// Recusa a receita (simples ou de controle especial) que leva substância de notificação, citando TODOS os itens barrados numa
    /// frase só, pelo texto do item. Campo: itens.
    /// </summary>
    public static void Conferir(IEnumerable<string> itens)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var barrados = itens.Select(i => (Item: i.Trim(), Exigida: Exigida(i))).Where(x => x.Exigida is not null).ToList();
        if (barrados.Count == 0)
        {
            return;
        }

        var partes = barrados.Select(b => $"\"{Curto(b.Item)}\" pede notificação {(b.Exigida!.Value.Notificacao == NotificacaoExigida.Amarela ? "amarela (A)" : "azul (B)")}");
        throw new RegraVioladaException(
            $"{string.Join("; ", partes)}. Use o talonário da Vigilância Sanitária e tire {(barrados.Count == 1 ? "o item" : "os itens")} daqui.", "itens");
    }

    private static string Curto(string item) => item.Length <= 40 ? item : string.Concat(item.AsSpan(0, 39), "…");
}
