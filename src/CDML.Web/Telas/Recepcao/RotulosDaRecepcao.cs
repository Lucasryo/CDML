using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// Como a recepção escreve cada estado: vocabulário da tela, não regra (QUAL é a situação vem do motor). Um lugar só, para o
/// mesmo estado ter o mesmo nome e o mesmo tom na recepção do dia, na agenda, na ficha e na "Minha agenda".
/// </summary>
public static class RotulosDaRecepcao
{
    /// <summary>O apoio do cartão ou da assistência sem ANS no campo de convênio (v92): é particular pela tabela dele.</summary>
    public const string ApoioDoConvenioSemAns = "Particular pela tabela dele · paga no balcão";

    /// <summary>O campo "Convênio" / "Vai por" de toda a recepção: Particular primeiro, depois os convênios (o sem ANS diz que paga no balcão).</summary>
    public static List<OpcaoDeEscolha> EscolhaDoConvenio(IEnumerable<ConvenioDaRecepcao> convenios) =>
        [new("particular", "Particular", Apoio: "Paga no balcão"),
         .. convenios.Select(c => new OpcaoDeEscolha(c.ConvenioId.ToString(), c.Nome, Apoio: c.EhOperadoraAns ? null : ApoioDoConvenioSemAns, Grupo: "Convênios"))];

    public static string De(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Agendado => "Sem confirmação",
        SituacaoDoAgendamento.Chegou => "Na recepção",
        _ => Agendamento.Rotulo(s),
    };

    public static string Tom(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Confirmado => "contorno",
        SituacaoDoAgendamento.Chegou => "atencao",
        SituacaoDoAgendamento.EmAtendimento => "info",
        SituacaoDoAgendamento.Atendido => "sucesso",
        SituacaoDoAgendamento.Faltou => "erro",
        _ => string.Empty,
    };

    /// <summary>A chave do ponto de cor na agenda (data-situacao).</summary>
    public static string Chave(SituacaoDoAgendamento s) => s switch
    {
        SituacaoDoAgendamento.Agendado => "agendado",
        SituacaoDoAgendamento.Confirmado => "confirmado",
        SituacaoDoAgendamento.Chegou => "chegou",
        SituacaoDoAgendamento.EmAtendimento => "em-atendimento",
        SituacaoDoAgendamento.Atendido => "atendido",
        SituacaoDoAgendamento.Faltou => "faltou",
        _ => "cancelado",
    };

    public static string Tipo(TipoDeAgendamento t) => Agendamento.Rotulo(t);

    /// <summary>
    /// v122: o atendimento gravado, para a linha da lista: o nome do tipo ("USG Gestação inicial") ou, sem tipo, o tipo genérico
    /// ("Exame"). É o que a recepção confere depois de uma troca.
    /// </summary>
    public static string Atendimento(AgendamentoNaTela a) => a.Atendimento is { Length: > 0 } nome ? nome : Tipo(a.Tipo);

    /// <summary>
    /// v122: o "Tipo" do detalhe: "Exame · USG Gestação inicial"; sem tipo de atendimento (ou com o mesmo nome), só "Exame". Quando o
    /// nome já começa pela natureza ("Consulta de Clínica Geral"), fica só o nome, sem repetir a palavra (revisão do Design, 17/12).
    /// </summary>
    public static string TipoComAtendimento(AgendamentoNaTela a)
    {
        var tipo = Tipo(a.Tipo);
        if (a.Atendimento is not { Length: > 0 } bruto || bruto.Trim() is not { Length: > 0 } nome) return tipo;
        return ComecaPela(nome, tipo) ? nome : $"{tipo} · {nome}";
    }

    /// <summary>"Consulta de X" começa por "Consulta"; "Consultório" não (a palavra inteira, sem caixa).</summary>
    private static bool ComecaPela(string nome, string palavra) =>
        nome.StartsWith(palavra, StringComparison.CurrentCultureIgnoreCase)
        && (nome.Length == palavra.Length || !char.IsLetterOrDigit(nome[palavra.Length]));

    /// <summary>A linha de apoio do paciente: por onde vai (particular, o convênio ou, v114, o nome da assistência sem ANS) e o encaixe.</summary>
    public static string Pagador(AgendamentoNaTela a) => VaiPorNaTela.Nome(a) + (a.Encaixe ? " · encaixe" : string.Empty) + (a.SemHorario ? " · sem horário" : string.Empty);

