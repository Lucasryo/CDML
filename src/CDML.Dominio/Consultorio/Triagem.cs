using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// A classificação de risco da triagem, do mais grave ao mais leve. Escala própria da clínica, de quatro níveis; não é um
/// protocolo de terceiros.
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
/// A triagem do paciente que chegou, feita pela enfermagem antes do consultório: sinais vitais, dor, glicemia, a queixa e a
/// classificação de risco. Uma por agendamento. Pode ser refeita enquanto o profissional não começou o atendimento; depois,
/// fica como está (é prontuário). Assina quem fez login, com o registro no conselho (COREN) guardado no momento.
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

    /// <summary>A triagem nova do agendamento. O paciente precisa ter chegado hoje e não estar em atendimento.</summary>
    public static TriagemDoAtendimento Registrar(Agendamento agendamento, TriagemInformada t, string registroNoConselho, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ConferirAgendamento(agendamento, hoje);
        var nova = new TriagemDoAtendimento
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, PacienteId = agendamento.PacienteId, ProfissionalId = agendamento.ProfissionalId,
        };
        nova.Aplicar(t, registroNoConselho, autor, agora);
        return nova;
    }

    /// <summary>Refaz a triagem (sinais medidos de novo, por exemplo). Só antes de o profissional começar o atendimento.</summary>
    public void Refazer(Agendamento agendamento, TriagemInformada t, string registroNoConselho, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        if (agendamento.Id != AgendamentoId)
        {
            throw new RegraVioladaException("Esta triagem é de outro agendamento.", "agendamento");
        }

        ConferirAgendamento(agendamento, hoje);
        Aplicar(t, registroNoConselho, autor, agora);
    }

    private void Aplicar(TriagemInformada t, string registroNoConselho, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(t);
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(registroNoConselho))
        {
            throw new RegraVioladaException("O seu cadastro de profissional está sem o registro no conselho (COREN): peça à gerência para completar.", "conselho");
        }

        RegrasDaTriagem.ConferirSinaisDaTriagem(t);
        var queixa = RegrasDoConsultorio.Texto(t.Queixa, QueixaMaxima, "queixa", "A queixa")
            ?? throw new RegraVioladaException(RegrasDaTriagem.FraseDaQueixa, "queixa");
        if (!Enum.IsDefined(t.Classificacao))
        {
            throw new RegraVioladaException("Escolha a classificação de risco.", "classificacao");
        }

        var sugerida = RegrasDaTriagem.Sugerir(t);
        var justificativa = RegrasDoConsultorio.Texto(t.JustificativaAbaixoDoSugerido, JustificativaMaxima, "justificativa", "A justificativa");
        if (t.Classificacao > sugerida && justificativa is null)
        {
            throw new RegraVioladaException(
                $"Os sinais pedem pelo menos \"{RegrasDaTriagem.Rotulo(sugerida)}\". Para classificar como \"{RegrasDaTriagem.Rotulo(t.Classificacao)}\", diga por quê.", "justificativa");
        }

        Queixa = queixa;
        PressaoSistolica = t.PressaoSistolica;
        PressaoDiastolica = t.PressaoDiastolica;
        FrequenciaCardiaca = t.FrequenciaCardiaca;
        FrequenciaRespiratoria = t.FrequenciaRespiratoria;
        Temperatura = t.Temperatura;
        Saturacao = t.Saturacao;
        Peso = t.Peso;
        Altura = t.Altura;
        Glicemia = t.Glicemia;
        Dor = t.Dor;
        Classificacao = t.Classificacao;
        Sugerida = sugerida;
        JustificativaAbaixoDoSugerido = t.Classificacao > sugerida ? justificativa : null;
        Observacao = RegrasDoConsultorio.Texto(t.Observacao, ObservacaoMaxima, "observacao", "A observação");
        RegistradaEm = agora;
        RegistradaPorId = autor.Id;
        RegistradaPorNome = autor.Nome;
        RegistroNoConselho = registroNoConselho.Trim();
        Registros++;
    }

    private static void ConferirAgendamento(Agendamento a, DateOnly hoje)
    {
        if (a.Data != hoje)
        {
            throw new RegraVioladaException("Só se tria quem está na fila de hoje.", "situacao");
        }

        if (a.Situacao != SituacaoDoAgendamento.Chegou)
        {
            throw new RegraVioladaException(a.Aberto
                ? "O paciente ainda não chegou: a recepção registra a chegada primeiro."
                : "O atendimento já começou (ou terminou): a triagem não muda mais. Anote na evolução.", "situacao");
        }
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>O que a enfermagem informa na triagem. Sinais todos opcionais; a queixa e a classificação, não.</summary>
public sealed record TriagemInformada(
    string? Queixa,
    ClassificacaoDeRisco Classificacao,
    int? PressaoSistolica = null,
    int? PressaoDiastolica = null,
    int? FrequenciaCardiaca = null,
    int? FrequenciaRespiratoria = null,
    decimal? Temperatura = null,
    int? Saturacao = null,
    decimal? Peso = null,
    int? Altura = null,
    int? Glicemia = null,
    int? Dor = null,
    string? JustificativaAbaixoDoSugerido = null,
    string? Observacao = null);

/// <summary>As regras da triagem num lugar só: a classificação mínima que os sinais pedem e as faixas dos campos extras.</summary>
public static class RegrasDaTriagem
{
    /// <summary>
    /// A classificação mínima pelos sinais medidos (o que não foi medido não pesa). É piso, não diagnóstico: a enfermagem pode
    /// classificar mais grave sempre; mais leve, só com justificativa.
    /// </summary>
    public static ClassificacaoDeRisco Sugerir(TriagemInformada t)
    {
        ArgumentNullException.ThrowIfNull(t);
        if (t.Saturacao < 90 || t.PressaoSistolica < 90 || t.PressaoSistolica >= 200 || t.FrequenciaCardiaca >= 150 || t.FrequenciaCardiaca < 40
            || t.FrequenciaRespiratoria >= 30 || t.Glicemia < 60 || t.Glicemia >= 400)
        {
            return ClassificacaoDeRisco.Emergencia;
        }

        if (t.Saturacao < 94 || t.PressaoSistolica >= 180 || t.PressaoDiastolica >= 110 || t.Temperatura >= 39.0m || t.FrequenciaCardiaca >= 120
            || t.FrequenciaRespiratoria >= 24 || t.Dor >= 8 || t.Glicemia >= 300)
        {
            return ClassificacaoDeRisco.Urgente;
        }

        return t.Temperatura >= 37.8m || t.Dor >= 5 || t.PressaoSistolica >= 160 || t.PressaoDiastolica >= 100
            ? ClassificacaoDeRisco.PoucoUrgente
            : ClassificacaoDeRisco.NaoUrgente;
    }

    /// <summary>
    /// Todas as faixas da triagem (os sinais do consultório e os extras) numa recusa só, com cada campo errado marcado: a
    /// enfermagem corrige tudo de uma vez, não um campo por clique (B16 da v13). O sistema real e a prévia usam esta mesma regra.
    /// </summary>
    public const string FraseDaQueixa = "Diga a queixa principal, nas palavras do paciente (por exemplo: dor de garganta há 2 dias).";

    public static void ConferirSinaisDaTriagem(TriagemInformada t)
    {
        ArgumentNullException.ThrowIfNull(t);
        // A queixa vazia entra na MESMA lista (QA do Design, 20/11): queixa vazia + SpO2 150 marcava só a queixa.
        var erros = (string.IsNullOrWhiteSpace(t.Queixa) ? [new ErroDeCampo("queixa", FraseDaQueixa)] : new List<ErroDeCampo>())
            .Concat(RegrasDoConsultorio.ErrosDosSinais(new SinaisInformados(t.PressaoSistolica, t.PressaoDiastolica, t.FrequenciaCardiaca, t.Temperatura, t.Saturacao, t.Peso, t.Altura)))
            .Concat(ErrosDosExtras(t.FrequenciaRespiratoria, t.Glicemia, t.Dor)).ToList();
        if (erros.Count > 0)
        {
            throw new RegrasVioladasException(erros);
        }
    }

    public static void ConferirExtras(int? frequenciaRespiratoria, int? glicemia, int? dor)
    {
        var erros = ErrosDosExtras(frequenciaRespiratoria, glicemia, dor);
        if (erros.Count > 0)
        {
            throw new RegrasVioladasException(erros);
        }
    }

    public static IReadOnlyList<ErroDeCampo> ErrosDosExtras(int? frequenciaRespiratoria, int? glicemia, int? dor)
    {
        var erros = new List<ErroDeCampo>();
        if (frequenciaRespiratoria is < 5 or > 80) erros.Add(new ErroDeCampo("frequenciaRespiratoria", "A frequência respiratória fica entre 5 e 80: confira o número."));
        if (glicemia is < 10 or > 1000) erros.Add(new ErroDeCampo("glicemia", "A glicemia fica entre 10 e 1000 mg/dL: confira o número."));
        if (dor is < 0 or > 10) erros.Add(new ErroDeCampo("dor", "A dor vai de 0 (sem dor) a 10."));
        return erros;
    }

    /// <summary>"COREN-SP 123456" a partir do cadastro do profissional; vazio quando falta o número.</summary>
    public static string Registro(string? conselho, string? numero, string? uf) =>
        string.IsNullOrWhiteSpace(numero) ? string.Empty : $"{(string.IsNullOrWhiteSpace(conselho) ? "Conselho" : conselho.Trim())}{(string.IsNullOrWhiteSpace(uf) ? string.Empty : "-" + uf.Trim())} {numero.Trim()}";

    public static string Rotulo(ClassificacaoDeRisco c) => c switch
    {
        ClassificacaoDeRisco.Emergencia => "Emergência",
        ClassificacaoDeRisco.Urgente => "Urgente",
        ClassificacaoDeRisco.PoucoUrgente => "Pouco urgente",
        _ => "Não urgente",
    };
}
