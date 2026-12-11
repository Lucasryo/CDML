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

    /// <summary>
    /// v91 (dono): o procedimento ou sessão do cadastro (tipo de atendimento de natureza Sessão) a que o pacote se refere. Só para
    /// mostrar o nome e o valor por sessão (<see cref="ValorPorSessao"/>); quem cobre o atendimento continua sendo <see cref="Cobre"/>.
    /// </summary>
    public Guid? TipoDeAtendimentoId { get; private set; }

    public int Sessoes { get; private set; }

    public decimal Preco { get; private set; }

    public int ValidadeEmDias { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? EncerradoEm { get; private set; }

    public string? EncerradoPorNome { get; private set; }

    public bool Ativo => EncerradoEm is null;

    public static PacoteDoCatalogo Criar(string nome, TipoDeAgendamento tipo, string? codigo, int sessoes, decimal preco, int validadeEmDias, Autor autor, DateTimeOffset agora,
        Guid? tipoDeAtendimentoId = null)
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
            TipoDeAtendimentoId = tipoDeAtendimentoId == Guid.Empty ? null : tipoDeAtendimentoId,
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

    /// <summary>
    /// O valor por sessão, só para mostrar (v91): o total dividido pelas sessões, com duas casas. O que se cobra é o total do pacote.
    /// </summary>
    public static decimal ValorPorSessao(decimal total, int sessoes) =>
        sessoes <= 0 ? total : Math.Round(total / sessoes, 2, MidpointRounding.AwayFromZero);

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

    /// <summary>A recepção pede o cancelamento (como no cancelamento da consulta paga); quem tem a permissão de estornar faz.</summary>
    public DateTimeOffset? CancelamentoPedidoEm { get; private set; }

    public string? CancelamentoPedidoPorNome { get; private set; }

    public string? MotivoDoPedidoDeCancelamento { get; private set; }

    /// <summary>O que voltou ao paciente no cancelamento (pelo estorno). Nulo: cancelado antes desta regra, ou sem pagamento.</summary>
    public decimal? ValorDevolvido { get; private set; }

    /// <summary>Por que o valor devolvido ficou abaixo da conta (a multa do contrato). Nulo quando devolveu a conta inteira.</summary>
    public string? MotivoDoAjusteDaDevolucao { get; private set; }

    public bool CancelamentoPedido => CancelamentoPedidoEm is not null && CanceladoEm is null;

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

    /// <summary>
    /// Cancela com a devolução (dono, 25/11/2026): grava o que voltou ao paciente e, quando ficou abaixo da conta, o motivo do ajuste.
    /// O dinheiro sai pelo estorno, no mesmo salvamento (quem chama).
    /// </summary>
    public void CancelarComDevolucao(string motivo, ContaDoCancelamento conta, decimal devolvido, string? motivoDoAjuste, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(conta);
        var ajuste = conta.ConferirDevolucao(devolvido, motivoDoAjuste);
        Cancelar(motivo, autor, agora);
        ValorDevolvido = devolvido;
        MotivoDoAjusteDaDevolucao = ajuste;
    }

    /// <summary>A recepção pede; o pedido fica no pacote até quem estorna cancelar. Pedir de novo troca o motivo.</summary>
    public void PedirCancelamento(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (CanceladoEm is not null)
        {
            throw new RegraVioladaException("Este pacote já foi cancelado.", "pacote");
        }

        MotivoDoPedidoDeCancelamento = Motivo(motivo);
        CancelamentoPedidoEm = agora;
        CancelamentoPedidoPorNome = autor.Nome;
    }

    /// <summary>v118 (A4): vendido ao paciente errado. Só sem sessão usada; o pedido de cancelamento aberto deixa de valer.</summary>
    public void Transferir(Guid pacienteId, int usadas)
    {
        if (CanceladoEm is not null)
        {
            throw new RegraVioladaException("Este pacote já foi cancelado.", "pacote");
        }

        if (usadas > 0)
        {
            throw new RegraVioladaException("Este pacote já tem sessão usada e não passa para outro paciente: cancele o pacote e venda de novo.", "pacote");
        }

        if (pacienteId == Guid.Empty || pacienteId == PacienteId)
        {
            throw new RegraVioladaException("Escolha o paciente certo, diferente do atual.", "paciente");
        }

        PacienteId = pacienteId;
        (CancelamentoPedidoEm, CancelamentoPedidoPorNome, MotivoDoPedidoDeCancelamento) = (null, null, null);
    }

    public static string Motivo(string? motivo)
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
/// A conta do cancelamento do pacote (dono, 25/11/2026), num lugar só. Cada sessão vale o preço do pacote ÷ sessões (a divisão
/// exata de <see cref="Dinheiro.Dividir"/>: os centavos que sobram vão nas primeiras). O usado é a soma das sessões usadas.
/// Devolve-se o que foi pago além do usado; o que foi usado além do pago continua devido. Com o pacote pago inteiro, é o mesmo
/// que "sessões não usadas × preço por sessão".
/// </summary>
public sealed record ContaDoCancelamento(decimal Preco, int Sessoes, int Usadas, decimal Pago)
{
    public decimal PorSessao => Dinheiro.Dividir(Preco, Sessoes)[0];

    public int NaoUsadas => Math.Max(0, Sessoes - Usadas);

    public decimal Usado => Dinheiro.Dividir(Preco, Sessoes).Take(Math.Min(Usadas, Sessoes)).Sum();

    /// <summary>A devolução que a conta dá: o pago além do usado.</summary>
    public decimal ADevolver => Math.Max(0m, Pago - Usado);

    /// <summary>O usado além do pago: fica em aberto na conta a receber do pacote.</summary>
    public decimal AindaDevido => Math.Max(0m, Usado - Pago);

    /// <summary>
    /// A devolução informada: de zero até a conta, com duas casas; abaixo da conta pede o motivo (a multa do contrato). Devolve o
    /// motivo do ajuste já limpo (nulo quando devolve a conta inteira).
    /// </summary>
    public string? ConferirDevolucao(decimal devolvido, string? motivoDoAjuste)
    {
        if (devolvido < 0 || !Dinheiro.TemDuasCasas(devolvido))
        {
            throw new RegraVioladaException("O valor a devolver é zero ou mais, com duas casas.", "valor");
        }

        if (devolvido > ADevolver)
        {
            throw new RegraVioladaException($"A devolução não passa da conta ({Dinheiro.Formatar(ADevolver)}): o que foi usado não volta.", "valor");
        }

        if (devolvido == ADevolver)
        {
            return null;
        }

        var m = motivoDoAjuste?.Trim() ?? string.Empty;
        if (m.Length < 3 || m.Length > PacoteDoPaciente.MotivoMaximo)
        {
            throw new RegraVioladaException($"Devolvendo menos que a conta, diga por quê (a multa do contrato), de 3 a {PacoteDoPaciente.MotivoMaximo} letras.", "motivoDoAjuste");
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
