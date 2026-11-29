using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>O que foi gravado do pedido de autorização prévia (a pendência "a pedir" não tem registro: nasce da regra).</summary>
public enum SituacaoDoPedidoDeAutorizacao
{
    /// <summary>Pedida ao convênio (portal, telefone, e-mail); aguarda a resposta.</summary>
    Pedida = 1,

    /// <summary>O convênio autorizou: senha, data e validade. É o que vai na guia.</summary>
    Autorizada = 2,

    /// <summary>O convênio negou, com o motivo. Pode ser pedida de novo (outro pedido médico, recurso).</summary>
    Negada = 3
}

/// <summary>
/// Em que pé está a autorização prévia de um horário, como a recepção trabalha. A ordem é a da urgência: primeiro o que
/// ninguém pediu, por último o que já está autorizado.
/// </summary>
public enum EstadoDaAutorizacaoPrevia
{
    APedir = 1,
    Negada = 2,
    VenceAntesDoDia = 3,
    Aguardando = 4,
    Autorizada = 5
}

/// <summary>
/// A autorização prévia do convênio para um horário marcado: a recepção pede, registra a resposta (senha, data, validade ou
/// o motivo da negativa) e, quando o atendimento vira guia, o faturamento recebe a mesma senha no rascunho (um dado, um lugar).
/// Quem decide se o horário precisa de autorização é o cadastro do convênio (<see cref="ConvenioDeFaturamento.ExigeAutorizacaoPara"/>),
/// nunca o código. Nada se apaga: cada passo fica na trilha.
/// </summary>
public sealed class AutorizacaoDoAgendamento
{
    public const int ProtocoloMaximo = 40;
    public const int SenhaMaxima = 20;
    public const int MotivoMaximo = 300;

    private AutorizacaoDoAgendamento()
    {
        PedidaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AgendamentoId { get; private set; }

    /// <summary>O convênio para o qual foi pedida (se o paciente trocar de convênio, esta não vale mais).</summary>
    public Guid ConvenioId { get; private set; }

    /// <summary>"Juntar convênios" (v95): o que era do convênio que sai passa ao que fica. Verdadeiro se mudou.</summary>
    public bool JuntarConvenio(Guid sai, Guid fica)
    {
        if (ConvenioId != sai) return false;
        ConvenioId = fica;
        return true;
    }

    /// <summary>O código TUSS do que foi pedido (nulo quando o convênio pede autorização para tudo e o horário não tem código).</summary>
    public string? CodigoDoProcedimento { get; private set; }

    public SituacaoDoPedidoDeAutorizacao Situacao { get; private set; }

    /// <summary>O número do pedido no portal do convênio (para cobrar a resposta), quando há.</summary>
    public string? Protocolo { get; private set; }

    public DateTimeOffset PedidaEm { get; private set; }

    public string PedidaPorNome { get; private set; }

    /// <summary>Quantas vezes foi pedida (o pedido de novo, depois de negada, conta).</summary>
    public int Pedidos { get; private set; }

    /// <summary>A senha (ou número) da autorização: dadosAutorizacao/senha na guia.</summary>
    public string? Senha { get; private set; }

    public DateOnly? DataDaAutorizacao { get; private set; }

    public DateOnly? ValidadeDaSenha { get; private set; }

    public string? MotivoDaNegativa { get; private set; }

    public DateTimeOffset? RespondidaEm { get; private set; }

    public string? RespondidaPorNome { get; private set; }

    /// <summary>Registra o pedido feito ao convênio. Só de horário ainda por acontecer, e do convênio do horário.</summary>
    public static AutorizacaoDoAgendamento Pedir(Agendamento agendamento, string? codigoDoProcedimento, string? protocolo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        ConferirHorario(agendamento);
        var a = new AutorizacaoDoAgendamento
        {
            Id = Guid.NewGuid(), AgendamentoId = agendamento.Id, ConvenioId = agendamento.ConvenioId!.Value,
            CodigoDoProcedimento = string.IsNullOrWhiteSpace(codigoDoProcedimento) ? null : Procedimento.LimparCodigo(codigoDoProcedimento),
        };
        a.MarcarPedida(protocolo, autor, agora);
        return a;
    }

    /// <summary>Pede de novo (negada, sem resposta há dias, ou o horário mudou para depois da validade). A resposta anterior sai.</summary>
    public void PedirDeNovo(Agendamento agendamento, string? protocolo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        ConferirHorario(agendamento);
        if (agendamento.ConvenioId != ConvenioId)
        {
            ConvenioId = agendamento.ConvenioId!.Value;
        }

        MarcarPedida(protocolo, autor, agora);
    }

    /// <summary>
    /// O convênio autorizou. Senha e data são obrigatórias (vão na guia); a validade, se veio, não pode terminar antes do dia do
    /// atendimento (a guia seria glosada).
    /// </summary>
    public void Autorizar(Agendamento agendamento, string? senha, DateOnly? dataDaAutorizacao, DateOnly? validade, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        ConferirHorario(agendamento);
        var s = (senha ?? string.Empty).Trim();
        if (s.Length == 0)
        {
            throw new RegraVioladaException("Informe a senha da autorização (está na resposta do convênio).", "senha");
        }

        if (s.Length > SenhaMaxima)
        {
            throw new RegraVioladaException($"A senha passa de {SenhaMaxima} caracteres: confira no portal.", "senha");
        }

        if (dataDaAutorizacao is null)
        {
            throw new RegraVioladaException("Informe a data da autorização (está na resposta do convênio).", "data");
        }

        if (validade is { } v)
        {
            if (v < dataDaAutorizacao)
            {
                throw new RegraVioladaException("A validade não pode ser antes da data da autorização.", "validade");
            }

            if (v < agendamento.Data)
            {
                throw new RegraVioladaException($"A senha vence em {v:dd/MM/yyyy}, antes do atendimento ({agendamento.Data:dd/MM/yyyy}): peça ao convênio uma validade que cubra o dia.", "validade");
            }
        }

        Situacao = SituacaoDoPedidoDeAutorizacao.Autorizada;
        Senha = s;
        DataDaAutorizacao = dataDaAutorizacao;
        ValidadeDaSenha = validade;
        MotivoDaNegativa = null;
        RespondidaEm = agora;
        RespondidaPorNome = autor.Nome;
    }

    /// <summary>O convênio negou: o motivo é obrigatório (a recepção explica ao paciente as saídas).</summary>
    public void Negar(Agendamento agendamento, string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(agendamento);
        ArgumentNullException.ThrowIfNull(autor);
        ConferirHorario(agendamento);
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo da negativa, como o convênio respondeu (falta pedido médico, carência…).", "motivo");
        }

        if (m.Length > MotivoMaximo)
        {
            throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} caracteres: resuma (e nunca escreva dado clínico aqui).", "motivo");
        }