    /// <summary>
    /// O selo do pagamento do particular, igual na Agenda, na Recepção do dia, no Meu dia e na ficha (dono, 20/11/2026): "Pago · PIX"
    /// ou "A receber R$ X" à vista, sem abrir. Quem chegou (ou foi atendido) sem pagar continua "A receber R$ X", em atenção (a mesma
    /// palavra do botão Receber; recepção simples, dono, 26/11/2026); quem saiu sem pagar,
    /// "Saiu sem pagar". Convênio, cancelado e falta não levam selo (a conta prevista deles já foi cancelada). v104: o importado sem
    /// tipo, sem conta, é "A receber · escolher o tipo" (o preço só sai do tipo).
    /// </summary>
    public static (string Texto, string Tom)? Pagamento(AgendamentoNaTela a) =>
        a.ADevolver is { } d && !a.ExtraAReceber ? ($"Devolver {Formato.Dinheiro(d)}", "atencao")   // v114: vale também quando o atendimento passou ao convênio
        : !a.Particular || a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou ? null
        : a.ExtraAReceber ? ("Extra a receber", "atencao")
        : a.Pago ? (a.FormaPaga is { Length: > 0 } forma ? $"Pago · {char.ToUpperInvariant(forma[0])}{forma[1..]}" : "Pago", "sucesso")
        : a.Pacote is { } pacote ? (pacote, a.PacoteAcabando ? "atencao" : "sucesso")   // B55: coberto por pacote; acabando ou vencendo, em atenção (dono, 25/11)
        : a.SemValor && a.SemTipo && a.SaiuEm is null ? (EscolherOTipo, "atencao")
        : a.Aberto ? (a.ValorAReceber is { } v ? $"A receber {Formato.Dinheiro(v)}" : "A receber", "")
        : a.SaiuEm is not null ? (a.ValorAReceber is { } s ? $"Saiu sem pagar {Formato.Dinheiro(s)}" : "Saiu sem pagar", "erro")
        : (a.ValorAReceber is { } c ? $"A receber {Formato.Dinheiro(c)}" : "A receber", "atencao");

