using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Os períodos do dia que o paciente aceita (bits). Nenhum: qualquer hora.</summary>
[Flags]
public enum PeriodoDoDia
{
    Qualquer = 0,

    /// <summary>Começa antes do meio-dia.</summary>
    Manha = 1,

    /// <summary>Começa do meio-dia às 18h.</summary>
    Tarde = 2,

    /// <summary>Começa às 18h ou depois.</summary>
    Noite = 4
}

public enum PrioridadeDaEspera
{
    Normal = 1,
    Alta = 2,
    Urgente = 3
}

public enum SituacaoDaEspera
{
    Aguardando = 1,

    /// <summary>Saiu da lista com um horário marcado.</summary>
    Agendado = 2,

    /// <summary>Saiu da lista sem horário (desistiu, marcou por conta própria), com o motivo.</summary>
    Retirado = 3
}

/// <summary>No que deu a vaga oferecida a quem estava na lista.</summary>
public enum ResultadoDaOferta
{
    /// <summary>Aceitou: o horário foi marcado e o pedido saiu da lista.</summary>
    Aceitou = 1,

    /// <summary>Recusou: o pedido continua na lista, com o registro.</summary>
    Recusou = 2,

    /// <summary>O aviso por mensagem foi entregue ao serviço de envio.</summary>
    AvisoEnviado = 3,

    /// <summary>O serviço de envio recusou o aviso.</summary>
    AvisoRecusado = 4,

    /// <summary>Não se sabe se o aviso saiu (falha de rede, sem resposta). Nunca se reenvia sozinho.</summary>
    AvisoIncerto = 5
}

/// <summary>
/// Um pedido na lista de espera: quem espera, com quem (profissional ou especialidade), o tipo, quando pode (períodos e dias),
/// convênio ou particular, a prioridade e desde quando. Sai da lista agendado (com o horário) ou retirado (com o motivo);
/// quem recusa uma vaga continua na lista, com a recusa contada. Nada se apaga.
/// </summary>
public sealed class PedidoDeEspera
{
    public const int ObservacaoMaxima = 300;

    private PedidoDeEspera()
    {
        CriadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>Com quem. Nulo: qualquer profissional (v95).</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public string? Especialidade { get; private set; }

    /// <summary>A especialidade foi renomeada no cadastro da clínica: passa a guardar o nome novo (no mesmo salvamento da renomeação).</summary>
    public void RenomearEspecialidade(string novoNome) => Especialidade = novoNome;

    public Guid? TipoDeAtendimentoId { get; private set; }

    public PeriodoDoDia Periodos { get; private set; }

    /// <summary>Os dias da semana aceitos, como bits (<see cref="RegrasDaSerie.Bits"/>). Zero: qualquer dia.</summary>
    public int DiasDaSemana { get; private set; }

    /// <summary>O convênio de faturamento; nulo = particular.</summary>
    public Guid? ConvenioId { get; private set; }

    public PrioridadeDaEspera Prioridade { get; private set; }

    /// <summary>Administrativa ("prefere ser avisada por telefone"). Nunca dado clínico.</summary>
    public string? Observacao { get; private set; }

    /// <summary>Desde quando espera: ordena a lista dentro da mesma prioridade.</summary>
    public DateTimeOffset DesdeEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public SituacaoDaEspera Situacao { get; private set; }

    public int Recusas { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    public DateTimeOffset? SaiuEm { get; private set; }

    public string? SaiuPorNome { get; private set; }

    public string? MotivoDaSaida { get; private set; }

    public bool Aguardando => Situacao == SituacaoDaEspera.Aguardando;

    public static PedidoDeEspera Incluir(Guid pacienteId, Guid? profissionalId, string? especialidade, Guid? tipoDeAtendimentoId, PeriodoDoDia periodos,
        IEnumerable<DayOfWeek>? dias, Guid? convenioId, PrioridadeDaEspera prioridade, string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        // v95 (dono, 29/11: "sem isso de especialidade"): sem profissional, o pedido é de qualquer profissional. A especialidade fica só
        // para os pedidos antigos (sem uso na tela).
        var e = string.IsNullOrWhiteSpace(especialidade) ? null : especialidade.Trim();

        if (e?.Length > TipoDeAtendimentoDaAgenda.EspecialidadeMaxima)
        {
            throw new RegraVioladaException("A especialidade passa de 120 caracteres.", "especialidade");
        }

        if (!Enum.IsDefined(prioridade))
        {
            throw new RegraVioladaException("Escolha a prioridade.", "prioridade");
        }

        if ((int)periodos is < 0 or > 7)
        {
            throw new RegraVioladaException("Escolha os períodos: manhã, tarde ou noite (ou nenhum, para qualquer hora).", "periodos");
        }

        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma (e nunca escreva dado clínico aqui).", "observacao");
        }

        return new PedidoDeEspera
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, ProfissionalId = profissionalId, Especialidade = profissionalId is null ? e : null,
            TipoDeAtendimentoId = tipoDeAtendimentoId, Periodos = periodos, DiasDaSemana = RegrasDaSerie.Bits(dias ?? []), ConvenioId = convenioId,
            Prioridade = prioridade, Observacao = o, DesdeEm = agora, CriadoPorNome = autor.Nome, Situacao = SituacaoDaEspera.Aguardando,
        };
    }

