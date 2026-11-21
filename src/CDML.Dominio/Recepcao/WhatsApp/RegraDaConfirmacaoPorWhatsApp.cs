using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Por que um horário não recebe a confirmação por WhatsApp. A tela da recepção mostra o motivo, para ela ligar.</summary>
public enum MotivoSemWhatsApp
{
    /// <summary>Recebe.</summary>
    Nenhum = 0,

    /// <summary>A recepção já confirmou (por telefone, no balcão): não se pergunta de novo.</summary>
    JaConfirmado = 1,

    /// <summary>Cancelado, faltou ou já chegou.</summary>
    NaoEstaAberto = 2,

    /// <summary>O paciente não consentiu contato por WhatsApp (ficha da recepção).</summary>
    SemConsentimento = 3,

    /// <summary>Sem telefone, ou o telefone não é celular brasileiro válido.</summary>
    SemCelular = 4
}

/// <summary>
/// A regra de quem recebe a confirmação por WhatsApp e quando, num lugar só (com teste). Envia-se no DIA ÚTIL ANTERIOR ao
/// horário, a partir da hora configurada pela clínica e antes de <see cref="HoraLimite"/> (ninguém recebe mensagem da clínica
/// à noite). Num dia útil D, vão as confirmações de todos os horários depois de D até o próximo dia útil, inclusive: na
/// sexta vão as de sábado, domingo e segunda; na véspera de feriado, as do feriado e do dia útil seguinte. Em dia não útil
/// nada sai.
/// </summary>
public static class RegraDaConfirmacaoPorWhatsApp
{
    /// <summary>Depois desta hora nada sai no dia (as que faltaram não saem mais: a recepção liga).</summary>
    public static readonly TimeOnly HoraLimite = new(20, 0);

    public static readonly TimeOnly HoraMaisCedo = new(7, 0);

    /// <summary>Os dias cujos horários recebem a confirmação hoje; nulo se hoje não é dia útil.</summary>
    public static (DateOnly De, DateOnly Ate)? DiasAConfirmar(DateOnly hoje, Func<DateOnly, bool> ehDiaUtil, Func<DateOnly, DateOnly> proximoDiaUtil)
    {
        ArgumentNullException.ThrowIfNull(ehDiaUtil);
        ArgumentNullException.ThrowIfNull(proximoDiaUtil);
        if (!ehDiaUtil(hoje))
        {
            return null;
        }

        var amanha = hoje.AddDays(1);
        return (amanha, proximoDiaUtil(amanha));
    }

    /// <summary>Agora está entre a hora configurada e a hora limite.</summary>
    public static bool NaJanela(TimeOnly agora, TimeOnly horaDoEnvio) => agora >= horaDoEnvio && agora < HoraLimite;

    public static MotivoSemWhatsApp QuemRecebe(SituacaoDoAgendamento situacao, bool consenteWhatsApp, string? telefone) => situacao switch
    {
        SituacaoDoAgendamento.Confirmado => MotivoSemWhatsApp.JaConfirmado,
        not SituacaoDoAgendamento.Agendado => MotivoSemWhatsApp.NaoEstaAberto,
        _ when !consenteWhatsApp => MotivoSemWhatsApp.SemConsentimento,
        _ when !TelefoneCelular.EhCelular(telefone) => MotivoSemWhatsApp.SemCelular,
        _ => MotivoSemWhatsApp.Nenhum,
    };

    public static string Rotulo(MotivoSemWhatsApp m) => m switch
    {
        MotivoSemWhatsApp.JaConfirmado => "Já confirmado pela recepção",
        MotivoSemWhatsApp.NaoEstaAberto => "Horário não está mais aberto",
        MotivoSemWhatsApp.SemConsentimento => "Sem consentimento para WhatsApp",
        MotivoSemWhatsApp.SemCelular => "Sem celular válido no cadastro",
        _ => "Recebe",
    };

    /// <summary>As horas de antecedência que a clínica pode escolher (dono, 21/11: "24h antes, configurável").</summary>
    public const int AntecedenciaMinima = 2;

    public const int AntecedenciaMaxima = 72;

