using System.Globalization;

namespace CDML.Dominio.Recepcao;

/// <summary>Em que pé está a confirmação de um horário, como a central de confirmação mostra. A ordem é a da fila de trabalho.</summary>
public enum EstadoDaConfirmacao
{
    /// <summary>O paciente pediu para remarcar (pelo WhatsApp ou por telefone) e o horário ainda não mudou: a recepção resolve.</summary>
    PediuRemarcar = 1,

    /// <summary>Ninguém falou com o paciente ainda.</summary>
    ALigar = 2,

    /// <summary>Não atendeu (ou ficou recado) e já passou a hora da próxima tentativa.</summary>
    LigarDeNovo = 3,

    /// <summary>Não atendeu há pouco: a próxima tentativa tem hora.</summary>
    Aguardando = 4,

    /// <summary>Número errado, sem telefone ou tentativas esgotadas: o horário fica sem confirmação (não se desmarca sem falar).</summary>
    SemContato = 5,

    Confirmado = 6,

    /// <summary>Cancelado (o paciente desmarcou ou a clínica cancelou).</summary>
    Desmarcou = 7,

    /// <summary>Já chegou, foi atendido ou faltou (o dia passou): fora da fila.</summary>
    ForaDaFila = 8
}

/// <summary>Uma tentativa de contato sobre o horário (o <see cref="ContatoDoAgendamento"/> que a recepção registrou).</summary>
public sealed record TentativaDeContato(ResultadoDoContato Resultado, MeioDoContato Meio, DateTimeOffset Em);

/// <summary>O que a fila precisa saber de um horário para dizer o estado e a ordem de ligar.</summary>
/// <param name="PrimeiraVez">O paciente nunca foi atendido na clínica (nenhum horário atendido antes).</param>
/// <param name="Faltas">Quantas vezes faltou (só o número).</param>
/// <param name="TemTelefone">Há telefone no cadastro (principal ou outro).</param>
/// <param name="WhatsApp">O que aconteceu com a confirmação pelo WhatsApp (nula: não houve mensagem — desligado, sem celular ou sem consentimento).</param>
public sealed record HorarioParaConfirmar(
    SituacaoDoAgendamento Situacao,
    TimeOnly Inicio,
    bool PrimeiraVez,
    int Faltas,
    bool TemTelefone,
    SituacaoDaMensagem? WhatsApp,
    RespostaDoPaciente RespostaPeloWhatsApp,
    IReadOnlyList<TentativaDeContato> Tentativas);

/// <summary>O que a recepção lê ao paciente na ligação de confirmação (o roteiro curto).</summary>
/// <param name="Paciente">O nome para chamar (o social, quando há).</param>
/// <param name="Responsavel">O responsável, quando o paciente é menor (fala-se com ele).</param>
/// <param name="ACompletar">Os dados que faltam na ficha, para pedir na mesma ligação.</param>
public sealed record DadosDoRoteiro(
    string Paciente,
    string? Responsavel,
    string Profissional,
    string Tipo,
    DateOnly Data,
    TimeOnly Inicio,
    string? Convenio,
    bool PrimeiraVez,
    string? Preparo,
    EstadoDaAutorizacaoPrevia? Autorizacao,
    IReadOnlyList<string> ACompletar);

/// <summary>
/// As regras da central de confirmação, num lugar só: o estado de cada horário, quem ligar primeiro (e por quê), quando tentar
/// de novo, o roteiro da ligação e o que falta na ficha. A tela só desenha; a fila, os números do topo e o aviso usam estas.
/// </summary>
public static class RegrasDaConfirmacao
{
    /// <summary>Depois de "não atendeu" ou "deixou recado", espera-se este tempo para ligar de novo.</summary>
    public static readonly TimeSpan IntervaloEntreTentativas = TimeSpan.FromHours(2);

    /// <summary>Tentativas sem resposta (não atendeu, recado) até o horário ficar "sem contato".</summary>
    public const int TentativasMaximas = 3;

