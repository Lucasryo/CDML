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

    /// <summary>A versão do texto que vale hoje: é a que o paciente aceita e a única que deixa entrar.</summary>
    public const string VersaoDoAceite = "v1";

    /// <summary>
    /// Cada texto do aceite pela versão (v115, revisão: o texto estava solto da versão). Mudar o texto é acrescentar uma versão nova
    /// aqui e trocar <see cref="VersaoDoAceite"/>; a antiga fica, para se saber o que o paciente aceitou. O aceite de versão antiga
    /// não deixa entrar: o paciente aceita o texto novo. Um teste fixa o texto de cada versão.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> TextosDoAceite = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        ["v1"] =
        [
            "A consulta é por vídeo, pela internet, com o profissional da clínica.",
            "A consulta não é gravada: nem a imagem, nem o som.",
            "Fique num lugar reservado, com boa conexão. Se a ligação cair, entre de novo pelo mesmo botão.",
            "O profissional pode pedir que você venha à clínica se o exame por vídeo não bastar.",
        ],
    };

    /// <summary>O texto que o paciente aceita no portal: o da versão que vale (<see cref="VersaoDoAceite"/>).</summary>
    public static IReadOnlyList<string> TextoDoAceite => TextosDoAceite[VersaoDoAceite];

    /// <summary>
    /// Por quantos minutos o link do PACIENTE vale depois de gerado (v115, revisão: valia até o fim do horário mais 60 minutos, e o
    /// link encaminhado abria a sala por todo esse tempo). Cada clique em "Entrar" gera outro; o do médico segue até o fim + tolerância.
    /// </summary>
    public const int MinutosDoLinkDoPaciente = 15;

    /// <summary>
    /// O fim do horário com a tolerância, que pode cair no dia seguinte (23:00 às 23:30 vale até 00:30). Se o fim vier antes do início
    /// (horário que vira o dia), o fim é do dia seguinte.
    /// </summary>
    public static DateTime Termino(DateOnly data, TimeOnly inicio, TimeOnly fim) =>
        (fim < inicio ? data.AddDays(1) : data).ToDateTime(fim).AddMinutes(MinutosDepoisDoFim);

    /// <summary>Quanto antes do horário o médico abre a sala (v115, revisão: abria a qualquer hora, dias antes ou depois do horário).</summary>
    public const int MinutosAntesDoMedico = 30;

    /// <summary>
    /// Por que o médico ainda não abre (ou não abre mais) a sala: de <see cref="MinutosAntesDoMedico"/> antes do início até o fim com a
    /// tolerância. Fora disso o token nasceria vencido (depois) ou valeria dias (antes). Nulo: abre.
    /// </summary>
    public static string? PorQueOMedicoNaoAbre(DateOnly data, TimeOnly inicio, TimeOnly fim, DateTime agoraNaClinica)
    {
        var abreAs = AbreAs(data, inicio, MinutosAntesDoMedico).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var dia = data.ToString("dd/MM", System.Globalization.CultureInfo.InvariantCulture);
        return Janela(data, inicio, fim, agoraNaClinica, MinutosAntesDoMedico) switch
        {
            JanelaDaTeleconsulta.Cedo when DateOnly.FromDateTime(agoraNaClinica) == data => $"A sala abre às {abreAs}, {MinutosAntesDoMedico} minutos antes do horário.",
            JanelaDaTeleconsulta.Cedo => $"A sala abre no dia da consulta ({dia}), às {abreAs}.",
            JanelaDaTeleconsulta.Encerrada => "O horário desta teleconsulta já passou: a sala não abre mais.",
            _ => null,
        };
    }

    /// <summary>Os minutos de antecedência valendo: o configurado, entre 0 e <see cref="MinutosAntesMaximo"/>.</summary>
    public static int MinutosAntes(int? configurado) => Math.Clamp(configurado ?? MinutosAntesPadrao, 0, MinutosAntesMaximo);

    public static DateTime AbreAs(DateOnly data, TimeOnly inicio, int minutosAntes) => data.ToDateTime(inicio).AddMinutes(-MinutosAntes(minutosAntes));

    public static JanelaDaTeleconsulta Janela(DateOnly data, TimeOnly inicio, TimeOnly fim, DateTime agoraNaClinica, int minutosAntes)
    {
        var termino = Termino(data, inicio, fim);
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