    /// <summary>O paciente aceitou a vaga: sai da lista com o horário marcado.</summary>
    public void Agendar(Guid agendamentoId, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirAguardando();
        Situacao = SituacaoDaEspera.Agendado;
        AgendamentoId = agendamentoId;
        SaiuEm = agora;
        SaiuPorNome = autor.Nome;
    }

    /// <summary>O paciente recusou a vaga oferecida: continua na lista, com a recusa contada.</summary>
    public void RegistrarRecusa()
    {
        ConferirAguardando();
        Recusas++;
    }

    public void Retirar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ConferirAguardando();
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga por que sai da lista (desistiu, marcou em outro lugar…).", "motivo");
        }

        if (m.Length > 200)
        {
            throw new RegraVioladaException("O motivo passa de 200 caracteres: resuma.", "motivo");
        }

        Situacao = SituacaoDaEspera.Retirado;
        SaiuEm = agora;
        SaiuPorNome = autor.Nome;
        MotivoDaSaida = m;
    }

    private void ConferirAguardando()
    {
        if (!Aguardando)
        {
            throw new RegraVioladaException(Situacao == SituacaoDaEspera.Agendado
                ? "Este paciente já saiu da lista com um horário marcado."
                : "Este pedido já saiu da lista de espera.", "espera");
        }
    }
}

/// <summary>Uma vaga oferecida a quem estava na lista, e no que deu. Só se acrescenta.</summary>
public sealed class OfertaDeVaga
{
    public const int ObservacaoMaxima = 200;

    private OfertaDeVaga()
    {
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid EsperaId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public DateOnly Data { get; private set; }

    public TimeOnly Inicio { get; private set; }

    public ResultadoDaOferta Resultado { get; private set; }

    public string? Observacao { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public string PorNome { get; private set; }

    public static OfertaDeVaga Registrar(PedidoDeEspera pedido, Guid profissionalId, DateOnly data, TimeOnly inicio, ResultadoDaOferta resultado, string? observacao,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(autor);
        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma.", "observacao");
        }

        return new OfertaDeVaga
        {
            Id = Guid.NewGuid(), EsperaId = pedido.Id, ProfissionalId = profissionalId, Data = data, Inicio = inicio, Resultado = resultado, Observacao = o,
            Em = agora, PorNome = autor.Nome,
        };
    }

    public static string Rotulo(ResultadoDaOferta r) => r switch
    {
        ResultadoDaOferta.Aceitou => "Aceitou",
        ResultadoDaOferta.Recusou => "Recusou",
        ResultadoDaOferta.AvisoEnviado => "Aviso enviado",
        ResultadoDaOferta.AvisoRecusado => "Aviso não aceito pelo envio",
        _ => "Aviso sem confirmação de envio",
    };
}

/// <summary>Uma vaga na agenda (um horário livre de um profissional), como a lista de espera a compara.</summary>
public sealed record VagaNaAgenda(Guid ProfissionalId, string? Especialidade, DateOnly Data, TimeOnly Inicio, TimeOnly Fim);

/// <summary>
/// Quem da lista de espera combina com uma vaga, num lugar só: o mesmo profissional (ou a mesma especialidade, quando o pedido
/// é por especialidade), o período e o dia da semana aceitos e, quando o pedido tem tipo, a duração do tipo cabendo na vaga.
/// A ordem: prioridade (a maior primeiro), depois quem espera há mais tempo.
/// </summary>
public static class RegrasDaListaDeEspera
{
    public static PeriodoDoDia PeriodoDe(TimeOnly inicio) => inicio.Hour switch
    {
        < 12 => PeriodoDoDia.Manha,
        < 18 => PeriodoDoDia.Tarde,
        _ => PeriodoDoDia.Noite,
    };

