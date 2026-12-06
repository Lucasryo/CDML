namespace CDML.Dominio.Consultorio.Teleconsulta;

/// <summary>Em que ponto o horário está para o paciente entrar na sala.</summary>
public enum JanelaDaTeleconsulta
{
    /// <summary>Antes dos minutos de antecedência: o botão ainda não libera.</summary>
    Cedo = 1,

    /// <summary>O paciente entra.</summary>
    Aberta = 2,

    /// <summary>Passou do fim do horário mais a tolerância: a sala não é mais entregue ao paciente.</summary>
    Encerrada = 3,
}

/// <summary>
/// v115: as regras da teleconsulta num lugar só (docs/decisoes/teleconsulta.md): a janela de entrada do paciente, o link de
/// outra ferramenta e o texto do aceite. O médico não tem janela: ele abre a sala de dentro do atendimento.
/// </summary>
public static class RegrasDaTeleconsulta
{
    /// <summary>O padrão de minutos antes do horário em que o paciente já pode entrar (Teleconsulta__MinutosAntes).</summary>
    public const int MinutosAntesPadrao = 10;

    /// <summary>O teto da antecedência configurável: mais que isso deixaria a sala aberta à toa.</summary>
    public const int MinutosAntesMaximo = 60;

    /// <summary>Depois do fim do horário, quanto tempo o paciente ainda entra (atraso do médico, queda da ligação).</summary>
    public const int MinutosDepoisDoFim = 60;

    public const string VersaoDoAceite = "v1";

    /// <summary>O texto que o paciente aceita no portal (versão <see cref="VersaoDoAceite"/>). Mudou o texto, mude a versão.</summary>
    public static readonly IReadOnlyList<string> TextoDoAceite =
    [
        "A consulta é por vídeo, pela internet, com o profissional da clínica.",
        "A consulta não é gravada: nem a imagem, nem o som.",
        "Fique num lugar reservado, com boa conexão. Se a ligação cair, entre de novo pelo mesmo botão.",
        "O profissional pode pedir que você venha à clínica se o exame por vídeo não bastar.",
    ];

    /// <summary>Os minutos de antecedência valendo: o configurado, entre 0 e <see cref="MinutosAntesMaximo"/>.</summary>
    public static int MinutosAntes(int? configurado) => Math.Clamp(configurado ?? MinutosAntesPadrao, 0, MinutosAntesMaximo);

    public static DateTime AbreAs(DateOnly data, TimeOnly inicio, int minutosAntes) => data.ToDateTime(inicio).AddMinutes(-MinutosAntes(minutosAntes));

    public static JanelaDaTeleconsulta Janela(DateOnly data, TimeOnly inicio, TimeOnly fim, DateTime agoraNaClinica, int minutosAntes)
    {
        var termino = data.ToDateTime(fim < inicio ? inicio : fim).AddMinutes(MinutosDepoisDoFim);
        return agoraNaClinica < AbreAs(data, inicio, minutosAntes) ? JanelaDaTeleconsulta.Cedo
            : agoraNaClinica > termino ? JanelaDaTeleconsulta.Encerrada
            : JanelaDaTeleconsulta.Aberta;
    }

    /// <summary>O link de outra ferramenta, limpo, se for um endereço https completo de até 500 letras; senão, nulo.</summary>
    public static string? LinkValido(string? link)
    {
        var limpo = link?.Trim();
        if (string.IsNullOrEmpty(limpo) || limpo.Length > TeleconsultaDoAgendamento.LinkMaximo) return null;
        return Uri.TryCreate(limpo, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(u.Host) && string.IsNullOrEmpty(u.UserInfo)
            ? limpo
            : null;
    }
}
