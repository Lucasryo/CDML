namespace CDML.Dominio.Recursos;

/// <summary>
/// v115: a teleconsulta (docs/decisoes/teleconsulta.md). Nasce DESLIGADA: ligar pede a decisão da direção (servidor de vídeo,
/// custo e LGPD) e a configuração do servidor. Desligada, nada aparece: nem na agenda, nem no portal, nem no atendimento.
/// </summary>
public sealed class RecursosDaTeleconsulta : IRecursosDaArea
{
    public const string Teleconsulta = "teleconsulta";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(Teleconsulta, "Teleconsulta",
            "A recepção marca o horário como teleconsulta; o paciente aceita no portal e entra na sala de vídeo a partir de alguns minutos antes; o médico abre a sala ao lado da evolução, numa nova aba. A consulta não é gravada. Pede o servidor de vídeo da clínica configurado (ou o link de outra ferramenta). Para o paciente, libere para todos.",
            "Consultório", "Recepção › Agenda (detalhe do horário) · Portal › Consultas · Consultório › Atendimento › Evolução",
            LigadoPorPadrao: false, NovoDesde: "v115"),
    ];
}
