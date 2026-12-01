using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Por onde a recepção falou com o paciente.</summary>
public enum MeioDoContato
{
    Telefone = 1,
    WhatsApp = 2,
    Presencial = 3,
    Email = 4,
    Outro = 9
}

/// <summary>No que deu a tentativa de contato.</summary>
public enum ResultadoDoContato
{
    NaoAtendeu = 1,
    DeixouRecado = 2,

    /// <summary>O paciente confirmou: o agendamento fica confirmado no mesmo salvamento.</summary>
    Confirmou = 3,

    PediuParaRemarcar = 4,
    VaiCancelar = 5,
    NumeroErrado = 6,

    /// <summary>A recepção avisou o paciente de uma mudança do dia (o profissional vai atrasar, não vem, sai mais cedo).</summary>
    Avisado = 7,

    /// <summary>v100: a recepção abriu o WhatsApp do balcão (wa.me) com a mensagem pronta. O sistema não sabe se foi enviada.</summary>
    MensagemAberta = 8,

    Outro = 9
}

/// <summary>
/// Uma tentativa de contato sobre um agendamento ("liguei, não atendeu", "confirmado por telefone", "pediu para remarcar"),
/// com quem registrou e quando. Só se acrescenta: nunca se altera nem se apaga. A observação é administrativa, nunca clínica.
/// </summary>
public sealed class ContatoDoAgendamento
{
    public const int ObservacaoMaxima = 200;

    private ContatoDoAgendamento()
    {
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    public MeioDoContato Meio { get; private set; }

    public ResultadoDoContato Resultado { get; private set; }

    public string? Observacao { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public static ContatoDoAgendamento Registrar(Agendamento agendamento, MeioDoContato meio, ResultadoDoContato resultado, string? observacao, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        if (!agendamento.Aberto)
        {
            throw new RegraVioladaException("Só se registra contato de horário ainda por acontecer (agendado ou confirmado).", "situacao");
        }

        if (!Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha por onde foi o contato.", "meio");
        }

        if (!Enum.IsDefined(resultado))
        {
            throw new RegraVioladaException("Escolha no que deu o contato.", "resultado");
        }

        var o = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
        if (o?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres: resuma (e nunca escreva dado clínico aqui).", "observacao");
        }

        if (resultado == ResultadoDoContato.Outro && o is null)
        {
            throw new RegraVioladaException("Em \"outro\", diga em poucas palavras o que aconteceu.", "observacao");
        }

        return new ContatoDoAgendamento
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, Meio = meio, Resultado = resultado, Observacao = o, RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
    }

    public static string Rotulo(ResultadoDoContato r) => r switch
    {
        ResultadoDoContato.NaoAtendeu => "Não atendeu",
        ResultadoDoContato.DeixouRecado => "Deixou recado",
        ResultadoDoContato.Confirmou => "Confirmou",
        ResultadoDoContato.PediuParaRemarcar => "Pediu para remarcar",
        ResultadoDoContato.VaiCancelar => "Vai cancelar",
        ResultadoDoContato.NumeroErrado => "Número errado",
        ResultadoDoContato.Avisado => "Avisado da mudança",
        ResultadoDoContato.MensagemAberta => "Mensagem pelo WhatsApp",
        _ => "Outro",
    };

    public static string Rotulo(MeioDoContato m) => m switch
    {
        MeioDoContato.Telefone => "Telefone",
        MeioDoContato.WhatsApp => "WhatsApp",
        MeioDoContato.Presencial => "Pessoalmente",
        MeioDoContato.Email => "E-mail",
        _ => "Outro meio",
    };
}
