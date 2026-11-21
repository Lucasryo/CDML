using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recursos;

/// <summary>Onde uma regra de recurso vale. O mais específico vence: usuário, depois perfil, depois ambiente.</summary>
public enum EscopoDoRecurso
{
    Ambiente = 1,
    Perfil = 2,
    Usuario = 3,
}

/// <summary>Um recurso que pode ser ligado ou desligado sem publicar de novo. O catálogo mora no código; o estado, no banco.</summary>
/// <param name="Chave">Identificador estável (minúsculas e hífen). Nunca muda depois de publicado.</param>
/// <param name="Area">A aba da tela Configuração › Recursos.</param>
public sealed record DefinicaoDeRecurso(string Chave, string Nome, string Descricao, string Area, string Onde, bool LigadoPorPadrao = true);

/// <summary>
/// Os recursos que a clínica liga e desliga em Configuração › Recursos, todos LIGADOS por padrão (o comportamento de hoje não
/// muda). Idempotente: o catálogo é código, não semente; o banco só guarda o que alguém mudou. Recurso que não está aqui
/// (chave desconhecida) vale como ligado: nada some sem querer.
/// </summary>
public static class CatalogoDeRecursos
{
    public const string PortalDoPaciente = "portal-do-paciente";
    public const string MarcarPeloPortal = "marcar-pelo-portal";
    public const string PixNoPortal = "pix-no-portal";
    public const string RecadosInternos = "recados-internos";
    public const string DocumentoSemAtendimento = "documento-sem-atendimento";
    public const string BuscaDePacientesNoComando = "busca-de-pacientes-no-comando";
    public const string LeituraDoBoleto = "leitura-do-boleto";
    public const string MapaDoCorpo = "mapa-do-corpo";
    public const string Crm = "crm";
    public const string CrmWhatsApp = "crm-whatsapp";

    public static readonly IReadOnlyList<DefinicaoDeRecurso> Todos =
    [
        new(PortalDoPaciente, "Portal do paciente", "O paciente entra pelo celular para ver consultas, documentos e pagar.", "Portal", "Portal do paciente, inteiro"),
        new(MarcarPeloPortal, "Marcar pelo portal", "O paciente marca a própria consulta no portal: profissional, dia e horário livre.", "Portal", "Portal › Consultas › Marcar consulta"),
        new(PixNoPortal, "PIX no portal", "O paciente paga as contas em aberto com PIX pelo portal.", "Portal", "Portal › Pagar"),
        new(RecadosInternos, "Recados internos", "Recados da equipe para a equipe, com aviso de quem leu.", "Equipe", "Início › Recados"),
        new(DocumentoSemAtendimento, "Documento sem atendimento", "Emitir receita, atestado ou pedido para um paciente sem abrir um atendimento.", "Consultório", "Consultório › Documentos › Novo documento"),
        new(BuscaDePacientesNoComando, "Busca de pacientes no Ctrl K",
            "Ao digitar no Ctrl K, a busca traz pacientes pelo nome, CPF ou telefone, além das telas.", "Equipe", "Ctrl K, em todas as telas"),
        new(LeituraDoBoleto, "Leitura do boleto",
            "Colar a linha digitável ao lançar uma conta a pagar preenche o valor e o vencimento.", "Financeiro", "Financeiro › Contas a pagar › Lançar conta"),
        new(MapaDoCorpo, "Mapa do corpo",
            "No atendimento, o corpo em 3D para avaliar cada região; o exame por região entra na evolução e na folha A4.", "Consultório", "Consultório › Atendimento › Mapa do corpo"),
        new(Crm, "CRM", "Contatos e pacientes num funil (novo, contatado, agendado, compareceu, retorno), com a linha do tempo da agenda e o pedido de confirmação.",
            "Recepção", "Recepção › CRM e ficha do paciente › CRM"),
        new(CrmWhatsApp, "WhatsApp do CRM",
            "O CRM manda os modelos aprovados (confirmação e lembrete de consulta) pela API oficial do WhatsApp. Desligado, nada sai: os envios ficam simulados.",
            "Recepção", "Configuração › Integrações › Modelos do WhatsApp", LigadoPorPadrao: false),
    ];

    public static IReadOnlyList<string> Areas => Todos.Select(r => r.Area).Distinct().ToList();

    public static DefinicaoDeRecurso? Achar(string chave) => Todos.FirstOrDefault(r => r.Chave == chave);
}

