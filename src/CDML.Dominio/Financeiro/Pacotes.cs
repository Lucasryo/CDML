using CDML.Dominio.Recepcao;

namespace CDML.Dominio.Financeiro;

/// <summary>
/// Situação de um pacote vendido. É CALCULADA (<see cref="PacoteDoPaciente.Situacao"/>), nunca gravada: um pacote gravado
/// como "ativo" viraria mentira à meia-noite do vencimento.
/// </summary>
public enum SituacaoDoPacote
{
    Ativo = 1,
    Esgotado = 2,
    Vencido = 3,
    Cancelado = 4
}

/// <summary>
/// Um pacote do catálogo do particular: "10 sessões de fisioterapia por R$ 900,00, válidas por 180 dias". O procedimento é o
/// tipo do atendimento e, se informado, o código (o mesmo par da tabela do particular). Mudar o catálogo não reescreve o que já
/// foi vendido: a venda copia (<see cref="PacoteDoPaciente"/>).
/// </summary>
public sealed class PacoteDoCatalogo
{
    public const int NomeMaximo = 120;
    public const int SessoesMaximas = 100;
    public const int ValidadeMaximaEmDias = 730;

    private PacoteDoCatalogo()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public TipoDeAgendamento Tipo { get; private set; }

    public string? CodigoDoProcedimento { get; private set; }

    public int Sessoes { get; private set; }

    public decimal Preco { get; private set; }

    public int ValidadeEmDias { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? EncerradoEm { get; private set; }

    public string? EncerradoPorNome { get; private set; }

    public bool Ativo => EncerradoEm is null;

    public static PacoteDoCatalogo Criar(string nome, TipoDeAgendamento tipo, string? codigo, int sessoes, decimal preco, int validadeEmDias, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var limpo = nome?.Trim() ?? string.Empty;
        if (limpo.Length == 0 || limpo.Length > NomeMaximo)
        {
            throw new RegraVioladaException($"Dê um nome ao pacote (até {NomeMaximo} letras).", "nome");
        }

        if (sessoes < 2 || sessoes > SessoesMaximas)
        {
            throw new RegraVioladaException($"Um pacote tem de 2 a {SessoesMaximas} sessões.", "sessoes");
        }

        if (preco <= 0 || !Dinheiro.TemDuasCasas(preco))
        {
            throw new RegraVioladaException("Informe o preço do pacote (maior que zero, duas casas).", "preco");
        }

        if (validadeEmDias < 1 || validadeEmDias > ValidadeMaximaEmDias)
        {
            throw new RegraVioladaException($"A validade vai de 1 a {ValidadeMaximaEmDias} dias.", "validade");
        }

        return new PacoteDoCatalogo
        {
            Id = Guid.NewGuid(), Nome = limpo, Tipo = tipo, CodigoDoProcedimento = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim(),
            Sessoes = sessoes, Preco = preco, ValidadeEmDias = validadeEmDias, CriadoEm = agora, CriadoPorNome = autor.Nome,
        };
    }

    /// <summary>Sai do catálogo (não se vende mais); o que já foi vendido continua valendo.</summary>
    public void Encerrar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Ativo)
        {
            throw new RegraVioladaException("Este pacote já saiu do catálogo.", "pacote");
        }

