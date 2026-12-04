using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>O que a recepção registra do profissional no dia: chegou, saiu para a pausa, voltou, foi embora.</summary>
public enum MovimentoDoProfissional
{
    Chegou = 1,
    SaiuParaPausa = 2,
    VoltouDaPausa = 3,
    FoiEmbora = 4
}

/// <summary>Como o profissional está agora, pela grade, pelo que a recepção registrou e pelos imprevistos avisados.</summary>
public enum EstadoDoProfissional
{
    /// <summary>Não tem turno hoje (nem registro de chegada).</summary>
    NaoAtendeHoje = 1,

    /// <summary>Ainda não é a hora de começar (ou está dentro da tolerância).</summary>
    AindaNaoChegou = 2,

    /// <summary>Passou da hora de começar e ninguém registrou a chegada nem um aviso de atraso.</summary>
    Atrasado = 3,

    /// <summary>Avisou que vai atrasar: a previsão de chegada vem do imprevisto.</summary>
    AvisouAtraso = 4,

    /// <summary>Avisou que não vem hoje.</summary>
    NaoVem = 5,

    Presente = 6,
    EmPausa = 7,
    FoiEmbora = 8
}

/// <summary>
/// Um movimento do profissional no dia (chegou, pausa, voltou, foi embora), com a hora em que aconteceu e quem registrou.
/// Só se acrescenta: o registro errado se corrige com um novo (a trilha guarda os dois). A hora pode ser anterior ao registro
/// ("chegou às 7:52", anotado às 8:05), nunca no futuro nem fora do dia.
/// </summary>
public sealed class PresencaDoProfissional
{
    public const int ObservacaoMaxima = 200;

    private PresencaDoProfissional()
    {
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public DateOnly Data { get; private set; }

    public MovimentoDoProfissional Movimento { get; private set; }

    /// <summary>Quando aconteceu (pode ser antes do registro).</summary>
    public DateTimeOffset Em { get; private set; }

    /// <summary>Observação administrativa ("chegou pelo estacionamento"), nunca clínica.</summary>
    public string? Observacao { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    /// <summary>
    /// Registra o movimento, conferindo a sequência com o que já foi registrado no dia: só chega quem não está; só sai para a
    /// pausa ou vai embora quem está; só volta da pausa quem saiu para ela.
    /// </summary>
    public static PresencaDoProfissional Registrar(Guid profissionalId, DateOnly hoje, MovimentoDoProfissional movimento, DateTimeOffset em, string? observacao,
        IEnumerable<PresencaDoProfissional> doDia, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(doDia);
        ArgumentNullException.ThrowIfNull(autor);
        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (!Enum.IsDefined(movimento))
        {
            throw new RegraVioladaException("Escolha o que aconteceu: chegou, pausa, voltou ou foi embora.", "movimento");
        }

        if (DateOnly.FromDateTime(em.DateTime) != hoje)
        {
            throw new RegraVioladaException("A hora tem de ser de hoje.", "hora");
        }

        if (em > agora.AddMinutes(1))
        {
            throw new RegraVioladaException("A hora ainda não chegou: registre quando acontecer.", "hora");
        }

        var anteriores = doDia.Where(p => p.ProfissionalId == profissionalId && p.Data == hoje).OrderBy(p => p.Em).ThenBy(p => p.RegistradoEm).ToList();
        if (anteriores.Count > 0 && em < anteriores[^1].Em)
        {
            throw new RegraVioladaException($"A hora é antes do último registro ({anteriores[^1].Em:HH\\:mm}): confira.", "hora");
        }

        var estado = RegrasDaPresenca.Ultimo(anteriores);
        var permitido = movimento switch
        {
            MovimentoDoProfissional.Chegou => estado is null or MovimentoDoProfissional.FoiEmbora,
            MovimentoDoProfissional.SaiuParaPausa => estado is MovimentoDoProfissional.Chegou or MovimentoDoProfissional.VoltouDaPausa,
            MovimentoDoProfissional.VoltouDaPausa => estado is MovimentoDoProfissional.SaiuParaPausa,
            _ => estado is MovimentoDoProfissional.Chegou or MovimentoDoProfissional.VoltouDaPausa or MovimentoDoProfissional.SaiuParaPausa,
        };
        if (!permitido)
        {
            throw new RegraVioladaException(movimento switch
            {
                MovimentoDoProfissional.Chegou => "A chegada já está registrada.",
                MovimentoDoProfissional.VoltouDaPausa => "Não há pausa aberta para encerrar.",
                _ => "Registre a chegada primeiro.",
            }, "movimento");
        }

        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma.", "observacao");
        }

        return new PresencaDoProfissional
        {
            Id = Guid.NewGuid(), ProfissionalId = profissionalId, Data = hoje, Movimento = movimento, Em = em, Observacao = o, RegistradoEm = agora,
            RegistradoPorNome = autor.Nome,
        };
    }

    public static string Rotulo(MovimentoDoProfissional m) => m switch
    {
        MovimentoDoProfissional.Chegou => "Chegou",
        MovimentoDoProfissional.SaiuParaPausa => "Saiu para a pausa",
        MovimentoDoProfissional.VoltouDaPausa => "Voltou da pausa",
        _ => "Foi embora",
    };
}

/// <summary>O profissional no dia: o estado, desde quando, quantos minutos de atraso e a previsão (do aviso).</summary>
/// <param name="Minutos">No atrasado: quantos minutos passou da hora; no que avisou: o atraso avisado.</param>
/// <param name="Desde">Desde quando está no estado (chegou às, em pausa desde, foi embora às).</param>
/// <param name="PrevistoAs">No que avisou atraso: a hora prevista de chegada.</param>
/// <param name="SaiAs">Avisou que precisa sair mais cedo, a esta hora.</param>
public sealed record SituacaoDoProfissional(EstadoDoProfissional Estado, int? Minutos = null, DateTimeOffset? Desde = null, TimeOnly? PrevistoAs = null, TimeOnly? SaiAs = null)
{
    /// <summary>Pede a atenção da recepção (atrasado sem aviso).</summary>
    public bool PedeAcao => Estado == EstadoDoProfissional.Atrasado;

