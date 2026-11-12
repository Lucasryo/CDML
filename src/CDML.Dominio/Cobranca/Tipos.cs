namespace CDML.Dominio.Cobranca;

/// <summary>Por onde uma etapa da régua fala.</summary>
public enum CanalDeCobranca
{
    /// <summary>E-mail ao próprio devedor, pelo provedor configurado (Resend). Sem provedor, fica registrado como "e-mail não configurado".</summary>
    Email,

    /// <summary>Tarefa para alguém da equipe: o sistema monta o link wa.me com a mensagem pronta; a pessoa clica, manda e marca.</summary>
    TarefaWhatsApp,

    /// <summary>Pendência no painel da equipe. Não fala com o paciente.</summary>
    AvisoInterno
}

/// <summary>De quem é a dívida. Só o particular recebe mensagem; convênio vira aviso interno para o faturamento.</summary>
public enum OrigemDoTitulo
{
    Particular,
    Convenio
}

/// <summary>Situação da parcela no financeiro, como o núcleo financeiro informa.</summary>
public enum SituacaoDaParcela
{
    EmAberto,
    Paga,
    Cancelada,

    /// <summary>Entrou num acordo: a parcela antiga sai da régua; as novas parcelas do acordo entram por conta própria.</summary>
    Renegociada
}

/// <summary>Por que a régua está parada para um devedor.</summary>
public enum MotivoDaPausa
{
    /// <summary>O paciente prometeu pagar até uma data, registrada por alguém da equipe.</summary>
    PromessaDePagamento,

    /// <summary>O paciente pediu um tempo ("me procure depois do dia 20").</summary>
    PedidoDoPaciente,

    /// <summary>O paciente contestou a cobrança (valor, serviço): a régua para até alguém analisar.</summary>
    Contestacao
}

/// <summary>Em que pé está cada envio. "Pronto para enviar" não é "enviado".</summary>
public enum SituacaoDoEnvio
{
    /// <summary>E-mail na fila, ainda não tentado.</summary>
    Pendente,

    /// <summary>E-mail entregue ao provedor; a resposta ainda não foi gravada. Se o sistema cair aqui, vira <see cref="NaoSeSabe"/>.</summary>
    Enviando,

    /// <summary>O provedor aceitou o e-mail.</summary>
    Enviado,

    /// <summary>O provedor recusou (endereço inválido, por exemplo). Nada saiu.</summary>
    Recusado,

    /// <summary>Não houve resposta legível. Pode ter saído. Nunca é repetido sozinho: alguém da equipe confere e decide.</summary>
    NaoSeSabe,

    /// <summary>O e-mail não está ligado nesta instalação. Nada foi tentado; dá para reenviar quando ligar.</summary>
    NaoConfigurado,

    /// <summary>
    /// Homologação: o e-mail foi gravado em arquivo (modo Arquivo) e NÃO saiu ao paciente. Não conta como enviado
    /// nem na eficácia; dá para reenviar quando o e-mail for ligado de verdade.
    /// </summary>
    GravadoEmArquivo,

    /// <summary>Tarefa de WhatsApp esperando alguém da equipe mandar.</summary>
    AguardandoEquipe,

    /// <summary>A pessoa da equipe marcou "enviei".</summary>
    FeitoPelaEquipe,

    /// <summary>A pessoa da equipe marcou "não consegui", com o motivo.</summary>
    EquipeNaoConseguiu,

    /// <summary>Aviso interno aberto no painel.</summary>
    AvisoAberto,

    /// <summary>Aviso interno resolvido por alguém da equipe.</summary>
    AvisoResolvido,

    /// <summary>Não precisa mais: a parcela foi paga, cancelada ou renegociada antes do envio.</summary>
    Cancelado
}

/// <summary>A resposta de uma tentativa de e-mail, nos quatro estados de quem fala com o mundo de fora.</summary>
public enum DesfechoDaTentativa
{
    Sucesso,
    Recusado,
    NaoSeSabe,
    NaoConfigurado
}

/// <summary>A marca de idempotência: esta etapa já foi planejada para esta parcela, e não se repete.</summary>
public readonly record struct MarcaDeEtapa(Guid ParcelaId, Guid EtapaId);

/// <summary>Uma mensagem que falou (ou vai falar) com o paciente num dia: base dos limites diário e semanal.</summary>
public readonly record struct MensagemAoPaciente(Guid DevedorId, DateOnly Dia);
