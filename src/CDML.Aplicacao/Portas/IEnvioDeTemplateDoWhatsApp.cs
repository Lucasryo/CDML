namespace CDML.Aplicacao.Portas;

/// <summary>Um modelo aprovado qualquer (do CRM), com as variáveis nomeadas, na ordem do texto.</summary>
public sealed record TemplateDoWhatsApp(string Nome, string Idioma, string Para, IReadOnlyList<(string Nome, string Valor)> Valores, string ChaveDeIdempotencia);

/// <summary>
/// O envio de um modelo do CRM pela Cloud API oficial da Meta. <see cref="Real"/> só quando o servidor está em
/// WhatsApp__Modo=CloudApi com WhatsApp__Token e WhatsApp__NumeroId: sem isso, quem chama não manda nada (modo simulado).
/// As respostas são as mesmas três do <see cref="IEnvioDeWhatsApp"/>: sucesso, recusado e "não sei" (que nunca é repetido sozinho).
/// </summary>
public interface IEnvioDeTemplateDoWhatsApp
{
    bool Real { get; }

    /// <summary>O que falta no servidor para enviar de verdade, uma frase por item. Nunca mostra token.</summary>
    IReadOnlyList<string> Pendencias { get; }

    Task<RespostaDoWhatsApp> EnviarAsync(TemplateDoWhatsApp modelo, CancellationToken ct = default);

    /// <summary>Texto livre (resposta na conversa): a Meta só aceita dentro das 24 h desde a última mensagem do paciente.</summary>
    Task<RespostaDoWhatsApp> EnviarTextoAsync(string para, string texto, string chaveDeIdempotencia, CancellationToken ct = default);
}
