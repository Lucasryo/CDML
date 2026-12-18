using System.Text.RegularExpressions;
using CDML.Aplicacao.Gestao;

namespace CDML.Aplicacao.Recepcao.Apoio;

/// <summary>Uma linha da história, já em frase. <paramref name="Dinheiro"/>: fala de conta ou de recebimento (só para quem vê o financeiro).</summary>
public sealed record FraseDaHistoria(string Texto, bool Dinheiro);

/// <summary>
/// v111: a trilha de auditoria de um agendamento em frases simples. Cada ação conhecida ("agenda.remarcado", "recepcao.chegada",
/// "balcao.recebido"…) tem a frase dela, com o detalhe que a trilha já guarda (de → para, forma e valor). A ação desconhecida
/// vira uma frase genérica, sem o texto gravado: o texto de uma ação que esta lista não conhece pode trazer valor ou dado de
/// saúde, e a recepção não lê nenhum dos dois por aqui.
/// </summary>
public static partial class FrasesDaHistoria
{
    public const string Generica = "Outra alteração registrada";

    public const string GenericaDeDinheiro = "Conta do atendimento alterada";

    /// <summary>A frase da ação. <paramref name="comValores"/> falso: a frase de dinheiro sai sem o valor (quem chama decide se a mostra).</summary>
    public static FraseDaHistoria Traduzir(string acao, string? resumo, bool comValores = true)
    {
        ArgumentNullException.ThrowIfNull(acao);
        var r = resumo ?? string.Empty;
        return acao switch
        {
            "agenda.marcado" => Simples(Quando(r) is { } q ? $"Marcado para {q}" : "Marcado"),
            "agenda.encaixe" => Simples(Quando(r) is { } q ? $"Encaixado para {q}" : "Encaixado"),
            "agenda.confirmado" => Simples(Tem(r, "WhatsApp") ? "Presença confirmada pelo WhatsApp" : Tem(r, "pelo portal") ? "Paciente confirmou pelo portal" : "Presença confirmada"),
            "agenda.remarcado" => Simples(DeParaDoRemarcar().Match(r) is { Success: true } m ? $"Remarcado de {m.Groups[1].Value} para {m.Groups[2].Value}" : "Remarcado"),
            "agenda.cancelado" => Simples(Tem(r, "WhatsApp") ? "Cancelado a pedido do paciente pelo WhatsApp" : Tem(r, "imprevisto") ? "Cancelado por imprevisto do profissional" : "Cancelado"),
            "agenda.contato" => Simples(r.StartsWith("Contato", StringComparison.Ordinal) ? r : "Contato com o paciente registrado"),
            "agenda.atendimento-trocado" => Simples(DaTroca(r) is { } troca ? $"Atendimento trocado: {troca}" : "Atendimento trocado"),
            "agenda.sem-pacote" => Simples("Ficou sem pacote: passa a ser cobrado à parte"),
            "recepcao.chegada" => Simples(Chegada(r)),
            "recepcao.chegada-desfeita" => Simples("Chegada desfeita"),
            "recepcao.falta" => Simples("Faltou"),
            "recepcao.falta-desfeita" => Simples("Falta desfeita"),
            "recepcao.chamada" or "consultorio.chamada" => Simples("Chamado"),
            "recepcao.em-atendimento" => Simples("Atendimento iniciado"),
            "recepcao.atendido" => Simples(Tem(r, "sozinho") ? "Atendido (concluído sozinho pelo prazo do profissional)" : Tem(r, "consultório") ? "Atendido (finalizado no consultório)" : "Atendido"),
            "recepcao.saida" => Simples("Saiu"),
            "recepcao.prioridade" => Simples("Prioridade alterada"),
            "recepcao.declaracao" => Simples("Declaração de comparecimento emitida"),
            "recepcao.guia-enviada" => Simples(NumeroDaGuia().Match(r) is { Success: true } m ? $"Guia {m.Groups[1].Value} enviada ao faturamento" : "Guia enviada ao faturamento"),
            "recepcao.guia-pendente" => Simples("Guia pendente para o faturamento"),
            "recepcao.guia-codigo" => Simples("Código do procedimento informado para a guia"),
            "recepcao.exame-trazido" => Simples("Exame trazido pelo paciente anexado"),
            "recepcao.exame-tirado" => Simples("Exame trazido pelo paciente retirado"),
            "autorizacao.pedida" => Simples("Autorização pedida ao convênio"),
            "autorizacao.autorizada" => Simples("Convênio autorizou"),
            "autorizacao.negada" => Simples("Convênio negou a autorização"),
            "crm.confirmacao-pedida" => Simples("Confirmação pedida ao paciente"),
            "crm.confirmacao-respondida" => Simples("Paciente respondeu ao pedido de confirmação"),
            "whatsapp.pedido-fechado" => Simples("Pedido do paciente pelo WhatsApp fechado"),
            "portal.consulta-marcada" => Simples("Marcado pelo paciente no portal"),
            "portal.aviso-de-chegada" => Simples("Paciente avisou que chegou"),
            "portal.aviso-de-atraso" => Simples(MinutosDoAtraso().Match(r) is { Success: true } m ? $"Paciente avisou atraso de {m.Groups[1].Value} min" : "Paciente avisou atraso"),
            "whatsapp.confirmacao" => Simples("Pedido de confirmação enviado pelo WhatsApp"),
            "whatsapp.confirmacao-manual" => Simples("Mensagem de confirmação aberta no WhatsApp"),
            "whatsapp.lembrete" => Simples("Lembrete enviado pelo WhatsApp"),
            "sala.registrado" => Simples("Passagem pela sala registrada"),
            // O extra diz o valor: sem o financeiro, fica só o fato.
            "recepcao.procedimento" => new(comValores && r.IndexOf(": ", StringComparison.Ordinal) is var i and >= 0 ? $"Extra acrescentado: {r[(i + 2)..]}" : "Extra acrescentado", false),
            "recepcao.procedimento-removido" => Simples("Extra retirado"),
            "balcao.recebido" => DeDinheiro(comValores && Recebido().Match(r) is { Success: true } m ? $"Recebido {m.Groups[1].Value} em {m.Groups[2].Value.Trim()}" : "Recebido no balcão"),
            "balcao.estornado" => DeDinheiro("Recebimento estornado"),
            "balcao.devolvido-parte" => DeDinheiro("Parte do valor devolvida ao paciente"),
            "titulo.lancado" => DeDinheiro(comValores && Valores().Matches(r) is { Count: > 0 } v ? $"Conta a receber lançada: {v[^1].Value}" : "Conta a receber lançada"),
            "titulo.cancelado" => DeDinheiro("Conta a receber cancelada"),
            "titulo.valor" or "titulo.valor-ajustado" => DeDinheiro((comValores && DeParaDoValor().Match(r) is { Success: true } m
                ? $"Valor da conta: de {m.Groups[1].Value} para {m.Groups[2].Value}" : "Valor da conta alterado") + NaTroca(r)),
            _ => EhDeDinheiro(acao) ? DeDinheiro(GenericaDeDinheiro + NaTroca(r)) : Simples(Generica),
        };
    }

