using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// Uma alergia ou um problema do paciente (lista estruturada, no lugar do texto livre do resumo). Nada se apaga: resolvido e
/// registrado por engano saem da lista ativa com quem e quando. Dado de saúde (LGPD): só o profissional de saúde lê.
/// </summary>
public sealed class ProblemaDoPaciente
{
    public const int DescricaoMaxima = 200;
    public const int MotivoMaximo = 300;

    private ProblemaDoPaciente()
    {
        Descricao = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public TipoDeProblema Tipo { get; private set; }

    public string Descricao { get; private set; }

    public GravidadeDaAlergia? Gravidade { get; private set; }

    public SituacaoDoProblema Situacao { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public string? MotivoDoEngano { get; private set; }

    public bool AlergiaAtiva => Tipo == TipoDeProblema.Alergia && Situacao == SituacaoDoProblema.Ativo;

    public static ProblemaDoPaciente Registrar(Guid pacienteId, TipoDeProblema tipo, string? descricao, GravidadeDaAlergia? gravidade, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha: alergia ou problema.", "tipo");
        }

        if (gravidade is { } g && (!Enum.IsDefined(g) || tipo != TipoDeProblema.Alergia))
        {
            throw new RegraVioladaException("A gravidade vale só para alergia.", "gravidade");
        }

        var d = RegrasDoConsultorio.Texto(descricao, DescricaoMaxima, "descricao", "A descrição")
            ?? throw new RegraVioladaException(tipo == TipoDeProblema.Alergia ? "Diga a que o paciente é alérgico (por exemplo: dipirona)." : "Descreva o problema.", "descricao");
        return new ProblemaDoPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, Tipo = tipo, Descricao = d, Gravidade = gravidade, Situacao = SituacaoDoProblema.Ativo,
            RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
    }

    public void Resolver(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ExigirAtivo();
        Situacao = SituacaoDoProblema.Resolvido;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void MarcarEngano(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ExigirAtivo();
        MotivoDoEngano = RegrasDoConsultorio.Texto(motivo, MotivoMaximo, "motivo", "O motivo")
            ?? throw new RegraVioladaException("Diga por que foi registrado por engano (por exemplo: era de outro paciente).", "motivo");
        Situacao = SituacaoDoProblema.RegistradoPorEngano;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private void ExigirAtivo()
    {
        if (Situacao != SituacaoDoProblema.Ativo)
        {
            throw new RegraVioladaException("Este item já saiu da lista ativa.", "situacao");
        }
    }
}

/// <summary>A regra do alerta de alergia na receita, num lugar só: palavra a palavra, sem acento e sem caixa.</summary>
public static class RegrasDaAlergia
{
    /// <summary>
    /// Bate quando alguma palavra significativa (4 letras ou mais) da alergia aparece como palavra no item, ou o contrário
    /// ("Dipirona 500 mg" × "dipirona"; "alergia a amoxicilina" × "Amoxicilina 500 mg"). Pede confirmação; não decide nada.
    /// </summary>
    public static bool Bate(string item, string alergia)
    {
        var palavrasDoItem = Palavras(item);
        var palavrasDaAlergia = Palavras(alergia).Where(p => !Vazias.Contains(p)).ToList();
        return palavrasDaAlergia.Count > 0 && palavrasDaAlergia.Any(palavrasDoItem.Contains);
    }

    /// <summary>As palavras de 4 letras ou mais, sem acento, em minúsculas.</summary>
    public static HashSet<string> Palavras(string? texto)
    {
        var limpo = SemAcento((texto ?? string.Empty).ToLowerInvariant());
        return limpo.Split((char[])[' ', ',', ';', '.', '/', '-', '(', ')', '+', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 4 && !p.All(char.IsAsciiDigit)).ToHashSet(StringComparer.Ordinal);
    }

    public static string SemAcento(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        {
            sb.Append(c);
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static readonly HashSet<string> Vazias = new(StringComparer.Ordinal) { "alergia", "alergico", "alergica", "intolerancia", "reacao", "medicamento" };
}

/// <summary>
/// Um papel na central de documentos: número por ano, código de conferência, o conteúdo congelado na emissão (a 2ª via sai
/// igual) e o cancelamento com motivo. Documento clínico é fato: não se apaga nem se altera.
/// </summary>
public sealed class DocumentoNaCentralDeDocumentos
{
    public const int TituloMaximo = 120;
    public const int MotivoMaximo = 300;
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private DocumentoNaCentralDeDocumentos()
    {
        Codigo = string.Empty;
        Titulo = string.Empty;
        Conteudo = string.Empty;
        ProfissionalNome = string.Empty;
        EmitidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public TipoNaCentral Tipo { get; private set; }

    /// <summary>O id do registro de origem (a prescrição, o atestado, o documento clínico…).</summary>
    public Guid OrigemId { get; private set; }

    public Guid? AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public int Ano { get; private set; }

    public int Sequencia { get; private set; }

    public string Numero => Formatar(Ano, Sequencia);

    /// <summary>XXXX-XXXX, sem letras que se confundem (O, I, 0, 1).</summary>
    public string Codigo { get; private set; }

    public string Titulo { get; private set; }

    /// <summary>O texto do papel na emissão. A 2ª via é este texto.</summary>
    public string Conteudo { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    public Guid? EmitidoPorId { get; private set; }

    public string EmitidoPorNome { get; private set; }

    public int SegundasVias { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public SituacaoNaCentral Situacao => CanceladoEm is null ? SituacaoNaCentral.Valido : SituacaoNaCentral.Cancelado;

    public static string Formatar(int ano, int sequencia) => $"{ano}/{sequencia:D4}";

    /// <summary>Um código novo de conferência (8 caracteres sorteados).</summary>
    public static string NovoCodigo()
    {
        Span<char> c = stackalloc char[8];
        for (var i = 0; i < c.Length; i++)
        {
            c[i] = Alfabeto[RandomNumberGenerator.GetInt32(Alfabeto.Length)];
        }

        return $"{new string(c[..4])}-{new string(c[4..])}";
    }

    /// <summary>O código como a pessoa digita (com ou sem traço, minúsculas, espaços): a forma guardada, ou nulo.</summary>
    public static string? CodigoLimpo(string? digitado)
    {
        var s = new string((digitado ?? string.Empty).ToUpperInvariant().Where(char.IsAsciiLetterOrDigit).ToArray());
        return s.Length == 8 ? $"{s[..4]}-{s[4..]}" : null;
    }

    public static DocumentoNaCentralDeDocumentos Registrar(TipoNaCentral tipo, Guid origemId, Guid? atendimentoId, Guid pacienteId, int ano, int sequencia,
        string codigo, string titulo, string conteudo, string profissional, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (sequencia < 1)
        {
            throw new RegraVioladaException("O número do documento começa em 1.", "numero");
        }

        var t = titulo.Trim();
        return new DocumentoNaCentralDeDocumentos
        {
            Id = Guid.NewGuid(), Tipo = tipo, OrigemId = origemId, AtendimentoId = atendimentoId, PacienteId = pacienteId, Ano = ano, Sequencia = sequencia,
            Codigo = codigo, Titulo = t.Length > TituloMaximo ? t[..TituloMaximo] : t, Conteudo = conteudo, ProfissionalNome = profissional, EmitidoEm = agora,
            EmitidoPorId = autor.Id, EmitidoPorNome = autor.Nome,
        };
    }

    public void ContarSegundaVia()
    {
        if (Situacao == SituacaoNaCentral.Cancelado)
        {
            throw new RegraVioladaException("Documento cancelado não tem 2ª via: emita um novo.", "situacao");
        }

        SegundasVias++;
    }

    public void Cancelar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao == SituacaoNaCentral.Cancelado)
        {
            throw new RegraVioladaException("Este documento já foi cancelado.", "situacao");
        }

        MotivoDoCancelamento = RegrasDoConsultorio.Texto(motivo, MotivoMaximo, "motivo", "O motivo")
            ?? throw new RegraVioladaException("Diga o motivo do cancelamento (por exemplo: dose errada, refeito).", "motivo");
        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    /// <summary>As iniciais do nome, para a conferência aberta ("Lívia Exemplo Prado" → "L. E. P.").</summary>
    public static string Iniciais(string nome) =>
        string.Join(' ', (nome ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 2).Select(p => $"{char.ToUpperInvariant(p[0])}."));
}

/// <summary>Uma leitura do prontuário (LGPD): quem, quando, de qual paciente e onde. Só se acrescenta.</summary>
public sealed class LeituraDoProntuario
{
    public const int DetalheMaximo = 120;

    private LeituraDoProntuario()
    {
        UsuarioNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid? UsuarioId { get; private set; }

    public string UsuarioNome { get; private set; }

    public OndeFoiLido Onde { get; private set; }

    /// <summary>O registro aberto (o atendimento, o documento, o anexo), quando há.</summary>
    public Guid? ReferenciaId { get; private set; }

    /// <summary>O que foi aberto, sem conteúdo clínico ("Receita 2026/0042", "Anexo: laudo").</summary>
    public string? Detalhe { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public static LeituraDoProntuario Registrar(Guid pacienteId, OndeFoiLido onde, Guid? referenciaId, string? detalhe, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var d = detalhe?.Trim();
        return new LeituraDoProntuario
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, UsuarioId = autor.Id, UsuarioNome = autor.Nome, Onde = onde, ReferenciaId = referenciaId,
            Detalhe = string.IsNullOrEmpty(d) ? null : d.Length > DetalheMaximo ? d[..DetalheMaximo] : d, Em = agora,
        };
    }
}