        Situacao = SituacaoDoPedidoDeAutorizacao.Negada;
        MotivoDaNegativa = m;
        Senha = null;
        DataDaAutorizacao = null;
        ValidadeDaSenha = null;
        RespondidaEm = agora;
        RespondidaPorNome = autor.Nome;
    }

    private void MarcarPedida(string? protocolo, Autor autor, DateTimeOffset agora)
    {
        var p = string.IsNullOrWhiteSpace(protocolo) ? null : protocolo.Trim();
        if (p?.Length > ProtocoloMaximo)
        {
            throw new RegraVioladaException($"O protocolo passa de {ProtocoloMaximo} caracteres.", "protocolo");
        }

        Situacao = SituacaoDoPedidoDeAutorizacao.Pedida;
        Protocolo = p;
        PedidaEm = agora;
        PedidaPorNome = autor.Nome;
        Pedidos++;
        Senha = null;
        DataDaAutorizacao = null;
        ValidadeDaSenha = null;
        MotivoDaNegativa = null;
        RespondidaEm = null;
        RespondidaPorNome = null;
    }

    private static void ConferirHorario(Agendamento agendamento)
    {
        if (!agendamento.Aberto)
        {
            throw new RegraVioladaException("A autorização se trabalha antes do atendimento: este horário não está mais agendado.", "situacao");
        }

        if (agendamento.ConvenioId is null)
        {
            throw new RegraVioladaException("Este horário é particular: não há autorização de convênio a pedir.", "convenio");
        }
    }
}

/// <summary>
/// As regras da autorização prévia, num lugar só (a tela, a fila, o aviso do sino e a guia usam estas): quando o horário
/// precisa de autorização, em que pé está, se está perto do dia sem autorização e qual senha vai para a guia.
/// </summary>
public static class RegrasDaAutorizacaoPrevia
{
    /// <summary>A partir de quantos dias antes do atendimento a pendência vira aviso (o convênio costuma levar até 3 dias úteis).</summary>
    public const int DiasDeAlerta = 3;

    /// <summary>Quantos dias à frente a fila olha.</summary>
    public const int DiasAFrente = 30;