    /// <summary>
    /// Q5 (v117): o aviso de "Cancelar o horário" quando o atendimento já foi pago (o mesmo na Agenda e na Recepção do dia). Nulo: nada
    /// recebido. Só cancelar deixa todo o recebido em "Devolver" (a conta guarda a pendência; Entradas e saídas avisa).
    /// </summary>
    public static string? AvisoDoCancelarPago(AgendamentoNaTela a, bool podeEstornar)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (a.ValorRecebido is not { } recebido || recebido <= 0m) return null;
        var forma = a.FormaPaga is { Length: > 0 } fp ? $" ({fp})" : string.Empty;
        var acao = a.RecebimentoId is null ? "Ao cancelar, o valor fica em Devolver, nas Entradas e saídas."
            : podeEstornar ? $"\"Cancelar e devolver\" devolve agora, com o mesmo motivo; \"Só cancelar\" deixa os {Formato.Dinheiro(recebido)} em Devolver."
            : $"\"Cancelar e pedir a devolução\" manda o pedido ao financeiro, com o mesmo motivo; \"Só cancelar\" deixa os {Formato.Dinheiro(recebido)} em Devolver.";
        return $"Já recebido {Formato.Dinheiro(recebido)}{forma}: devolva ao paciente (ou peça a devolução). {acao}";
    }

    /// <summary>v104: o selo do particular sem tipo e sem conta.</summary>
    public const string EscolherOTipo = "A receber · escolher o tipo";

    /// <summary>Chegou (ou foi atendido) e ainda não pagou: o alerta de cobrar do dia.</summary>
    public static bool ACobrar(AgendamentoNaTela a) =>
        a.Particular && !a.Pago && a.Pacote is null && !a.Aberto && a.Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);

    /// <summary>A etapa em palavras, ao lado da barra de passos (com o horário de cada marco e a espera de quem aguarda).</summary>
    public static string Etapa(AgendamentoNaTela a, DateTimeOffset agora) => a.Situacao switch
    {
        SituacaoDoAgendamento.Agendado => "Agendado, sem confirmação",
        SituacaoDoAgendamento.Confirmado => "Confirmado",
        SituacaoDoAgendamento.Chegou when a.ChegouEm is { } c && a.ChamadoEm is { } ch => $"Chamado às {Formato.Hora(ch)} · espera {Minutos(agora - c)}",
        SituacaoDoAgendamento.Chegou when a.ChegouEm is { } c => $"Chegou às {Formato.Hora(c)} · espera {Minutos(agora - c)}",
        SituacaoDoAgendamento.EmAtendimento when a.AtendimentoIniciadoEm is { } i => $"Em atendimento desde {Formato.Hora(i)}",
        SituacaoDoAgendamento.Atendido when a.SaiuEm is { } saiu => $"Saiu às {Formato.Hora(saiu)}",
        SituacaoDoAgendamento.Atendido when a.AtendidoEm is { } f => $"Atendido às {Formato.Hora(f)}",
        SituacaoDoAgendamento.Faltou => "Não veio",
        SituacaoDoAgendamento.Cancelado => "Cancelado",
        _ => De(a.Situacao),
    };

    /// <summary>O que a recepção vê do faturamento: enviada ou pendente. Nunca valor.</summary>
    public static string? Guia(AgendamentoNaTela a) => a.Guia switch
    {
        GuiaDoAtendimento.Enviada => "Guia enviada ao faturamento",
        GuiaDoAtendimento.Pendente => "Guia pendente para o faturamento",
        _ => null,
    };

    /// <summary>O selo da prioridade legal: os motivos, curtos ("80+ · Gestante"); nulo sem prioridade.</summary>
    public static string? Prioridade(AgendamentoNaTela a) =>
        a.Prioridade == NivelDePrioridade.Comum || a.MotivosDaPrioridade is not { Count: > 0 } m ? null : string.Join(" · ", m.Select(Curto));

    private static string Curto(string motivo) => motivo switch
    {
        "Pessoa com deficiência" => "PcD",
        "Mobilidade reduzida" => "Mobilidade",
        "Criança de colo" => "Colo",
        _ => motivo,
    };

    /// <summary>A etapa de quem espera, com o alerta suave: a espera e, passado o limite, "espera longa".</summary>
    public static bool EsperaLonga(AgendamentoNaTela a, DateTimeOffset agora, int limite) =>
        a.Situacao == SituacaoDoAgendamento.Chegou && a.ChegouEm is { } c && RegrasDaFila.PassouDoLimite(c, agora, limite);

    /// <summary>"Atrasado 25 min" para quem não chegou e passou da tolerância; nulo senão.</summary>
    public static string? Atraso(AgendamentoNaTela a, DateTimeOffset agora, int tolerancia) =>
        RegrasDaFila.MinutosDeAtraso(a.Data, a.Inicio, a.Aberto, a.SemHorario, agora.DateTime, tolerancia) is { } m ? $"Atrasado {Minutos(TimeSpan.FromMinutes(m))}" : null;

    /// <summary>O horário na fila: o marcado, ou "sem horário" (por ordem de chegada).</summary>
    public static string HorarioNaFila(AgendamentoNaTela a) => a.SemHorario ? "—" : Hora(a.Inicio);

    public static string Minutos(TimeSpan t)
    {
        var m = Math.Max(0, (int)t.TotalMinutes);
        return m < 60 ? $"{m} min" : $"{m / 60} h {m % 60:D2} min";
    }

    public static string Hora(TimeOnly h) => h.ToString("HH:mm", Formato.PtBr);

    public static string DiaDaSemana(DateOnly d) => d.ToString("ddd, dd/MM", Formato.PtBr).Replace(".", string.Empty, StringComparison.Ordinal);

    public static IReadOnlyList<Opcao> Tipos { get; } =
    [
        new(nameof(TipoDeAgendamento.Consulta), "Consulta"),
        new(nameof(TipoDeAgendamento.Retorno), "Retorno"),
        new(nameof(TipoDeAgendamento.Exame), "Exame"),
        new(nameof(TipoDeAgendamento.Sessao), "Sessão"),
    ];

    public static IReadOnlyList<Opcao> Sexos { get; } =
    [
        new(nameof(SexoDoPaciente.NaoInformado), "Não informado"),
        new(nameof(SexoDoPaciente.Feminino), "Feminino"),
        new(nameof(SexoDoPaciente.Masculino), "Masculino"),
    ];

    /// <summary>
    /// U5 (teste de uso 01/12): na lista do dia, só um "Chegou" é botão cheio (uma ação principal por vista): o de quem ainda
    /// não chegou e está mais perto da hora de agora, a de agora ou a próxima; empate, o mais cedo. Sem horário conta como
    /// agora. Os outros ficam em contorno. Nulo se ninguém pode chegar.
    /// </summary>
    public static Guid? ChegadaEmDestaque(IEnumerable<AgendamentoNaTela> itens, TimeOnly agora, Func<AgendamentoNaTela, bool> podeChegar)
    {
        ArgumentNullException.ThrowIfNull(itens);
        ArgumentNullException.ThrowIfNull(podeChegar);
        return itens.Where(podeChegar)
            .OrderBy(a => a.SemHorario ? 0d : Math.Abs((a.Inicio.ToTimeSpan() - agora.ToTimeSpan()).TotalMinutes))
            .ThenBy(a => a.Inicio)
            .Select(a => (Guid?)a.AgendamentoId)
            .FirstOrDefault();
    }

    /// <summary>
    /// D1 (teste de uso, 01/12/2026): o que o fim do Remarcar diz do horário antigo. "Ficou livre" só quando a regra dos livres
    /// confirma (<paramref name="livre"/>: o horário está entre os que se oferecem). O encaixe posto por cima de outro paciente não
    /// libera nada: o outro continua ali. Sem a conferência (a leitura falhou), não afirma nada.
    /// </summary>
    public static (string Titulo, string Detalhe, bool Ok) HorarioAntigo(bool? livre, bool eraEncaixe, string quando) => livre switch
    {
        true => ("O horário antigo ficou livre", quando, true),
        false when eraEncaixe => ("O horário antigo não ficou livre", $"{quando}: era encaixe, o outro paciente continua nele", false),
        false => ("O horário antigo não ficou livre", $"{quando}: não está entre os livres agora (outro paciente, um bloqueio ou já passou)", false),
        null => ("O horário antigo não foi conferido", $"{quando}: veja na agenda se ficou livre", false),
    };
}
