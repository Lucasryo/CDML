using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// O aceite do termo de tratamento de dados (LGPD) do paciente, registrado pela recepção. FINALIDADE (LGPD): provar que o
/// paciente foi informado de como a clínica trata os dados dele e quando aceitou; serve só a isso. Não é o consentimento de
/// comunicação (WhatsApp, e-mail), que mora na contraparte. Nada se apaga: revogar guarda quem e quando; um aceite novo é
/// outra linha. O termo vigente é o último aceite não revogado.
/// </summary>
public sealed class TermoDeDadosDoPaciente
{
    /// <summary>A versão do texto do termo que a recepção imprime hoje. Mudou o texto, muda a versão.</summary>
    public const string VersaoAtualDoTexto = "2026-11";

    private TermoDeDadosDoPaciente()
    {
        VersaoDoTexto = VersaoAtualDoTexto;
        AceitoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public string VersaoDoTexto { get; private set; }

    public DateTimeOffset AceitoEm { get; private set; }

    public Guid? AceitoPorId { get; private set; }

    public string AceitoPorNome { get; private set; }

    public DateTimeOffset? RevogadoEm { get; private set; }

    public Guid? RevogadoPorId { get; private set; }

    public string? RevogadoPorNome { get; private set; }

    public bool Vigente => RevogadoEm is null;

    public static TermoDeDadosDoPaciente Aceitar(Guid pacienteId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (pacienteId == Guid.Empty) throw new RegraVioladaException("Escolha o paciente.", "paciente");
        return new TermoDeDadosDoPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, VersaoDoTexto = VersaoAtualDoTexto, AceitoEm = agora, AceitoPorId = autor.Id, AceitoPorNome = autor.Nome,
        };
    }

    public void Revogar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Vigente) throw new RegraVioladaException("Este aceite já foi revogado. Recarregue a ficha.", "termo");
        RevogadoEm = agora;
        RevogadoPorId = autor.Id;
        RevogadoPorNome = autor.Nome;
    }
}

/// <summary>O que a recepção digitaliza do paciente. Administrativo: nunca exame, laudo nem evolução (isso é prontuário).</summary>
public enum TipoDeDocumentoAdministrativo
{
    Identidade = 1,
    PedidoExterno = 2,
    Carteirinha = 3,
    ComprovanteDeEndereco = 4,
    Outro = 9,
}

/// <summary>
/// Um documento do paciente digitalizado pela recepção (RG, pedido médico de fora, carteirinha), como anexo ADMINISTRATIVO,
/// separado do prontuário: quem vê é a recepção e a gerência, nunca pelo consultório. FINALIDADE (LGPD): conferir identidade,
/// carteirinha e o pedido que o paciente trouxe, sem pedir de novo a cada visita. O arquivo fica na porta de arquivos (nunca
/// apaga); retirar da ficha só esconde, com quem e quando.
/// </summary>
public sealed class DocumentoAdministrativoDoPaciente
{
    /// <summary>10 MB: uma foto de celular ou um PDF digitalizado cabem; mais que isso costuma ser vídeo ou arquivo errado.</summary>
    public const long TamanhoMaximo = 10 * 1024 * 1024;

    public const int DescricaoMaxima = 120;

    public const int NomeMaximo = 200;

    /// <summary>Os tipos aceitos, pela extensão e pelo tipo de conteúdo: PDF e imagem (JPG, PNG).</summary>
    public static readonly IReadOnlyDictionary<string, string> TiposAceitos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png",
    };

    private DocumentoAdministrativoDoPaciente()
    {
        ChaveDoArquivo = NomeOriginal = TipoDeConteudo = Sha256 = EnviadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public TipoDeDocumentoAdministrativo Tipo { get; private set; }

    public string? Descricao { get; private set; }

    public string ChaveDoArquivo { get; private set; }

    public string NomeOriginal { get; private set; }

    public string TipoDeConteudo { get; private set; }

    public long Tamanho { get; private set; }

    public string Sha256 { get; private set; }

    public DateTimeOffset EnviadoEm { get; private set; }

    public Guid? EnviadoPorId { get; private set; }

    public string EnviadoPorNome { get; private set; }

    public DateTimeOffset? RetiradoEm { get; private set; }

    public string? RetiradoPorNome { get; private set; }

    public bool NaFicha => RetiradoEm is null;

    /// <summary>A frase da recusa (vazia: aceito). A tela confere antes de enviar; o motor confere de novo.</summary>
    public static string? Recusa(string nomeOriginal, long tamanho)
    {
        if (tamanho <= 0) return "O arquivo está vazio. Digitalize de novo e anexe.";
        if (tamanho > TamanhoMaximo) return "O arquivo passa de 10 MB. Digitalize em resolução menor ou salve como PDF e anexe de novo.";
        var ext = Path.GetExtension(nomeOriginal ?? string.Empty);
        return TiposAceitos.ContainsKey(ext) ? null : "Formato não aceito. Anexe PDF, JPG ou PNG.";
    }

    public static DocumentoAdministrativoDoPaciente Anexar(Guid pacienteId, TipoDeDocumentoAdministrativo tipo, string? descricao, string chaveDoArquivo, string nomeOriginal,
        string tipoDeConteudo, long tamanho, string sha256, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (pacienteId == Guid.Empty) throw new RegraVioladaException("Escolha o paciente.", "paciente");
        if (!Enum.IsDefined(tipo)) throw new RegraVioladaException("Escolha o tipo do documento.", "tipo");
        if (Recusa(nomeOriginal, tamanho) is { } recusa) throw new RegraVioladaException(recusa, "arquivo");
        var d = descricao?.Trim();
        if (tipo == TipoDeDocumentoAdministrativo.Outro && string.IsNullOrEmpty(d)) throw new RegraVioladaException("Diga que documento é (ex.: declaração da escola).", "descricao");
        if (d is { Length: > DescricaoMaxima }) throw new RegraVioladaException($"A descrição passa de {DescricaoMaxima} letras.", "descricao");
        return new DocumentoAdministrativoDoPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, Tipo = tipo, Descricao = string.IsNullOrEmpty(d) ? null : d, ChaveDoArquivo = chaveDoArquivo,
            NomeOriginal = nomeOriginal.Length > NomeMaximo ? nomeOriginal[..NomeMaximo] : nomeOriginal, TipoDeConteudo = tipoDeConteudo, Tamanho = tamanho, Sha256 = sha256,
            EnviadoEm = agora, EnviadoPorId = autor.Id, EnviadoPorNome = autor.Nome,
        };
    }

    public void RetirarDaFicha(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!NaFicha) throw new RegraVioladaException("Este documento já saiu da ficha. Recarregue a ficha.", "documento");
        RetiradoEm = agora;
        RetiradoPorNome = autor.Nome;
    }

    public static string Rotulo(TipoDeDocumentoAdministrativo tipo) => tipo switch
    {
        TipoDeDocumentoAdministrativo.Identidade => "Identidade (RG ou CNH)",
        TipoDeDocumentoAdministrativo.PedidoExterno => "Pedido médico de fora",
        TipoDeDocumentoAdministrativo.Carteirinha => "Carteirinha do convênio",
        TipoDeDocumentoAdministrativo.ComprovanteDeEndereco => "Comprovante de endereço",
        _ => "Outro",
    };
}