    /// <summary>
    /// O código que se pede: o do horário (exame) ou, na consulta e no retorno, o da agenda do profissional — o mesmo que vai
    /// no rascunho da guia.
    /// </summary>
    public static string? CodigoDoHorario(TipoDeAgendamento tipo, string? codigoDoAgendamento, string? codigoDaConsultaDaAgenda) =>
        codigoDoAgendamento ?? (Agendamento.EhConsulta(tipo) ? codigoDaConsultaDaAgenda : null);

    /// <summary>
    /// O horário precisa de autorização? Pelo cadastro do convênio: "sempre", "só nos procedimentos" (a lista de códigos) ou
    /// "nunca". Sem código, só o "sempre" pede.
    /// </summary>
    public static bool Exige(ConvenioDeFaturamento? convenio, string? codigo)
    {
        if (convenio is null)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(codigo) ? convenio.ExigeAutorizacao == ExigenciaDeAutorizacao.Sempre : convenio.ExigeAutorizacaoPara(codigo);
    }

    /// <summary>
    /// Em que pé está: sem registro (ou registro de outro convênio) é "a pedir"; autorizada com a validade antes do dia (o horário
    /// foi remarcado para depois) é "vence antes do dia".
    /// </summary>
    public static EstadoDaAutorizacaoPrevia Estado(AutorizacaoDoAgendamento? registro, Guid? convenioDoHorario, DateOnly dataDoAtendimento)
    {
        if (registro is null || registro.ConvenioId != convenioDoHorario)
        {
            return EstadoDaAutorizacaoPrevia.APedir;
        }

        return registro.Situacao switch
        {
            SituacaoDoPedidoDeAutorizacao.Pedida => EstadoDaAutorizacaoPrevia.Aguardando,
            SituacaoDoPedidoDeAutorizacao.Negada => EstadoDaAutorizacaoPrevia.Negada,
            _ when registro.ValidadeDaSenha is { } v && v < dataDoAtendimento => EstadoDaAutorizacaoPrevia.VenceAntesDoDia,
            _ => EstadoDaAutorizacaoPrevia.Autorizada,
        };
    }

    public static bool PedeAcao(EstadoDaAutorizacaoPrevia estado) => estado != EstadoDaAutorizacaoPrevia.Autorizada;

    /// <summary>Pede ação e o atendimento é daqui a <see cref="DiasDeAlerta"/> dias ou menos: vai para o sino.</summary>
    public static bool Urgente(EstadoDaAutorizacaoPrevia estado, DateOnly dataDoAtendimento, DateOnly hoje) =>
        PedeAcao(estado) && dataDoAtendimento.DayNumber - hoje.DayNumber <= DiasDeAlerta;

    /// <summary>"hoje", "amanhã", "em 5 dias": o prazo é o dia do atendimento.</summary>
    public static string Prazo(DateOnly dataDoAtendimento, DateOnly hoje) => (dataDoAtendimento.DayNumber - hoje.DayNumber) switch
    {
        <= 0 => "hoje",
        1 => "amanhã",
        var n => $"em {n} dias",
    };

    /// <summary>A senha que vai para o rascunho da guia: só a autorizada, do mesmo convênio, que vale no dia do atendimento.</summary>
    public static AutorizacaoDoAgendamento? ParaAGuia(AutorizacaoDoAgendamento? registro, Guid? convenioDoHorario, DateOnly dataDoAtendimento) =>
        Estado(registro, convenioDoHorario, dataDoAtendimento) == EstadoDaAutorizacaoPrevia.Autorizada ? registro : null;

    public static string Rotulo(EstadoDaAutorizacaoPrevia estado) => estado switch
    {
        EstadoDaAutorizacaoPrevia.APedir => "A pedir",
        EstadoDaAutorizacaoPrevia.Aguardando => "Aguardando o convênio",
        EstadoDaAutorizacaoPrevia.Negada => "Negada",
        EstadoDaAutorizacaoPrevia.VenceAntesDoDia => "Vence antes do dia",
        _ => "Autorizada",
    };

    /// <summary>O tom do selo (o texto é o estado; a cor só reforça).</summary>
    public static string Tom(EstadoDaAutorizacaoPrevia estado) => estado switch
    {
        EstadoDaAutorizacaoPrevia.APedir => "atencao",
        EstadoDaAutorizacaoPrevia.Negada or EstadoDaAutorizacaoPrevia.VenceAntesDoDia => "erro",
        EstadoDaAutorizacaoPrevia.Aguardando => "info",
        _ => "sucesso",
    };
}
