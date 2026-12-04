using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>O que o documento importado era no sistema de origem.</summary>
public enum TipoDeDocumentoImportado
{
    Receita = 1,
    Documento = 2,
    PedidoDeExame = 3,
}

/// <summary>
/// Um documento clínico que veio de outro sistema (importação da Amplimed, dono, 23/11/2026): a receita, o documento (atestado,
/// declaração, modelo) ou o pedido de exame com os resultados, como texto limpo, para ler e imprimir. SÓ LEITURA: não vira receita
/// nova, não entra na Central de documentos, não conta no controle de emitidos e não se reassina. Dado de saúde: só quem lê o
/// prontuário lê. Nunca se apaga.
/// </summary>
public sealed class DocumentoImportado
{
    public const int TituloMaximo = 200;
    public const int SistemaMaximo = 40;
    public const int AutorMaximo = 200;

    private DocumentoImportado()
    {
        Titulo = string.Empty;
        Texto = string.Empty;
        Sistema = string.Empty;
        AutorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>O atendimento (também importado) a que o documento pertencia, quando se achou.</summary>
    public Guid? AtendimentoId { get; private set; }

    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public TipoDeDocumentoImportado Tipo { get; private set; }

    /// <summary>Quando foi feito lá.</summary>
    public DateTimeOffset Em { get; private set; }

    public string Titulo { get; private set; }

    /// <summary>O conteúdo, em texto puro (o HTML de lá já chega limpo: sem marcação).</summary>
    public string Texto { get; private set; }

    /// <summary>O sistema de origem, como vai no selo ("Amplimed").</summary>
    public string Sistema { get; private set; }

    /// <summary>Quem fez lá (o profissional), como vai na folha.</summary>
    public string AutorNome { get; private set; }

    public DateTimeOffset ImportadoEm { get; private set; }

    public static DocumentoImportado Registrar(Guid pacienteId, Guid? atendimentoId, Guid? profissionalId, TipoDeDocumentoImportado tipo, DateTimeOffset em,
        string? titulo, string? texto, string? autorNome, string sistema, DateTimeOffset agora)
    {
        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("O documento importado precisa do paciente.", "paciente");
        }

        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Tipo de documento importado desconhecido.", "tipo");
        }

        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            throw new RegraVioladaException("O documento veio vazio.", "texto");
        }

        var s = sistema?.Trim();
        if (string.IsNullOrEmpty(s) || s.Length > SistemaMaximo)
        {
            throw new RegraVioladaException("Diga de que sistema o documento veio.", "sistema");
        }

        return new DocumentoImportado
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, AtendimentoId = atendimentoId, ProfissionalId = profissionalId, Tipo = tipo, Em = em,
            Titulo = Cortar(string.IsNullOrWhiteSpace(titulo) ? Rotulo(tipo) : titulo.Trim(), TituloMaximo), Texto = t, Sistema = s,
            AutorNome = Cortar(string.IsNullOrWhiteSpace(autorNome) ? "Profissional" : autorNome.Trim(), AutorMaximo), ImportadoEm = agora,
        };
    }

    public static string Rotulo(TipoDeDocumentoImportado tipo) => tipo switch
    {
        TipoDeDocumentoImportado.Receita => "Receita",
        TipoDeDocumentoImportado.PedidoDeExame => "Pedido de exame",
        _ => "Documento",
    };

    /// <summary>O selo que a tela e a folha mostram ("Importado da Amplimed").</summary>
    public static string Selo(string sistema) => $"Importado da {sistema}";

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private static string Cortar(string s, int max) => s.Length > max ? s[..max] : s;
}