    /// <summary>Está na clínica (presente ou em pausa).</summary>
    public bool NaClinica => Estado is EstadoDoProfissional.Presente or EstadoDoProfissional.EmPausa;
}

/// <summary>
/// A regra da presença do profissional, num lugar só: o estado de agora a partir do turno da grade, dos movimentos registrados
/// e dos imprevistos abertos. A tela só desenha o que sai daqui.
/// </summary>
public static class RegrasDaPresenca
{
    /// <summary>O último movimento (nulo: nada registrado).</summary>
    public static MovimentoDoProfissional? Ultimo(IEnumerable<PresencaDoProfissional> doDia)
    {
        ArgumentNullException.ThrowIfNull(doDia);
        return doDia.OrderBy(p => p.Em).ThenBy(p => p.RegistradoEm).Select(p => (MovimentoDoProfissional?)p.Movimento).LastOrDefault();
    }

    /// <summary>
    /// A hora em que o profissional começa no dia: o início do turno da grade ou, se houver horário marcado antes (encaixe fora
    /// da grade), esse horário; sem turno, o primeiro horário marcado. Nulo: não atende.
    /// </summary>
    /// <summary>
    /// De quando se conta o atraso do profissional (R7, decidido em 19/11): do primeiro paciente que ainda espera por ele (com
    /// horário), nunca antes do início do dia. Sem paciente esperando, ninguém está atrasado: quem marcou o primeiro às 18h15 não
    /// está "607 min atrasado" às 18h07. Com paciente sem horário já esperando, conta do início do dia.
    /// </summary>
    public static TimeOnly? ReferenciaDoAtraso(TimeOnly? inicio, IEnumerable<TimeOnly> pendentesComHorario, bool semHorarioEsperando)
    {
        ArgumentNullException.ThrowIfNull(pendentesComHorario);
        if (inicio is not { } comeca || semHorarioEsperando) return inicio;
        var lista = pendentesComHorario.ToList();
        if (lista.Count == 0) return comeca;
        var primeiro = lista.Min();
        return primeiro > comeca ? primeiro : comeca;
    }

    public static TimeOnly? Inicio(TurnoDaAgenda? turno, IEnumerable<TimeOnly> marcados)
    {
        ArgumentNullException.ThrowIfNull(marcados);
        var lista = marcados.ToList();
        TimeOnly? primeiro = lista.Count == 0 ? null : lista.Min();
        return (turno?.Inicio, primeiro) switch
        {
            ({ } t, { } p) => p < t ? p : t,
            ({ } t, null) => t,
            (null, var p) => p,
        };
    }

