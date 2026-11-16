using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Onde o atendimento acontece: na clínica (ocupa a grade de um profissional) ou num parceiro (não ocupa a agenda da clínica).</summary>
public enum LocalDoAtendimento
{
    NaClinica = 0,
    EmParceria = 1,
}

/// <summary>
/// Um tipo de atendimento do cadastro da clínica (consulta, retorno, exame de ultrassom, sessão de psicologia…): a duração
/// própria, como vai para a guia (<see cref="Natureza"/>), a especialidade que o atende (opcional, para achar horário) e as
/// instruções de preparo que a recepção lê ao paciente. Nunca dado clínico do paciente: é texto da clínica, igual para todos.
/// Nada se apaga: o tipo que sai de uso é desativado (os agendamentos antigos continuam apontando para ele).
/// </summary>
public sealed class TipoDeAtendimentoDaAgenda
{
    public const int NomeMaximo = 80;
    public const int EspecialidadeMaxima = 120;
    public const int PreparoMaximo = 1000;
    public const int ParceiroMaximo = 80;

    /// <summary>O exame em parceria não ocupa a grade: a duração não é usada, e guarda-se este padrão porque a coluna é obrigatória.</summary>
    public const int DuracaoDaParceria = 30;

    private TipoDeAtendimentoDaAgenda()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Como o atendimento vai para o faturamento: consulta e retorno viram guia de consulta; exame, guia SP/SADT.</summary>
    public TipoDeAgendamento Natureza { get; private set; }

    public int DuracaoEmMinutos { get; private set; }

    /// <summary>A especialidade que atende este tipo (achar horário procura entre os profissionais dela). Nula: qualquer uma.</summary>
    public string? Especialidade { get; private set; }

    /// <summary>Código TUSS que vai na guia. Nulo: na consulta, o da agenda do profissional; no exame, o faturamento escolhe.</summary>
    public string? CodigoDoProcedimento { get; private set; }

    /// <summary>O que a recepção lê ao paciente ao marcar (jejum, roupa, exames a trazer). Texto da clínica, igual para todos.</summary>
    public string? InstrucoesDePreparo { get; private set; }

    /// <summary>Feito na clínica (marca-se na grade) ou em parceria (não ocupa a agenda; a recepção orienta e encaminha).</summary>
    public LocalDoAtendimento Local { get; private set; }

    /// <summary>Quem faz o exame em parceria (opcional; só com <see cref="LocalDoAtendimento.EmParceria"/>).</summary>
    public string? Parceiro { get; private set; }

    /// <summary>Feito em parceria: não se marca na grade de nenhum profissional da clínica.</summary>
    public bool EmParceria => Local == LocalDoAtendimento.EmParceria;

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static TipoDeAtendimentoDaAgenda Criar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo,
        string? preparo, Autor autor, DateTimeOffset agora, LocalDoAtendimento local = LocalDoAtendimento.NaClinica, string? parceiro = null)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var t = new TipoDeAtendimentoDaAgenda { Id = Guid.NewGuid(), Ativo = true, CriadoEm = agora, CriadoPorNome = autor.Nome };
        t.Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo, local, parceiro);
        return t;
    }

    /// <summary>Muda o cadastro. O que já foi marcado guarda a duração com que foi marcado. Onde é feito vai sempre explícito (nunca volta à clínica por esquecimento).</summary>
    public void Alterar(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo, Autor autor, DateTimeOffset agora,
        LocalDoAtendimento local, string? parceiro)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Definir(nome, natureza, duracaoEmMinutos, especialidade, codigo, preparo, local, parceiro);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Desativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativo)
        {
            throw new RegraVioladaException("Este tipo de atendimento já está desativado.", "tipo");
        }

        Ativo = false;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    public void Reativar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Ativo = true;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>A especialidade foi renomeada no cadastro: o tipo passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    private void Definir(string? nome, TipoDeAgendamento natureza, int duracaoEmMinutos, string? especialidade, string? codigo, string? preparo,
        LocalDoAtendimento local, string? parceiro)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0)
        {
            throw new RegraVioladaException("Dê um nome ao tipo (por exemplo: Consulta, Retorno, Sessão de psicologia).", "nome");
        }

        if (n.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres: resuma.", "nome");
        }

        if (!Enum.IsDefined(natureza))
        {
            throw new RegraVioladaException("Escolha como vai para a guia: consulta, retorno ou exame.", "natureza");
        }

        if (duracaoEmMinutos is < AgendaDoProfissional.DuracaoMinima or > AgendaDoProfissional.DuracaoMaxima || duracaoEmMinutos % 5 != 0)
        {
            throw new RegraVioladaException($"A duração vai de {AgendaDoProfissional.DuracaoMinima} a {AgendaDoProfissional.DuracaoMaxima} minutos, de 5 em 5.", "duracao");
        }

        var e = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();
        if (e?.Length > EspecialidadeMaxima)
        {
            throw new RegraVioladaException($"A especialidade passa de {EspecialidadeMaxima} caracteres.", "especialidade");
        }

        string? c = null;
        if (!string.IsNullOrWhiteSpace(codigo))
        {
            c = Faturamento.Procedimento.LimparCodigo(codigo);
            if (c.Length is < 8 or > 10)
            {
                throw new RegraVioladaException("O código do procedimento tem de 8 a 10 números (TUSS).", "procedimento");
            }
        }

        var p = string.IsNullOrWhiteSpace(preparo) ? null : preparo.Trim();
        if (p?.Length > PreparoMaximo)
        {
            throw new RegraVioladaException($"As instruções de preparo passam de {PreparoMaximo} caracteres: resuma.", "preparo");
        }

        if (!Enum.IsDefined(local))
        {
            throw new RegraVioladaException("Escolha onde é feito: na clínica ou em parceria.", "local");
        }

        var pa = local == LocalDoAtendimento.EmParceria && !string.IsNullOrWhiteSpace(parceiro) ? parceiro.Trim() : null;
        if (pa?.Length > ParceiroMaximo)
        {
            throw new RegraVioladaException($"O nome do parceiro passa de {ParceiroMaximo} caracteres: resuma.", "parceiro");
        }

        Nome = n;
        Natureza = natureza;
        DuracaoEmMinutos = duracaoEmMinutos;
        Especialidade = e;
        CodigoDoProcedimento = c;
        InstrucoesDePreparo = p;
        Local = local;
        Parceiro = pa;
    }
}