    /// <summary>
    /// Pela antecedência (a clínica escolhe "N horas antes"): sai quando faltam N horas ou menos para o horário, e ainda não passou.
    /// Respeita o horário de mandar mensagem (7h às 20h): fora dele espera a manhã seguinte, nunca à noite. Nunca reenvia (a chave).
    /// </summary>
    public static bool NaAntecedencia(DateTime agoraNaClinica, DateOnly data, TimeOnly inicio, int horas)
    {
        if (!NoHorarioDeMensagem(TimeOnly.FromDateTime(agoraNaClinica))) return false;
        var consulta = data.ToDateTime(inicio);
        return consulta > agoraNaClinica && consulta - agoraNaClinica <= TimeSpan.FromHours(horas);
    }

    /// <summary>Ninguém recebe mensagem da clínica antes das 7h nem depois das 20h.</summary>
    public static bool NoHorarioDeMensagem(TimeOnly agora) => agora >= HoraMaisCedo && agora < HoraLimite;

    public static void ConferirAntecedencia(int? horas)
    {
        if (horas is { } h && (h < AntecedenciaMinima || h > AntecedenciaMaxima))
        {
            throw new RegraVioladaException($"Escolha entre {AntecedenciaMinima} e {AntecedenciaMaxima} horas antes da consulta.", "horasDeAntecedencia");
        }
    }

    /// <summary>A chave do envio: o agendamento E o horário. Remarcar gera outra chave (confirmação nova do horário novo).</summary>
    public static string Chave(Guid agendamentoId, DateOnly data, TimeOnly hora) =>
        string.Create(CultureInfo.InvariantCulture, $"conf-{agendamentoId:N}-{data:yyyyMMdd}{hora:HHmm}");

    /// <summary>Só o primeiro nome (do nome social, quando há): a mensagem leva o mínimo.</summary>
    public static string PrimeiroNome(string nome)
    {
        var limpo = (nome ?? string.Empty).Trim();
        var espaco = limpo.IndexOf(' ', StringComparison.Ordinal);
        return espaco < 0 ? limpo : limpo[..espaco];
    }

    /// <summary>A hora do envio que a clínica escolhe: entre 7h e 19h, de meia em meia hora.</summary>
    public static void ConferirHora(TimeOnly hora)
    {
        if (hora < HoraMaisCedo || hora > HoraLimite.AddHours(-1) || hora.Minute % 30 != 0 || hora.Second != 0)
        {
            throw new RegraVioladaException("Escolha uma hora entre 07:00 e 19:00, em hora cheia ou meia hora.", "hora");
        }
    }
}

/// <summary>
/// O que a clínica decide sobre o WhatsApp (uma linha só). As credenciais NÃO moram aqui: são do servidor (variáveis de
/// ambiente). Nasce desligado: nada sai ao paciente sem a clínica ligar, na tela Integrações, com a trilha de quem ligou.
/// </summary>
public sealed class ConfiguracaoDoWhatsApp
{
    public static readonly Guid IdUnico = new("5f1d3b2a-7c4e-4a8b-9e21-0c6d8f4a1b37");

    private ConfiguracaoDoWhatsApp()
    {
        AlteradaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>A confirmação automática no dia útil anterior.</summary>
    public bool ConfirmacaoLigada { get; private set; }

    public TimeOnly HoraDaConfirmacao { get; private set; }

    /// <summary>A oferta de vaga da lista de espera por WhatsApp.</summary>
    public bool OfertaDeVagaLigada { get; private set; }

    /// <summary>
    /// Confirmação "N horas antes" da consulta (dono, 21/11/2026: "24h antes, a clínica define quantas horas"). Nula: o jeito de
    /// antes (no dia útil anterior, a partir da <see cref="HoraDaConfirmacao"/>).
    /// </summary>
    public int? HorasDeAntecedencia { get; private set; }

    public DateTimeOffset? AlteradaEm { get; private set; }

    public string AlteradaPorNome { get; private set; }

    public void DefinirAntecedencia(int? horas, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        RegraDaConfirmacaoPorWhatsApp.ConferirAntecedencia(horas);
        HorasDeAntecedencia = horas;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }

    public static ConfiguracaoDoWhatsApp Padrao() => new() { Id = IdUnico, HoraDaConfirmacao = new TimeOnly(10, 0) };

    public void Definir(bool confirmacaoLigada, TimeOnly hora, bool ofertaDeVagaLigada, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        RegraDaConfirmacaoPorWhatsApp.ConferirHora(hora);
        ConfirmacaoLigada = confirmacaoLigada;
        HoraDaConfirmacao = hora;
        OfertaDeVagaLigada = ofertaDeVagaLigada;
        AlteradaEm = agora;
        AlteradaPorNome = autor.Nome;
    }
}
