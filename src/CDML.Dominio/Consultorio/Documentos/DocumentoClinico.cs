using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>Os documentos do médico que saem do atendimento além da receita, do atestado e do pedido de exame.</summary>
public enum TipoDeDocumentoClinico
{
    /// <summary>Laudo ou relatório médico: texto livre do profissional, com CID só com a autorização do paciente.</summary>
    Laudo = 1,

    /// <summary>Encaminhamento a especialista: a especialidade de destino e o motivo.</summary>
    Encaminhamento = 2,

    /// <summary>Termo de consentimento: nasce de um modelo do profissional e sai com as linhas de assinatura.</summary>
    TermoDeConsentimento = 3,

    /// <summary>Receita de controle especial: duas vias, com a identificação do comprador e do fornecedor em branco.</summary>
    ReceitaDeControleEspecial = 4,
}

/// <summary>
/// Um documento emitido no atendimento (laudo, encaminhamento, termo de consentimento ou receita de controle especial). Não se
/// apaga nem se altera: documento errado se refaz com outro. O conteúdo é do prontuário (LGPD); a trilha só diz que foi emitido.
/// </summary>
public sealed class DocumentoClinico
{
    public const int TituloMaximo = 120;
    public const int TextoMaximo = 6000;
    public const int EspecialidadeMaxima = 80;

    private DocumentoClinico()
    {
        Codigo = string.Empty;
        Titulo = string.Empty;
        Itens = [];
        ProfissionalNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>Nulo: emitido sem atendimento (Documentos › Novo documento).</summary>
    public Guid? AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public TipoDeDocumentoClinico Tipo { get; private set; }

    /// <summary>LD-2026-1A2B3C4D (laudo), EN- (encaminhamento), TC- (termo), RC- (controle especial).</summary>
    public string Codigo { get; private set; }

    public string Titulo { get; private set; }

    public string? Texto { get; private set; }

    /// <summary>Só no encaminhamento: a especialidade para onde o paciente vai.</summary>
    public string? Especialidade { get; private set; }

    public string? Cid { get; private set; }

    /// <summary>Só na receita de controle especial: os medicamentos, um por linha.</summary>
    public List<string> Itens { get; private set; }

    /// <summary>O modelo de onde o texto nasceu (o termo de consentimento), quando há.</summary>
    public Guid? ModeloId { get; private set; }

    public string ProfissionalNome { get; private set; }

    public DateOnly Data { get; private set; }

    public DateTimeOffset EmitidoEm { get; private set; }

    /// <summary>v111: as medidas que o médico informou no laudo (<see cref="MedidasGuardadas"/>, JSON); nulo sem medidas e nos outros tipos.</summary>
    public string? Medidas { get; private set; }

    /// <summary>
    /// Guarda as medidas do laudo junto dele, na emissão: só as que o texto final traz (<see cref="MedidasGuardadas.QueEstaoNoTexto"/>).
    /// Só o laudo tem medidas; o texto da folha não muda.
    /// </summary>
    public void GuardarMedidas(IEnumerable<MedidaDoLaudo>? medidas) =>
        Medidas = Tipo == TipoDeDocumentoClinico.Laudo ? MedidasGuardadas.ParaJson(MedidasGuardadas.QueEstaoNoTexto(medidas, Texto)) : null;

    /// <summary>
    /// Emite o documento. Como a receita e o atestado, vale também depois de finalizado (o laudo pedido dias depois): o que
    /// fica imutável é a evolução. O CID só entra com a autorização do paciente, como no atestado.
    /// </summary>
    public static DocumentoClinico Emitir(AtendimentoClinico atendimento, TipoDeDocumentoClinico tipo, string? titulo, string? texto, string? especialidade,
        string? cid, bool cidAutorizado, IEnumerable<string>? itens, Guid? modeloId, DateOnly data, Autor autor, DateTimeOffset agora) =>
        Emitir(OrigemDoDocumento.DoAtendimento(atendimento), tipo, titulo, texto, especialidade, cid, cidAutorizado, itens, modeloId, data, autor, agora);

    public static DocumentoClinico Emitir(OrigemDoDocumento origem, TipoDeDocumentoClinico tipo, string? titulo, string? texto, string? especialidade,
        string? cid, bool cidAutorizado, IEnumerable<string>? itens, Guid? modeloId, DateOnly data, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(autor);
        var (nome, t, esp, c, lista) = Conferir(tipo, titulo, texto, especialidade, cid, cidAutorizado, itens);
        var id = Guid.NewGuid();
        return new DocumentoClinico
        {
            Id = id, AtendimentoId = origem.AtendimentoId, PacienteId = origem.PacienteId, ProfissionalId = origem.ProfissionalId, Tipo = tipo,
            Codigo = Gerar(tipo, id, agora), Titulo = nome, Texto = t, Especialidade = esp, Cid = c, Itens = lista,
            ModeloId = modeloId, ProfissionalNome = autor.Nome, Data = data, EmitidoEm = agora,
        };
    }

    /// <summary>
    /// A regra do documento, sem gravar: o que cada tipo exige e como os campos ficam (título padrão, CID conferido, itens
    /// limpos). Recusa com a frase e o campo.
    /// </summary>
    public static (string Titulo, string? Texto, string? Especialidade, string? Cid, List<string> Itens) Conferir(TipoDeDocumentoClinico tipo, string? titulo,
        string? texto, string? especialidade, string? cid, bool cidAutorizado, IEnumerable<string>? itens)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha o documento.", "tipo");
        }