    /// <param name="duracaoDoTipo">A duração do tipo do pedido (nula: sem tipo, qualquer vaga serve).</param>
    public static bool Combina(PedidoDeEspera pedido, VagaNaAgenda vaga, int? duracaoDoTipo)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(vaga);
        if (!pedido.Aguardando)
        {
            return false;
        }

        // v95 (dono): sem profissional, qualquer profissional serve (nenhuma especialidade filtra quem atende).
        var quem = pedido.ProfissionalId is not { } p || p == vaga.ProfissionalId;
        if (!quem)
        {
            return false;
        }

        if (pedido.Periodos != PeriodoDoDia.Qualquer && (pedido.Periodos & PeriodoDe(vaga.Inicio)) == 0)
        {
            return false;
        }

        if (pedido.DiasDaSemana != 0 && (pedido.DiasDaSemana & (1 << (int)vaga.Data.DayOfWeek)) == 0)
        {
            return false;
        }

        return duracaoDoTipo is not { } d || (vaga.Fim.ToTimeSpan() - vaga.Inicio.ToTimeSpan()).TotalMinutes >= d;
    }

    /// <summary>Os pedidos que combinam com a vaga, na ordem de oferecer: prioridade, depois quem espera há mais tempo.</summary>
    public static IReadOnlyList<PedidoDeEspera> QuemCombina(IEnumerable<PedidoDeEspera> pedidos, VagaNaAgenda vaga, Func<Guid?, int?> duracaoDoTipo)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        ArgumentNullException.ThrowIfNull(duracaoDoTipo);
        return pedidos.Where(p => Combina(p, vaga, duracaoDoTipo(p.TipoDeAtendimentoId))).OrderBy(p => p, Ordem).ToList();
    }

    /// <summary>A ordem da lista: prioridade (maior primeiro), desde quando (mais antigo primeiro).</summary>
    public static readonly IComparer<PedidoDeEspera> Ordem = Comparer<PedidoDeEspera>.Create((a, b) =>
    {
        var p = b.Prioridade.CompareTo(a.Prioridade);
        return p != 0 ? p : a.DesdeEm.CompareTo(b.DesdeEm);
    });

    public static string Rotulo(PeriodoDoDia p)
    {
        if (p == PeriodoDoDia.Qualquer)
        {
            return "Qualquer hora";
        }

        var partes = new List<string>();
        if (p.HasFlag(PeriodoDoDia.Manha)) partes.Add("manhã");
        if (p.HasFlag(PeriodoDoDia.Tarde)) partes.Add("tarde");
        if (p.HasFlag(PeriodoDoDia.Noite)) partes.Add("noite");
        var texto = string.Join(" ou ", partes);
        return char.ToUpper(texto[0], CultureInfo.GetCultureInfo("pt-BR")) + texto[1..];
    }

    public static string Rotulo(PrioridadeDaEspera p) => p switch
    {
        PrioridadeDaEspera.Urgente => "Urgente",
        PrioridadeDaEspera.Alta => "Alta",
        _ => "Normal",
    };
}