    /// <summary>A ação fala de dinheiro: é da área Financeiro ou Estornos da auditoria (título, parcela, balcão, pacote, preço…).</summary>
    public static bool EhDeDinheiro(string acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        // O repasse do profissional é dinheiro em qualquer área em que a auditoria o guarde: só para quem vê o financeiro.
        return acao.StartsWith(PrefixoDoRepasse, StringComparison.Ordinal)
            || RegrasDaAuditoria.Area(FonteDaAuditoria.Acao, acao) is AreaDaAuditoria.Financeiro or AreaDaAuditoria.Estornos;
    }

    public const string PrefixoDoRepasse = "repasse.";

    /// <summary>O andamento técnico da entrega do WhatsApp (uma linha por mudança de estado): não é história para quem atende.</summary>
    public const string PrefixoDeSistema = "whatsapp.status.";

    /// <summary>As ações de sistema que a história não conta (a consulta já as deixa de fora).</summary>
    public static readonly string[] AcoesDeSistema = ["whatsapp.recebida", "whatsapp.interrompida", "estoque.consumo"];

    /// <summary>A ação é de sistema: não entra na história do horário.</summary>
    public static bool EhDeSistema(string acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        return acao.StartsWith(PrefixoDeSistema, StringComparison.Ordinal) || AcoesDeSistema.Contains(acao);
    }