    /// <summary>
    /// O estado de agora. Os imprevistos abertos mandam sobre a falta de registro (quem avisou que atrasa não é "atrasado sem
    /// aviso"); a chegada registrada manda sobre o aviso de atraso.
    /// </summary>
    /// <param name="inicio">Quando começa hoje (<see cref="Inicio"/>); nulo: não atende hoje.</param>
    /// <param name="tolerancia">Minutos depois do início antes de aparecer como atrasado.</param>
    /// <param name="temPacientes">Há paciente a chegar ou esperando por ele. Sem ninguém para atender, a falta de registro não é atraso.</param>
    public static SituacaoDoProfissional Situacao(TimeOnly? inicio, IEnumerable<PresencaDoProfissional> doDia, IEnumerable<ImprevistoDoProfissional> imprevistosAbertos,
        DateTimeOffset agora, int tolerancia, bool temPacientes = true)
    {
        ArgumentNullException.ThrowIfNull(doDia);
        ArgumentNullException.ThrowIfNull(imprevistosAbertos);
        var movimentos = doDia.OrderBy(p => p.Em).ThenBy(p => p.RegistradoEm).ToList();
        var abertos = imprevistosAbertos.Where(i => i.Situacao == SituacaoDoImprevisto.Aberto).OrderBy(i => i.RegistradoEm).ToList();
        var saiAs = abertos.LastOrDefault(i => i.Tipo == TipoDeImprevisto.SaiAntes)?.SaiAs;
        if (movimentos.Count > 0)
        {
            var ultimo = movimentos[^1];
            return ultimo.Movimento switch
            {
                MovimentoDoProfissional.SaiuParaPausa => new SituacaoDoProfissional(EstadoDoProfissional.EmPausa, (int)(agora - ultimo.Em).TotalMinutes, ultimo.Em, SaiAs: saiAs),
                MovimentoDoProfissional.FoiEmbora => new SituacaoDoProfissional(EstadoDoProfissional.FoiEmbora, Desde: ultimo.Em),
                _ => new SituacaoDoProfissional(EstadoDoProfissional.Presente, Desde: movimentos.Last(m => m.Movimento == MovimentoDoProfissional.Chegou).Em, SaiAs: saiAs),
            };
        }

        if (abertos.LastOrDefault(i => i.Tipo == TipoDeImprevisto.NaoVem) is not null)
        {
            return new SituacaoDoProfissional(EstadoDoProfissional.NaoVem);
        }

        if (inicio is not { } comeca)
        {
            return new SituacaoDoProfissional(EstadoDoProfissional.NaoAtendeHoje);
        }

        if (abertos.LastOrDefault(i => i.Tipo == TipoDeImprevisto.Atraso) is { } atraso)
        {
            return new SituacaoDoProfissional(EstadoDoProfissional.AvisouAtraso, atraso.MinutosDeAtraso, PrevistoAs: atraso.ChegadaPrevista, SaiAs: saiAs);
        }

        var hora = TimeOnly.FromDateTime(agora.DateTime);
        var passou = (int)Math.Floor((hora - comeca).TotalMinutes);
        if (temPacientes && hora > comeca && passou > Math.Max(0, tolerancia))
        {
            return new SituacaoDoProfissional(EstadoDoProfissional.Atrasado, passou, SaiAs: saiAs);
        }

        return new SituacaoDoProfissional(EstadoDoProfissional.AindaNaoChegou, SaiAs: saiAs);
    }

    public static string Rotulo(SituacaoDoProfissional s)
    {
        ArgumentNullException.ThrowIfNull(s);
        return s.Estado switch
        {
            EstadoDoProfissional.NaoAtendeHoje => "Não atende hoje",
            EstadoDoProfissional.AindaNaoChegou => "Ainda não chegou",
            EstadoDoProfissional.Atrasado => $"Atrasado {s.Minutos} min",
            EstadoDoProfissional.AvisouAtraso => $"Avisou: chega às {s.PrevistoAs:HH\\:mm}",
            EstadoDoProfissional.NaoVem => "Não vem hoje",
            EstadoDoProfissional.Presente => $"Chegou às {s.Desde:HH\\:mm}",
            EstadoDoProfissional.EmPausa => $"Em pausa desde {s.Desde:HH\\:mm}",
            _ => $"Foi embora às {s.Desde:HH\\:mm}",
        };
    }
}