        EncerradoEm = agora;
        EncerradoPorNome = autor.Nome;
    }

    /// <summary>O pacote cobre o atendimento: mesmo tipo e, se o pacote tem código, o mesmo código.</summary>
    public static bool Cobre(TipoDeAgendamento tipoDoPacote, string? codigoDoPacote, TipoDeAgendamento tipo, string? codigo) =>
        tipoDoPacote == tipo && (codigoDoPacote is null || string.Equals(codigoDoPacote, codigo?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Um pacote vendido a um paciente. Copia do catálogo o nome, o procedimento, as sessões e o preço (mudar o catálogo não muda a
/// venda). A venda gera a conta a receber do particular (<see cref="TituloId"/>). Não se apaga: cancela com motivo.
/// </summary>
public sealed class PacoteDoPaciente
{
    public const int MotivoMaximo = 300;

    private PacoteDoPaciente()
    {
        Nome = string.Empty;
        VendidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid CatalogoId { get; private set; }

    public Guid? OrcamentoId { get; private set; }

    public string Nome { get; private set; }

    public TipoDeAgendamento Tipo { get; private set; }

    public string? CodigoDoProcedimento { get; private set; }

    public int Sessoes { get; private set; }

    public decimal Preco { get; private set; }

    public DateOnly VendidoNoDia { get; private set; }

    public DateOnly ValidoAte { get; private set; }

    public Guid TituloId { get; private set; }

    public DateTimeOffset VendidoEm { get; private set; }

    public string VendidoPorNome { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    /// <summary>A venda: copia o catálogo; <paramref name="preco"/> é o do catálogo, ou o combinado num orçamento válido.</summary>
    public static PacoteDoPaciente Vender(PacoteDoCatalogo catalogo, Guid pacienteId, decimal preco, Guid tituloId, Guid? orcamentoId, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        ArgumentNullException.ThrowIfNull(autor);
        if (!catalogo.Ativo)
        {
            throw new RegraVioladaException("Este pacote saiu do catálogo e não se vende mais.", "pacote");
        }

        if (preco <= 0 || !Dinheiro.TemDuasCasas(preco))
        {
            throw new RegraVioladaException("O preço do pacote tem de ser maior que zero, com duas casas.", "preco");
        }

        return new PacoteDoPaciente
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, CatalogoId = catalogo.Id, OrcamentoId = orcamentoId, Nome = catalogo.Nome, Tipo = catalogo.Tipo,
            CodigoDoProcedimento = catalogo.CodigoDoProcedimento, Sessoes = catalogo.Sessoes, Preco = preco, VendidoNoDia = hoje,
            ValidoAte = hoje.AddDays(catalogo.ValidadeEmDias), TituloId = tituloId, VendidoEm = agora, VendidoPorNome = autor.Nome,
        };
    }

    /// <summary>Sem configuração, o aviso de "pacote acabando" vem quando restam 2 sessões ou menos (dono, 25/11/2026).</summary>
    public const int AvisoPadraoComSessoes = 2;

    /// <summary>O pacote que vence em até 7 dias também avisa.</summary>
    public const int DiasParaAvisarDoVencimento = 7;

    /// <summary>
    /// Acabando: ativo e com <paramref name="restantes"/> (as que ainda sobram) até <paramref name="avisoComSessoes"/>. Vencendo:
    /// ativo, ainda com sessão, e a validade cai nos próximos <see cref="DiasParaAvisarDoVencimento"/> dias. A regra do aviso, num lugar só.
    /// </summary>
    public static (bool Acabando, bool Vencendo) Aviso(int restantes, DateOnly validoAte, DateOnly hoje, int avisoComSessoes) =>
        (restantes <= Math.Max(0, avisoComSessoes),
         restantes > 0 && validoAte >= hoje && validoAte.DayNumber - hoje.DayNumber <= DiasParaAvisarDoVencimento);

    /// <summary>Calculada: cancelado, esgotado (todas as sessões usadas), vencido (passou da validade) ou ativo.</summary>
    public SituacaoDoPacote Situacao(DateOnly hoje, int usadas) =>
        CanceladoEm is not null ? SituacaoDoPacote.Cancelado
        : usadas >= Sessoes ? SituacaoDoPacote.Esgotado
        : hoje > ValidoAte ? SituacaoDoPacote.Vencido
        : SituacaoDoPacote.Ativo;

    public bool Cobre(TipoDeAgendamento tipo, string? codigo) => PacoteDoCatalogo.Cobre(Tipo, CodigoDoProcedimento, tipo, codigo);

    /// <summary>Uma sessão sai do pacote. Só de pacote ativo, uma por atendimento.</summary>
    public ConsumoDePacote Consumir(Guid agendamentoId, DateOnly dia, int usadas, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var situacao = Situacao(hoje, usadas);
        if (situacao != SituacaoDoPacote.Ativo)
        {
            throw new RegraVioladaException(situacao switch
            {
                SituacaoDoPacote.Esgotado => "As sessões deste pacote já foram todas usadas.",
                SituacaoDoPacote.Vencido => $"Este pacote venceu em {ValidoAte:dd/MM/yyyy}.",
                _ => "Este pacote foi cancelado.",
            }, "pacote");
        }

        return ConsumoDePacote.Novo(Id, agendamentoId, dia, autor, agora);
    }

    public void Cancelar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (CanceladoEm is not null)
        {
            throw new RegraVioladaException("Este pacote já foi cancelado.", "pacote");
        }

        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = Motivo(motivo);
    }

    internal static string Motivo(string? motivo)
    {
        var m = motivo?.Trim() ?? string.Empty;
        if (m.Length < 3 || m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"Escreva o motivo (de 3 a {MotivoMaximo} letras).", "motivo");
        }

        return m;
    }
}

/// <summary>
/// Uma sessão usada: fato datado, ligado ao atendimento. Não se apaga: devolve-se com motivo, e a sessão volta ao saldo.
/// Um atendimento consome no máximo uma sessão viva (índice único no banco).
/// </summary>
public sealed class ConsumoDePacote
{
    private ConsumoDePacote()
    {
        ConsumidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacoteId { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public DateOnly Dia { get; private set; }

    public DateTimeOffset ConsumidoEm { get; private set; }

    public string ConsumidoPorNome { get; private set; }

    public DateTimeOffset? DevolvidoEm { get; private set; }

    public string? DevolvidoPorNome { get; private set; }

    public string? MotivoDaDevolucao { get; private set; }

    public bool Vivo => DevolvidoEm is null;

    internal static ConsumoDePacote Novo(Guid pacoteId, Guid agendamentoId, DateOnly dia, Autor autor, DateTimeOffset agora) => new()
    {
        Id = Guid.NewGuid(), PacoteId = pacoteId, AgendamentoId = agendamentoId, Dia = dia, ConsumidoEm = agora, ConsumidoPorNome = autor.Nome,
    };

    public void Devolver(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Vivo)
        {
            throw new RegraVioladaException("Esta sessão já foi devolvida.", "sessao");
        }

        MotivoDaDevolucao = PacoteDoPaciente.Motivo(motivo);
        DevolvidoEm = agora;
        DevolvidoPorNome = autor.Nome;
    }
}