    /// <summary>O motivo só acompanha as ações em que quem agiu o escreveu para os outros lerem (cancelar, guia pendente, estorno).</summary>
    public static bool MostraOMotivo(string acao) => acao is "agenda.cancelado" or "recepcao.guia-pendente" or "recepcao.falta-desfeita" or "recepcao.chegada-desfeita"
        or "balcao.estornado" or "titulo.cancelado" or "autorizacao.negada";

    /// <summary>
    /// v122: de qual para qual atendimento, como a história mostra ("TN Translucência nucal → USG Gestação inicial"). Os nomes vêm
    /// do cadastro dos tipos de atendimento; sem os dois, nulo.
    /// </summary>
    public static string? DeParaDoAtendimento(string? de, string? para) =>
        de is { Length: > 0 } && para is { Length: > 0 } ? $"{de.Trim()} → {para.Trim()}" : null;

    /// <summary>O "de → para" que a trilha da troca guarda ("trocado de X para Y; valor…", ou "Troca de atendimento: de X para Y").</summary>
    public static string? DaTroca(string? resumo) =>
        resumo is { Length: > 0 } && DeParaDaTroca().Match(resumo) is { Success: true } m ? DeParaDoAtendimento(m.Groups[1].Value, m.Groups[2].Value) : null;

    /// <summary>A frase da conta que mudou por uma troca de atendimento ganha o "de → para" (o nome do tipo não é dinheiro).</summary>
    private static string NaTroca(string resumo) => DaTroca(resumo) is { } troca ? $" na troca: {troca}" : string.Empty;

    private static FraseDaHistoria Simples(string texto) => new(texto, false);

    private static FraseDaHistoria DeDinheiro(string texto) => new(texto, true);

    private static bool Tem(string resumo, string trecho) => resumo.Contains(trecho, StringComparison.OrdinalIgnoreCase);

    private static string? Quando(string resumo) => DiaEHora().Match(resumo) is { Success: true } m ? m.Value[3..] : null;

    /// <summary>"Chegou", com o que foi conferido na chegada entre parênteses ("convênio trocado", "carteirinha nova").</summary>
    private static string Chegada(string resumo)
    {
        var inicio = Tem(resumo, "pelo profissional") ? "Chegada registrada pelo profissional" : Tem(resumo, "sem horário") ? "Chegou sem horário" : "Chegou";
        return EntreParenteses().Match(resumo) is { Success: true } m ? $"{inicio} ({m.Groups[1].Value})" : inicio;
    }

    [GeneratedRegex(@"em \d{2}/\d{2}/\d{4} às \d{2}:\d{2}")]
    private static partial Regex DiaEHora();

    [GeneratedRegex(@"Remarcado de (\d{2}/\d{2}/\d{4} às \d{2}:\d{2}) para (\d{2}/\d{2}/\d{4} às \d{2}:\d{2})")]
    private static partial Regex DeParaDoRemarcar();

    [GeneratedRegex(@"(?:trocado|Troca de atendimento:) de (.+?) para (.+?)(?:; | \(convênio|\)$|$)")]
    private static partial Regex DeParaDaTroca();

    [GeneratedRegex(@"atrasar (\d+) min")]
    private static partial Regex MinutosDoAtraso();

    [GeneratedRegex(@"guia (\S+) enviado")]
    private static partial Regex NumeroDaGuia();

    [GeneratedRegex(@"\(([^()]+)\)\s*$")]
    private static partial Regex EntreParenteses();

    [GeneratedRegex(@"(R\$\s?[\d.]+,\d{2}) em ([^,]+)")]
    private static partial Regex Recebido();

    [GeneratedRegex(@"R\$\s?[\d.]+,\d{2}")]
    private static partial Regex Valores();

    [GeneratedRegex(@"de (R\$\s?[\d.]+,\d{2}) para (R\$\s?[\d.]+,\d{2})")]
    private static partial Regex DeParaDoValor();
}