        var c = RegrasDoConsultorio.Cid(cid);
        if (c is not null && !cidAutorizado)
        {
            throw new RegraVioladaException("O CID só vai no documento com a autorização do paciente: marque a autorização ou deixe o CID em branco.", "cid");
        }

        var t = RegrasDoConsultorio.Texto(texto, TextoMaximo, "texto", "O texto");
        var esp = RegrasDoConsultorio.Texto(especialidade, EspecialidadeMaxima, "especialidade", "A especialidade");
        var lista = new List<string>();
        switch (tipo)
        {
            case TipoDeDocumentoClinico.Laudo:
                _ = t ?? throw new RegraVioladaException("Escreva o laudo.", "texto");
                break;
            case TipoDeDocumentoClinico.Encaminhamento:
                _ = esp ?? throw new RegraVioladaException("Para qual especialidade? (por exemplo: Cardiologia)", "especialidade");
                _ = t ?? throw new RegraVioladaException("Escreva o motivo do encaminhamento.", "texto");
                break;
            case TipoDeDocumentoClinico.TermoDeConsentimento:
                _ = t ?? throw new RegraVioladaException("O termo precisa do texto: escolha um modelo ou escreva.", "texto");
                break;
            default:
                lista = Prescricao.LimparItens(itens);
                if (lista.Count == 0)
                {
                    throw new RegraVioladaException("Escreva o medicamento, a dose e a quantidade (por extenso).", "itens");
                }

                if (Prescricao.FaltaPosologia(lista) is { } falta)
                {
                    throw new RegraVioladaException(falta, "itens");
                }

                // A receita de controle especial (branca, duas vias) não substitui a notificação amarela ou azul (L6).
                RegrasDaNotificacaoDeReceita.Conferir(lista);
                t = null;
                break;
        }

        var nome = RegrasDoConsultorio.Texto(titulo, TituloMaximo, "titulo", "O título") ?? TituloPadrao(tipo, esp);
        return (nome, t, tipo == TipoDeDocumentoClinico.Encaminhamento ? esp : null, c, lista);
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    /// <summary>
    /// O encaminhamento abre com "Encaminho para {especialidade}." só quando o texto do médico ainda não começa com "Encaminho" (teste
    /// de uso do Médico, 01/12/2026: saía "Encaminho para Dermatologia. Encaminho…"). Regra única da folha e da prévia.
    /// </summary>
    public static bool AbreComDestino(string? texto) => !(texto ?? string.Empty).TrimStart().StartsWith("Encaminho", StringComparison.OrdinalIgnoreCase);

    public static string TituloPadrao(TipoDeDocumentoClinico tipo, string? especialidade = null) => tipo switch
    {
        TipoDeDocumentoClinico.Laudo => "Laudo", // v107 (dono, 03/12/2026): o título do laudo é o do modelo; sem modelo, "Laudo"
        TipoDeDocumentoClinico.Encaminhamento => especialidade is null ? "Encaminhamento" : $"Encaminhamento a {especialidade}",
        TipoDeDocumentoClinico.TermoDeConsentimento => "Termo de consentimento",
        _ => "Receita de controle especial",
    };

