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

    /// <summary>
    /// v117 (Qualidade, Q13): a clínica tem tipos para agendar, mas nenhum de consulta ativo (a tabela antiga deixava só o preço
    /// "Consulta (qualquer)"): o Agendar oferecia só "Retorno" sem dizer por quê. Lista vazia já tem o próprio aviso.
    /// </summary>
    public static bool SemConsulta(IReadOnlyList<TipoDeAtendimentoNaTela> tipos) =>
        tipos is { Count: > 0 } && !tipos.Any(t => t.Ativo && t.Natureza == CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta);

    public const string AvisoSemConsulta = "Não há tipo Consulta para agendar. Peça à gerência para criar em Configuração › Serviços e preços.";

    /// <summary>
    /// O tipo que o Agendar escolhe sozinho para o profissional (CI v91): v95 (dono, 29/11: "Retirar todo vínculo de especialidade"), o
    /// tipo que ele mais marcou (<see cref="ProfissionalNaAgenda.TipoMaisUsado"/>), se ainda ativo; sem histórico, a consulta, quando a
    /// clínica tem UMA só; com várias, nenhum (a recepção escolhe; nunca um palpite). A grade do dia e da semana e o calendário calculam
    /// o livre com a duração DESTE tipo, para que livre na tela seja horário que o Agendar aceita.
    /// </summary>
    public static TipoDeAtendimentoNaTela? TipoPadrao(Guid? maisUsado, IEnumerable<TipoDeAtendimentoNaTela> tipos)
    {
        ArgumentNullException.ThrowIfNull(tipos);
        var ativos = tipos.Where(t => t.Ativo).ToList();
        if (maisUsado is { } id && ativos.FirstOrDefault(t => t.TipoId == id) is { } usado) return usado;
        var consultas = ativos.Where(t => t.Natureza == CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta).Take(2).ToList();
        return consultas.Count == 1 ? consultas[0] : null;
    }

    /// <summary>"hoje, 26/11, às 14:00", "amanhã, 27/11, às 08:20" ou "sex, 28/11, às 08:40".</summary>
    public static string Quando(DateOnly data, TimeOnly hora, DateOnly hoje)
    {
        var dia = data == hoje ? "hoje" : data == hoje.AddDays(1) ? "amanhã" : data.ToString("ddd", PtBr).TrimEnd('.');
        return $"{dia}, {data.ToString("dd/MM", PtBr)}, às {hora.ToString("HH:mm", PtBr)}";
    }

    /// <summary>
    /// A confirmação do horário pelo modelo aprovado do WhatsApp (ModelosDoWhatsApp.Confirmacao), já preenchida: o primeiro nome, a
    /// clínica, o profissional, a data e a hora. O fluxo mostra o texto; quem envia é o WhatsApp da clínica, quando ligado.
    /// v122 (B7, teste de uso): a recepção copia e cola no WhatsApp comum, que não tem botão; aqui o paciente responde a mensagem.
    /// O texto com botão fica só no modelo da API oficial.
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
            .Replace("{{hora}}", hora.ToString("HH:mm", PtBr), StringComparison.Ordinal)
            .Replace("toque no botão e a recepção", "responda esta mensagem e a recepção", StringComparison.Ordinal);
    }
}
