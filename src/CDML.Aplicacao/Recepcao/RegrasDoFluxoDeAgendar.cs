using System.Globalization;
using CDML.Aplicacao.Recepcao.WhatsApp;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O fluxo guiado "Paciente novo + agendar" (catálogo de fluxos, onda 1, aprovado pelo dono em 26/11/2026): o texto do "quando"
/// e a mensagem de confirmação que o fim do fluxo oferece mandar pelo WhatsApp. Os atos (cadastrar, procurar o horário, marcar e
/// receber) são os serviços de sempre; aqui só o que o fluxo escreve.
/// </summary>
public static class RegrasDoFluxoDeAgendar
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"hoje, 26/11, às 14:00", "amanhã, 27/11, às 08:20" ou "sex, 28/11, às 08:40".</summary>
    public static string Quando(DateOnly data, TimeOnly hora, DateOnly hoje)
    {
        var dia = data == hoje ? "hoje" : data == hoje.AddDays(1) ? "amanhã" : data.ToString("ddd", PtBr).TrimEnd('.');
        return $"{dia}, {data.ToString("dd/MM", PtBr)}, às {hora.ToString("HH:mm", PtBr)}";
    }

    /// <summary>
    /// A confirmação do horário pelo modelo aprovado do WhatsApp (ModelosDoWhatsApp.Confirmacao), já preenchida: o primeiro nome, a
    /// clínica, o profissional, a data e a hora. O fluxo mostra o texto; quem envia é o WhatsApp da clínica, quando ligado.
    /// </summary>
    public static string MensagemDeConfirmacao(string paciente, string? clinica, string profissional, DateOnly data, TimeOnly hora)
    {
        ArgumentNullException.ThrowIfNull(paciente);
        var primeiro = paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? paciente;
        return ModelosDoWhatsApp.Confirmacao.Corpo
            .Replace("{{primeiro_nome}}", primeiro, StringComparison.Ordinal)
            .Replace("{{clinica}}", string.IsNullOrWhiteSpace(clinica) ? "clínica" : clinica, StringComparison.Ordinal)
            .Replace("{{profissional}}", profissional, StringComparison.Ordinal)
            .Replace("{{data}}", data.ToString("dd/MM/yyyy", PtBr), StringComparison.Ordinal)
            .Replace("{{hora}}", hora.ToString("HH:mm", PtBr), StringComparison.Ordinal);
    }
}