    /// <summary>LD-2026-1A2B3C4D: o prefixo do tipo, o ano e o começo do id.</summary>
    public static string Gerar(TipoDeDocumentoClinico tipo, Guid id, DateTimeOffset agora) => $"{Prefixo(tipo)}-{agora:yyyy}-{id.ToString("N")[..8].ToUpperInvariant()}";

    private static string Prefixo(TipoDeDocumentoClinico tipo) => tipo switch
    {
        TipoDeDocumentoClinico.Laudo => "LD",
        TipoDeDocumentoClinico.Encaminhamento => "EN",
        TipoDeDocumentoClinico.TermoDeConsentimento => "TC",
        _ => "RC",
    };
}

/// <summary>Para que serve um modelo de texto do profissional.</summary>
public enum TipoDeModeloDeTexto
{
    Laudo = 1,
    Encaminhamento = 2,
    TermoDeConsentimento = 3,

    /// <summary>Uma frase pronta da evolução ("Exame físico sem alterações"): um clique e ela entra no texto.</summary>
    FraseDaEvolucao = 4,

    /// <summary>
    /// O modelo da evolução do próprio médico (dono, 22/11/2026): o texto inteiro que ele repete, com os campos a preencher
    /// ("PA: ___"). No atendimento, "Usar modelo" lista os dele, depois os da clínica (compartilhados) e os da especialidade.
    /// </summary>
    ModeloDaEvolucao = 5,

    /// <summary>v105 (dono, 02/12/2026: "não encontrei a parte de criar modelos"): a observação do atestado.</summary>
    Atestado = 6,

    /// <summary>v105: os medicamentos da receita, um por linha.</summary>
    Receita = 7,

    /// <summary>v105: o exame (ou os exames) do pedido.</summary>
    PedidoDeExame = 8,
}

/// <summary>Os modelos de DOCUMENTO (o que sai numa folha): os que a clínica também tem (<see cref="ModeloDaClinica"/>).</summary>
public static class TiposDeModeloDeDocumento
{
    public static readonly IReadOnlyList<TipoDeModeloDeTexto> Todos =
    [
        TipoDeModeloDeTexto.Atestado, TipoDeModeloDeTexto.Receita, TipoDeModeloDeTexto.PedidoDeExame, TipoDeModeloDeTexto.Laudo,
        TipoDeModeloDeTexto.Encaminhamento, TipoDeModeloDeTexto.TermoDeConsentimento,
    ];

    public static bool EhDeDocumento(TipoDeModeloDeTexto tipo) => Todos.Contains(tipo);
}

/// <summary>
/// Um texto pronto do profissional: modelo de laudo, de encaminhamento, de termo de consentimento ou uma frase pronta da
/// evolução. Só ele vê e usa os seus. No termo, {paciente}, {profissional} e {data} se trocam na emissão. Arquivar tira da lista.
/// </summary>
public sealed class ModeloDeTexto
{
    public const int NomeMaximo = 80;
    public const int TextoMaximo = DocumentoClinico.TextoMaximo;

    private ModeloDeTexto()
    {
        Nome = string.Empty;
        Texto = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public TipoDeModeloDeTexto Tipo { get; private set; }

    public string Nome { get; private set; }

    public string Texto { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    /// <summary>
    /// Compartilhado com a clínica (só o modelo da evolução): os outros profissionais o veem em "Usar modelo", depois dos deles.
    /// Só quem criou edita, compartilha ou arquiva.
    /// </summary>
    public bool Compartilhado { get; private set; }

    public void Compartilhar(bool compartilhar, DateTimeOffset agora)
    {
        if (compartilhar && Tipo != TipoDeModeloDeTexto.ModeloDaEvolucao)
        {
            throw new RegraVioladaException("Só o modelo da evolução se compartilha com a clínica.", "compartilhado");
        }

        Compartilhado = compartilhar;
        AlteradoEm = agora;
    }

    public static ModeloDeTexto Criar(Guid profissionalId, TipoDeModeloDeTexto tipo, string? nome, string? texto, DateTimeOffset agora)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException("Escolha para que serve o modelo.", "tipo");
        }

        var m = new ModeloDeTexto { Id = Guid.NewGuid(), ProfissionalId = profissionalId, Tipo = tipo, Ativo = true };
        m.Alterar(nome, texto, agora);
        return m;
    }