    /// <summary>O estado do horário na fila de confirmação.</summary>
    public static EstadoDaConfirmacao Estado(HorarioParaConfirmar h, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(h);
        switch (h.Situacao)
        {
            case SituacaoDoAgendamento.Confirmado:
                return EstadoDaConfirmacao.Confirmado;
            case SituacaoDoAgendamento.Cancelado:
                return EstadoDaConfirmacao.Desmarcou;
            case SituacaoDoAgendamento.Agendado:
                break;
            default:
                return EstadoDaConfirmacao.ForaDaFila;
        }

        var ultima = h.Tentativas.OrderByDescending(t => t.Em).FirstOrDefault();
        if (ultima?.Resultado is ResultadoDoContato.PediuParaRemarcar or ResultadoDoContato.VaiCancelar
            || (h.RespostaPeloWhatsApp == RespostaDoPaciente.PediuRemarcar && ultima is null))
        {
            return EstadoDaConfirmacao.PediuRemarcar;
        }

        if (ultima?.Resultado == ResultadoDoContato.NumeroErrado || (!h.TemTelefone && h.WhatsApp is null))
        {
            return EstadoDaConfirmacao.SemContato;
        }

        var semResposta = h.Tentativas.Count(t => t.Resultado is ResultadoDoContato.NaoAtendeu or ResultadoDoContato.DeixouRecado);
        if (semResposta >= TentativasMaximas)
        {
            return EstadoDaConfirmacao.SemContato;
        }

        if (ProximaTentativa(h) is { } proxima)
        {
            return proxima > agora ? EstadoDaConfirmacao.Aguardando : EstadoDaConfirmacao.LigarDeNovo;
        }

        return EstadoDaConfirmacao.ALigar;
    }

    /// <summary>Quando ligar de novo: a última tentativa sem resposta mais o intervalo; nula quando não há o que esperar.</summary>
    public static DateTimeOffset? ProximaTentativa(HorarioParaConfirmar h)
    {
        ArgumentNullException.ThrowIfNull(h);
        var ultima = h.Tentativas.OrderByDescending(t => t.Em).FirstOrDefault();
        return ultima?.Resultado is ResultadoDoContato.NaoAtendeu or ResultadoDoContato.DeixouRecado ? ultima.Em + IntervaloEntreTentativas : null;
    }

    /// <summary>
    /// Por que este horário vem antes na fila (frases curtas, na ordem de peso): pediu para remarcar, primeira vez na clínica,
    /// faltas, o WhatsApp que não chegou ou não teve resposta.
    /// </summary>
    public static IReadOnlyList<string> PorQueLigarPrimeiro(HorarioParaConfirmar h)
    {
        ArgumentNullException.ThrowIfNull(h);
        var motivos = new List<string>();
        if (h.RespostaPeloWhatsApp == RespostaDoPaciente.PediuRemarcar)
        {
            motivos.Add("Pediu para remarcar pelo WhatsApp");
        }

        if (h.PrimeiraVez)
        {
            motivos.Add("Primeira vez na clínica");
        }

        if (h.Faltas > 0)
        {
            motivos.Add(h.Faltas == 1 ? "1 falta" : $"{h.Faltas} faltas");
        }

        if (h.WhatsApp is SituacaoDaMensagem.Falhou or SituacaoDaMensagem.SemConfirmacao)
        {
            motivos.Add("O WhatsApp não chegou");
        }
        else if (h.WhatsApp is SituacaoDaMensagem.Enviada or SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida && h.RespostaPeloWhatsApp == RespostaDoPaciente.Nenhuma)
        {
            motivos.Add("Não respondeu ao WhatsApp");
        }

        return motivos;
    }

    /// <summary>
    /// A chave de ordem da fila (menor primeiro): o estado; dentro de "a ligar", quem pesa mais (pediu remarcar, primeira vez,
    /// faltas, WhatsApp sem resposta) e depois o horário mais cedo.
    /// </summary>
    public static (int Estado, int Peso, TimeOnly Inicio) Ordem(HorarioParaConfirmar h, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(h);
        var peso = (h.PrimeiraVez ? 4 : 0) + Math.Min(h.Faltas, 3) * 2 + (PorQueLigarPrimeiro(h).Any(m => m.Contains("WhatsApp", StringComparison.Ordinal)) ? 1 : 0);
        return ((int)Estado(h, agora), -peso, h.Inicio);
    }

    /// <summary>Confirmados (e quem já chegou) de quantos: o progresso do dia ("32 de 40 confirmados"). Cancelado não conta.</summary>
    public static (int Confirmados, int Total) Progresso(IEnumerable<SituacaoDoAgendamento> situacoes)
    {
        ArgumentNullException.ThrowIfNull(situacoes);
        var validos = situacoes.Where(s => s != SituacaoDoAgendamento.Cancelado).ToList();
        return (validos.Count(s => s != SituacaoDoAgendamento.Agendado), validos.Count);
    }

