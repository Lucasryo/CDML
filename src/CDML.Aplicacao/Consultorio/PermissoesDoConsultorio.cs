using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Consultorio;

/// <summary>
/// As permissões do consultório. LGPD: ler e escrever o prontuário pede a permissão E um usuário ligado a um profissional na
/// agenda (Recepção › Agenda › ligar usuário). Assim o Gerente, que recebe sozinho toda permissão de operação, não lê
/// evolução nem prescrição: ele não é profissional de saúde. A recepção vê só que houve atendimento.
/// </summary>
public static class PermissoesDoConsultorio
{
    /// <summary>Atender: chamar, abrir o atendimento, escrever a evolução, prescrever, atestar, pedir exame e finalizar.</summary>
    [Permissao("Consultório", "atender", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Chamar os próprios pacientes, escrever a evolução, prescrever, emitir atestado e declaração, pedir exame e finalizar o atendimento. Só vale para o usuário ligado a um profissional.")]
    public const string Atender = "Consultorio.Atender";

    /// <summary>Ler o prontuário (evolução, prescrição, atestados, pedidos de exame, anexos e o resumo clínico).</summary>
    [Permissao("Consultório", "ler o prontuário", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Ler a evolução, as prescrições, os atestados, os pedidos de exame, os anexos e o resumo clínico do paciente. Só vale para o usuário ligado a um profissional.")]
    public const string VerProntuario = "Consultorio.VerProntuario";

    /// <summary>
    /// Anexar arquivo à ficha do paciente (o exame que o paciente trouxe, por exemplo). Anexar não dá leitura. Nasce só com o
    /// Profissional (o perfil Recepção nasce só com permissões da recepção); o gestor pode dar à recepção, que então anexa sem abrir.
    /// </summary>
    [Permissao("Ficha do paciente", "anexar arquivo", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Enviar um arquivo para a ficha do paciente (resultado de exame, laudo, documento). Quem só anexa não abre os arquivos: abrir é do prontuário.")]
    public const string Anexar = "Consultorio.Anexar";

    /// <summary>LGPD: ler o registro de quem leu o prontuário (quem, quando, o quê). Da gestão; não dá leitura do prontuário.</summary>
    [Permissao("Consultório", "ver quem leu o prontuário", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Ver o registro de quem abriu o prontuário dos pacientes (atendimento, histórico, documento, anexo), com usuário e hora. Não mostra o conteúdo clínico.")]
    public const string VerLeiturasDoProntuario = "Consultorio.VerLeiturasDoProntuario";
}
