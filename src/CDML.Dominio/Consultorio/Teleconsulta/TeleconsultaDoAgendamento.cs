using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio.Teleconsulta;

/// <summary>
/// v115: o horário é teleconsulta (docs/decisoes/teleconsulta.md). Uma linha por agendamento, só com o que a sala precisa: se está
/// valendo, o link de outra ferramenta (quando a clínica usa o "link externo"), o aceite do paciente e a sala aberta. Nenhum dado
/// clínico e nenhum dado do paciente: o nome da sala é aleatório. A consulta NÃO é gravada: não há campo, arquivo nem rotina de
/// gravação. Desmarcar não apaga a linha (o aceite fica como trilha); marcar de novo volta a valer.
/// </summary>
public sealed class TeleconsultaDoAgendamento
{
    public const int LinkMaximo = 500;
    public const int SalaMaxima = 100;
    public const int VersaoMaxima = 20;

    private TeleconsultaDoAgendamento()
    {
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    /// <summary>O horário é teleconsulta agora (desmarcado: falso; a linha fica pelo aceite).</summary>
    public bool Ativa { get; private set; }

    public DateTimeOffset MarcadaEm { get; private set; }

    /// <summary>O link de outra ferramenta de vídeo, colado pela clínica (só no adaptador "link externo"). Sempre https.</summary>
    public string? LinkExterno { get; private set; }

    /// <summary>Quando o paciente aceitou a teleconsulta no portal (nulo: ainda não aceitou; sem aceite, ele não entra).</summary>
    public DateTimeOffset? AceiteEm { get; private set; }

    /// <summary>A versão do texto que o paciente aceitou (<see cref="RegrasDaTeleconsulta.VersaoDoAceite"/>).</summary>
    public string? VersaoDoAceite { get; private set; }

    /// <summary>A sala aberta: o identificador que o servidor de vídeo usa (aleatório, sem dado de ninguém). Nulo: nenhuma aberta.</summary>
    public string? Sala { get; private set; }

    public DateTimeOffset? SalaAbertaEm { get; private set; }

    public DateTimeOffset? SalaEncerradaEm { get; private set; }

    /// <summary>O paciente aceitou o texto que vale HOJE (a versão de <see cref="RegrasDaTeleconsulta.VersaoDoAceite"/>).</summary>
    public bool Aceita => AceiteEm is not null && VersaoDoAceite == RegrasDaTeleconsulta.VersaoDoAceite;

    /// <summary>Quando aceitou o texto que vale; nulo se não aceitou ou aceitou uma versão antiga.</summary>
    public DateTimeOffset? AceiteValendoEm => Aceita ? AceiteEm : null;

    public bool SalaAberta => Sala is not null && SalaEncerradaEm is null;

    public static TeleconsultaDoAgendamento Marcar(Guid agendamentoId, DateTimeOffset agora)
    {
        if (agendamentoId == Guid.Empty) throw new RegraVioladaException("Escolha o horário.", "agendamento");
        return new TeleconsultaDoAgendamento { Id = Guid.NewGuid(), AgendamentoId = agendamentoId, Ativa = true, MarcadaEm = agora };
    }

    /// <summary>Volta a ser teleconsulta (depois de desmarcada). O aceite anterior continua valendo: o texto é o mesmo.</summary>
    public void Reativar(DateTimeOffset agora)
    {
        if (Ativa) return;
        Ativa = true;
        MarcadaEm = agora;
    }

    /// <summary>Deixa de ser teleconsulta: a sala aberta é encerrada junto (nenhum link volta a sair).</summary>
    public void Desmarcar(DateTimeOffset agora)
    {
        Ativa = false;
        EncerrarSala(agora);
    }

    /// <summary>O link de outra ferramenta (https, até 500 letras). Vazio tira o link.</summary>
    public void InformarLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            LinkExterno = null;
            return;
        }

        LinkExterno = RegrasDaTeleconsulta.LinkValido(link)
            ?? throw new RegraVioladaException("Cole o link completo da sala, começando com https://.", "link");
    }

    /// <summary>O paciente aceita o texto que vale (uma vez; aceitar de novo não muda a data; o aceite de versão antiga é refeito).</summary>
    public void Aceitar(DateTimeOffset agora)
    {
        if (!Ativa) throw new RegraVioladaException("Esta consulta não é mais teleconsulta. Fale com a recepção.", "consulta");
        if (Aceita) return;
        AceiteEm = agora;
        VersaoDoAceite = RegrasDaTeleconsulta.VersaoDoAceite;
    }

    /// <summary>Guarda a sala que o servidor de vídeo devolveu. A mesma sala serve ao médico e ao paciente até ser encerrada.</summary>
    public void AbrirSala(string sala, DateTimeOffset agora)
    {
        if (!Ativa) throw new RegraVioladaException("Esta consulta não é mais teleconsulta.", "sala");
        if (string.IsNullOrWhiteSpace(sala) || sala.Length > SalaMaxima) throw new RegraVioladaException("O servidor de vídeo devolveu uma sala inválida.", "sala");
        if (SalaAberta && Sala == sala) return;
        Sala = sala;
        SalaAbertaEm = agora;
        SalaEncerradaEm = null;
    }

    /// <summary>
    /// O horário mudou (remarcado, cancelado, falta): a sala do horário antigo deixa de ser entregue e a próxima abertura cria outra,
    /// com outro nome (v115, revisão: remarcar mantinha a mesma sala). Não é o "encerrada pelo profissional": o paciente entra de novo
    /// no horário novo. Verdadeiro se havia sala.
    /// </summary>
    public bool TrocarSala()
    {
        if (Sala is null) return false;
        Sala = null;
        SalaAbertaEm = null;
        SalaEncerradaEm = null;
        return true;
    }

    /// <summary>Encerra a sala: o sistema não entrega mais o link. Abrir de novo cria outra sala, com outro nome.</summary>
    public void EncerrarSala(DateTimeOffset agora)
    {
        if (!SalaAberta) return;
        SalaEncerradaEm = agora;
    }
}