    /// <summary>
    /// O roteiro curto da ligação de confirmação: cumprimento, o horário, o que trazer (primeira vez, convênio), o preparo do tipo
    /// de atendimento, a autorização e o que falta na ficha. Texto da clínica; nunca dado clínico do paciente.
    /// </summary>
    public static IReadOnlyList<string> Roteiro(DadosDoRoteiro d, int horaAgora)
    {
        ArgumentNullException.ThrowIfNull(d);
        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var cumprimento = horaAgora < 12 ? "Bom dia" : horaAgora < 18 ? "Boa tarde" : "Boa noite";
        var primeiro = d.Paciente.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? d.Paciente;
        var linhas = new List<string>
        {
            d.Responsavel is { } r
                ? $"{cumprimento}, aqui é da recepção da clínica. Falo com {r}, responsável por {primeiro}?"
                : $"{cumprimento}, aqui é da recepção da clínica. Falo com {primeiro}?",
            $"Estou ligando para confirmar {d.Tipo.ToLower(ptBr)} com {d.Profissional} {d.Data.ToString("dddd, dd/MM", ptBr)}, às {d.Inicio.ToString("HH:mm", ptBr)}.",
        };
        if (d.PrimeiraVez)
        {
            linhas.Add(d.Convenio is { } c
                ? $"Como é a primeira vez, chegue 15 minutos antes, com documento com foto e a carteirinha do {c}."
                : "Como é a primeira vez, chegue 15 minutos antes, com documento com foto.");
        }
        else if (d.Convenio is { } c)
        {
            linhas.Add($"Traga a carteirinha do {c}.");
        }

        if (d.Preparo is { Length: > 0 } preparo)
        {
            linhas.Add($"Preparo: {preparo}");
        }

        var autorizacao = d.Autorizacao switch
        {
            EstadoDaAutorizacaoPrevia.APedir => "Este atendimento precisa de autorização do convênio: confirme que há pedido médico e peça uma foto dele.",
            EstadoDaAutorizacaoPrevia.Aguardando => "A autorização do convênio já foi pedida: avisamos quando sair.",
            EstadoDaAutorizacaoPrevia.Negada => "O convênio negou a autorização: explique as saídas (particular, novo pedido médico ou remarcar).",
            EstadoDaAutorizacaoPrevia.VenceAntesDoDia => "A autorização vence antes do dia: ela será pedida de novo.",
            _ => null,
        };
        if (autorizacao is not null)
        {
            linhas.Add(autorizacao);
        }

        if (d.ACompletar.Count > 0)
        {
            linhas.Add($"Aproveite para completar a ficha: {Juntar(d.ACompletar)}.");
        }

        return linhas;
    }

    /// <summary>
    /// O que falta na ficha para pedir na ligação: CPF, nascimento, um celular e a autorização para receber mensagens pelo
    /// WhatsApp (é o que deixa a confirmação automática pronta para quando a clínica ligar o WhatsApp).
    /// </summary>
    public static IReadOnlyList<string> ACompletar(bool temCpf, bool temNascimento, string? telefone, string? outroTelefone, bool consenteWhatsApp)
    {
        var faltam = new List<string>();
        if (!temCpf)
        {
            faltam.Add("CPF");
        }

        if (!temNascimento)
        {
            faltam.Add("data de nascimento");
        }

        var celular = TelefoneCelular.EhCelular(telefone) || TelefoneCelular.EhCelular(outroTelefone);
        if (!celular)
        {
            faltam.Add("um celular");
        }

        if (!consenteWhatsApp)
        {
            faltam.Add("se aceita receber a confirmação pelo WhatsApp");
        }

        return faltam;
    }

    public static string Rotulo(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuRemarcar => "Pediu para remarcar",
        EstadoDaConfirmacao.ALigar => "A ligar",
        EstadoDaConfirmacao.LigarDeNovo => "Ligar de novo",
        EstadoDaConfirmacao.Aguardando => "Tentar mais tarde",
        EstadoDaConfirmacao.SemContato => "Sem contato",
        EstadoDaConfirmacao.Confirmado => "Confirmado",
        EstadoDaConfirmacao.Desmarcou => "Desmarcou",
        _ => "Já passou",
    };

    public static string Tom(EstadoDaConfirmacao e) => e switch
    {
        EstadoDaConfirmacao.PediuRemarcar => "atencao",
        EstadoDaConfirmacao.LigarDeNovo => "atencao",
        EstadoDaConfirmacao.SemContato => "erro",
        EstadoDaConfirmacao.Confirmado => "sucesso",
        EstadoDaConfirmacao.Aguardando => "info",
        _ => string.Empty,
    };

    private static string Juntar(IReadOnlyList<string> itens) =>
        itens.Count == 1 ? itens[0] : string.Join(", ", itens.Take(itens.Count - 1)) + " e " + itens[^1];
}