/// <summary>
/// A decisão, num lugar só: a regra do usuário vence a do perfil, que vence a do ambiente; sem regra, o padrão do catálogo;
/// recurso desconhecido, ligado.
/// </summary>
public static class DecisaoDoRecurso
{
    public static bool EstaLigado(string chave, IEnumerable<RegraDeRecurso> regras, string ambiente, Guid? perfilId, Guid? usuarioId)
    {
        ArgumentNullException.ThrowIfNull(regras);
        var definicao = CatalogoDeRecursos.Achar(chave);
        if (definicao is null) return true;
        var doRecurso = regras.Where(r => r.Chave == chave).ToList();
        RegraDeRecurso? De(EscopoDoRecurso escopo, string? alvo) =>
            alvo is null ? null : doRecurso.FirstOrDefault(r => r.Escopo == escopo && string.Equals(r.Alvo, alvo, StringComparison.Ordinal));
        var regra = De(EscopoDoRecurso.Usuario, usuarioId?.ToString())
            ?? De(EscopoDoRecurso.Perfil, perfilId?.ToString())
            ?? De(EscopoDoRecurso.Ambiente, ambiente);
        return regra?.Ligado ?? definicao.LigadoPorPadrao;
    }
}

/// <summary>O estado de um recurso num escopo (um ambiente, um perfil ou um usuário). Sem linha, o escopo herda do anterior.</summary>
public sealed class RegraDeRecurso
{
    public const int ChaveMaxima = 100;
    public const int AlvoMaximo = 100;

    private RegraDeRecurso()
    {
        Chave = string.Empty;
        Alvo = string.Empty;
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }
    public string Chave { get; private set; }
    public EscopoDoRecurso Escopo { get; private set; }

    /// <summary>O nome do ambiente, ou o Id do perfil ou do usuário, em texto.</summary>
    public string Alvo { get; private set; }

    public bool Ligado { get; private set; }
    public DateTimeOffset AlteradaEm { get; private set; }
    public string AlteradaPorNome { get; private set; }

    public static RegraDeRecurso Criar(string chave, EscopoDoRecurso escopo, string alvo, bool ligado, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (CatalogoDeRecursos.Achar(chave) is null) throw new RegraVioladaException("Este recurso não existe no sistema.", "chave");
        if (!Enum.IsDefined(escopo)) throw new RegraVioladaException("Escolha onde a regra vale: ambiente, perfil ou usuário.", "escopo");
        if (string.IsNullOrWhiteSpace(alvo) || alvo.Length > AlvoMaximo) throw new RegraVioladaException("Escolha o ambiente, o perfil ou o usuário.", "alvo");
        return new RegraDeRecurso { Id = Guid.NewGuid(), Chave = chave, Escopo = escopo, Alvo = alvo.Trim(), Ligado = ligado, AlteradaEm = agora, AlteradaPorNome = autor.Nome };
    }

    public void Mudar(bool ligado, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ligado = ligado;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}

/// <summary>A trilha: cada mudança de um recurso, com quem, quando, de que estado para qual e o motivo. Só acrescenta.</summary>
public sealed class MudancaDeRecurso
{
    public const int MotivoMaximo = 300;

    private MudancaDeRecurso()
    {
        Chave = string.Empty;
        Alvo = string.Empty;
        AlvoNome = string.Empty;
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }
    public string Chave { get; private set; }
    public EscopoDoRecurso Escopo { get; private set; }
    public string Alvo { get; private set; }

    /// <summary>Como a tela mostra o alvo: "Produção", "Perfil Recepção", "Joana Matos".</summary>
    public string AlvoNome { get; private set; }

    /// <summary>Antes: ligado, desligado ou nulo (herdava).</summary>
    public bool? De { get; private set; }

    /// <summary>Depois: ligado, desligado ou nulo (passa a herdar).</summary>
    public bool? Para { get; private set; }

    public string? Motivo { get; private set; }
    public DateTimeOffset Em { get; private set; }
    public Guid? PorId { get; private set; }
    public string PorNome { get; private set; }

    public static MudancaDeRecurso Registrar(string chave, EscopoDoRecurso escopo, string alvo, string alvoNome, bool? de, bool? para, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var m = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (m is { Length: > MotivoMaximo }) throw new RegraVioladaException($"Escreva o motivo em até {MotivoMaximo} letras.", "motivo");
        return new MudancaDeRecurso
        {
            Id = Guid.NewGuid(), Chave = chave, Escopo = escopo, Alvo = alvo, AlvoNome = alvoNome, De = de, Para = para, Motivo = m,
            Em = agora, PorId = autor.Id, PorNome = autor.Nome,
        };
    }
}
