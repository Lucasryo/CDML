namespace CDML.Dominio.Consultorio;

/// <summary>
/// A classificação de risco da antiga triagem. A triagem saiu do sistema (dono, 22/11/2026,
/// docs/decisoes/remocao-triagem-e-exames-em-parceria.md): o enum fica só porque a tabela antiga guarda o número.
/// </summary>
public enum ClassificacaoDeRisco
{
    /// <summary>Não espera: a enfermagem chama o profissional na hora.</summary>
    Emergencia = 1,
    Urgente = 2,
    PoucoUrgente = 3,
    NaoUrgente = 4,
}

/// <summary>
/// A linha da antiga triagem (tabela TriagensDosAtendimentos). A triagem saiu do sistema (dono, 22/11/2026): nenhum código lê
/// nem grava esta tabela. A classe e o mapeamento ficam só para o EF não gerar migração que a apague (as migrações só
/// acrescentam, e a produção pode ter linhas antigas). Ver docs/decisoes/remocao-triagem-e-exames-em-parceria.md.
/// </summary>
public sealed class TriagemDoAtendimento
{
    public const int QueixaMaxima = 500;
    public const int ObservacaoMaxima = 1000;
    public const int JustificativaMaxima = 300;

    private TriagemDoAtendimento()
    {
        Queixa = string.Empty;
        RegistradaPorNome = string.Empty;
        RegistroNoConselho = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>v118 (A1): a recepção corrige o paciente do horário (o registro acompanha o atendimento); e a mescla de cadastros.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    public string Queixa { get; private set; }

    public int? PressaoSistolica { get; private set; }

    public int? PressaoDiastolica { get; private set; }

    public int? FrequenciaCardiaca { get; private set; }

    public int? FrequenciaRespiratoria { get; private set; }

    public decimal? Temperatura { get; private set; }

    public int? Saturacao { get; private set; }

    public decimal? Peso { get; private set; }

    public int? Altura { get; private set; }

    /// <summary>mg/dL.</summary>
    public int? Glicemia { get; private set; }

    /// <summary>Escala de 0 (sem dor) a 10.</summary>
    public int? Dor { get; private set; }

    public ClassificacaoDeRisco Classificacao { get; private set; }

    /// <summary>A que os sinais pediam (a regra). Quando a enfermagem escolhe mais leve, a justificativa é obrigatória.</summary>
    public ClassificacaoDeRisco Sugerida { get; private set; }

    public string? JustificativaAbaixoDoSugerido { get; private set; }

    public string? Observacao { get; private set; }

    public DateTimeOffset RegistradaEm { get; private set; }

    public Guid? RegistradaPorId { get; private set; }

    public string RegistradaPorNome { get; private set; }

    /// <summary>"COREN-SP 123456", como estava no cadastro no momento da triagem.</summary>
    public string RegistroNoConselho { get; private set; }

    /// <summary>Quantas vezes foi registrada (1 = a primeira; 2 = refeita uma vez).</summary>
    public int Registros { get; private set; }
}