    public void Alterar(string? nome, string? texto, DateTimeOffset agora)
    {
        var t = RegrasDoConsultorio.Texto(texto, TextoMaximo, "texto", "O texto")
            ?? throw new RegraVioladaException(Tipo == TipoDeModeloDeTexto.FraseDaEvolucao ? "Escreva a frase." : "Escreva o texto do modelo.", "texto");

        // A frase pronta pode nascer sem nome: o começo dela vira o nome do botão.
        var n = RegrasDoConsultorio.Texto(nome, NomeMaximo, "nome", "O nome")
            ?? (Tipo == TipoDeModeloDeTexto.FraseDaEvolucao ? Encurtar(t, 32) : throw new RegraVioladaException("Dê um nome ao modelo (por exemplo: Infiltração no joelho).", "nome"));
        Nome = n;
        Texto = t;
        AlteradoEm = agora;
    }

    public void Arquivar(DateTimeOffset agora)
    {
        Ativo = false;
        AlteradoEm = agora;
    }

    /// <summary>O título do termo que nasce deste modelo ("Termo de consentimento: Infiltração no joelho").</summary>
    public static string TituloDoTermo(string nome)
    {
        ArgumentNullException.ThrowIfNull(nome);
        return nome.StartsWith("Termo", StringComparison.OrdinalIgnoreCase) ? nome : $"Termo de consentimento: {nome}";
    }

    /// <summary>
    /// A especialidade que o nome do modelo de encaminhamento já diz ("Encaminhamento à cardiologia" → "Cardiologia"). Nulo
    /// quando o nome não segue esse jeito: aí o campo fica em branco, sem palpite.
    /// </summary>
    public static string? EspecialidadeDoEncaminhamento(string? nome)
    {
        var m = System.Text.RegularExpressions.Regex.Match(nome ?? string.Empty, @"^\s*encaminhamento\s+(?:para\s+(?:a|o)\s+|para\s+|à\s+|ao\s+|a\s+)(.+?)\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!m.Success)
        {
            return null;
        }

        var e = m.Groups[1].Value;
        return string.Concat(e[..1].ToUpper(System.Globalization.CultureInfo.GetCultureInfo("pt-BR")), e[1..]);
    }

    /// <summary>O texto do documento com {paciente}, {profissional} e {data} trocados. O que não é marcador fica como está.</summary>
    public static string Preencher(string texto, string paciente, string profissional, DateOnly data)
    {
        ArgumentNullException.ThrowIfNull(texto);
        return texto
            .Replace("{paciente}", paciente, StringComparison.OrdinalIgnoreCase)
            .Replace("{profissional}", profissional, StringComparison.OrdinalIgnoreCase)
            .Replace("{data}", data.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
    }

    private static string Encurtar(string texto, int maximo)
    {
        var t = texto.ReplaceLineEndings(" ");
        return t.Length <= maximo ? t : string.Concat(t.AsSpan(0, maximo - 1).TrimEnd(), "…");
    }
}

/// <summary>Um CID que o profissional usa sempre: um clique e ele vai para o campo. Um por profissional e CID.</summary>
public sealed class CidFavorito
{
    public const int DescricaoMaxima = 80;

    private CidFavorito()
    {
        Cid = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public string Cid { get; private set; }

    public string? Descricao { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public static CidFavorito Criar(Guid profissionalId, string? cid, string? descricao, DateTimeOffset agora)
    {
        var c = RegrasDoConsultorio.Cid(cid) ?? throw new RegraVioladaException("Escreva o CID (por exemplo: J06.9).", "cid");
        return new CidFavorito
        {
            Id = Guid.NewGuid(), ProfissionalId = profissionalId, Cid = c,
            Descricao = RegrasDoConsultorio.Texto(descricao, DescricaoMaxima, "descricao", "A descrição"), CriadoEm = agora,
        };
    }
}
