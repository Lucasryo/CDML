using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Para que a mensagem foi mandada. Cada finalidade tem o seu modelo aprovado na Meta.</summary>
public enum FinalidadeDaMensagem
{
    /// <summary>Confirmação do horário no dia útil anterior, com os botões "Confirmo", "Preciso remarcar" e "Preciso cancelar".</summary>
    ConfirmacaoDeHorario = 1,

    /// <summary>Oferta de um horário que abriu a quem está na lista de espera.</summary>
    OfertaDeVaga = 2,

    /// <summary>Mensagem de teste pedida na tela Integrações (sem paciente).</summary>
    Teste = 3,

    /// <summary>Convite de retenção (categoria marketing na Meta): "faz tempo que você não vem; quer agendar?". Só com o aceite do paciente.</summary>
    ConviteDeRetencao = 4
}

/// <summary>
/// O que se sabe da mensagem, do mais fraco ao mais forte. A tela diz a verdade: "gravada em arquivo" nunca é "enviada";
/// "enviada" (a Meta aceitou) não é "entregue"; "sem confirmação" é "não sei" (pode ter saído) e nunca é reenviada sozinha.
/// </summary>
public enum SituacaoDaMensagem
{
    /// <summary>Gravada antes de chamar a Meta. Se o sistema cair no meio, vira "sem confirmação" (nunca reenvio).</summary>
    Preparada = 1,

    /// <summary>A Meta aceitou o pedido (devolveu o id da mensagem). Ainda não quer dizer que chegou.</summary>
    Enviada = 2,

    /// <summary>O webhook de status disse "delivered".</summary>
    Entregue = 3,

    /// <summary>O webhook de status disse "read" (só aparece se o paciente deixa a confirmação de leitura ligada).</summary>
    Lida = 4,

    /// <summary>A Meta recusou o envio ou avisou que não conseguiu entregar: o motivo fica guardado.</summary>
    Falhou = 5,

    /// <summary>Sem resposta legível da Meta (rede, tempo esgotado, erro desconhecido). Pode ter saído: não se reenvia sozinho.</summary>
    SemConfirmacao = 6,

    /// <summary>Modo arquivo (homologação): o pedido foi gravado num arquivo e NADA foi enviado ao paciente.</summary>
    GravadaEmArquivo = 7
}

/// <summary>
/// O que o paciente respondeu pelos botões do modelo. "Confirmou" muda a agenda sozinho; "PediuRemarcar" e "PediuCancelar" viram
/// pedido para a secretária (decisão do dono, 15/11/2026): o horário continua marcado até ela agir.
/// </summary>
public enum RespostaDoPaciente
{
    Nenhuma = 0,
    Confirmou = 1,
    PediuRemarcar = 2,
    AceitouVaga = 3,
    RecusouVaga = 4,
    PediuCancelar = 5,

    /// <summary>Convite de retenção: "Quero agendar" vira pedido para a secretária (ligar e marcar).</summary>
    QuerAgendar = 6,

    /// <summary>Convite de retenção: "Agora não". Nada a fazer; a regra espera o intervalo mínimo.</summary>
    AgoraNao = 7,

    /// <summary>Convite de retenção: "Parar de receber". O paciente sai de todas as regras (opt-out), sem depender de ninguém.</summary>
    PararDeReceber = 8
}

/// <summary>
/// Uma mensagem de WhatsApp que o sistema mandou (ou tentou mandar) a um paciente. Guarda o mínimo (LGPD): para quem (o
/// número mascarado), sobre qual horário, o que a Meta respondeu e o que o paciente respondeu. O texto da mensagem não fica:
/// ele é o do modelo aprovado, com o primeiro nome, a data, a hora, a clínica e o profissional.
/// <para>A <see cref="ChaveDeIdempotencia"/> é única no banco: o mesmo horário não gera duas mensagens, nem com duas
/// máquinas rodando a tarefa, nem com duplo clique. Remarcar muda a chave (o horário novo pede confirmação nova).</para>
/// </summary>
public sealed class MensagemDeWhatsApp
{
    public const int ChaveMaxima = 80;
    public const int MotivoMaximo = 300;

    private MensagemDeWhatsApp()
    {
        ChaveDeIdempotencia = string.Empty;
        Modelo = string.Empty;
        TelefoneMascarado = string.Empty;
        CriadaPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public FinalidadeDaMensagem Finalidade { get; private set; }

    /// <summary>Única no banco. Vai também à Meta (biz_opaque_callback_data) e volta nos status: assim um "não sei" se resolve sozinho.</summary>
    public string ChaveDeIdempotencia { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    /// <summary>A contraparte do tipo Paciente; nulo só no teste.</summary>
    public Guid? PacienteId { get; private set; }

    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>Na oferta de vaga: o pedido da lista de espera que originou a oferta (da frente da agenda).</summary>
    public Guid? ReferenciaId { get; private set; }

    /// <summary>O dia e a hora que a mensagem levou. Se o agendamento mudar depois, um "Confirmo" não vale para o horário novo.</summary>
    public DateOnly? DataDoHorario { get; private set; }

    public TimeOnly? HoraDoHorario { get; private set; }

    /// <summary>O nome do modelo usado (o que a clínica cadastrou e a Meta aprovou).</summary>
    public string Modelo { get; private set; }

    public string TelefoneMascarado { get; private set; }

    public SituacaoDaMensagem Situacao { get; private set; }

    /// <summary>O id da mensagem na Meta ("wamid…"), único quando existe. É por ele que chegam os status e as respostas.</summary>
    public string? IdNaMeta { get; private set; }

    public string? Motivo { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public string CriadaPorNome { get; private set; }

    public DateTimeOffset? EnviadaEm { get; private set; }

    public DateTimeOffset? EntregueEm { get; private set; }

    public DateTimeOffset? LidaEm { get; private set; }

    public DateTimeOffset? FalhouEm { get; private set; }

    public RespostaDoPaciente Resposta { get; private set; }

    public DateTimeOffset? RespondidaEm { get; private set; }

    public static MensagemDeWhatsApp Preparar(FinalidadeDaMensagem finalidade, string chave, string modelo, string telefone, Guid? agendamentoId, Guid? pacienteId,
        Guid? profissionalId, Guid? referenciaId, DateOnly? data, TimeOnly? hora, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(chave) || chave.Length > ChaveMaxima)
        {
            throw new ArgumentException($"A chave de idempotência é obrigatória e tem até {ChaveMaxima} caracteres.", nameof(chave));
        }

        if (!Enum.IsDefined(finalidade))
        {
            throw new ArgumentOutOfRangeException(nameof(finalidade));
        }

        return new MensagemDeWhatsApp
        {
            Id = Guid.NewGuid(), Finalidade = finalidade, ChaveDeIdempotencia = chave, Modelo = modelo, TelefoneMascarado = TelefoneCelular.Mascarar(telefone),
            AgendamentoId = agendamentoId, PacienteId = pacienteId, ProfissionalId = profissionalId, ReferenciaId = referenciaId,
            DataDoHorario = data, HoraDoHorario = hora, Situacao = SituacaoDaMensagem.Preparada, CriadaEm = agora, CriadaPorNome = autor.Nome,
        };
    }

    /// <summary>A Meta aceitou o pedido. Status que chegaram antes (o webhook pode chegar antes da resposta) não regridem.</summary>
    public void RegistrarAceite(string? idNaMeta, DateTimeOffset agora)
    {
        if (!string.IsNullOrWhiteSpace(idNaMeta))
        {
            IdNaMeta ??= idNaMeta.Trim();
        }

        EnviadaEm ??= agora;
        if (Situacao is SituacaoDaMensagem.Preparada or SituacaoDaMensagem.SemConfirmacao)
        {
            Situacao = SituacaoDaMensagem.Enviada;
            Motivo = null;
        }
    }

    /// <summary>A Meta respondeu e recusou: o motivo vem da Meta (ou da conferência local).</summary>
    public void RegistrarRecusa(string motivo, DateTimeOffset agora)
    {
        if (Situacao is not (SituacaoDaMensagem.Preparada or SituacaoDaMensagem.SemConfirmacao))
        {
            return;
        }

        Situacao = SituacaoDaMensagem.Falhou;
        FalhouEm = agora;
        Motivo = Limitar(motivo);
    }

    /// <summary>Não se sabe se saiu. Fica assim até um status da Meta (pela chave) dizer o que houve; o sistema não reenvia.</summary>
    public void RegistrarSemConfirmacao(string motivo)
    {
        if (Situacao != SituacaoDaMensagem.Preparada)
        {
            return;
        }

        Situacao = SituacaoDaMensagem.SemConfirmacao;
        Motivo = Limitar(motivo);
    }

    public void RegistrarGravadaEmArquivo(string? identificador, DateTimeOffset agora)
    {
        if (Situacao != SituacaoDaMensagem.Preparada)
        {
            return;
        }

        Situacao = SituacaoDaMensagem.GravadaEmArquivo;
        IdNaMeta = string.IsNullOrWhiteSpace(identificador) ? null : identificador;
        EnviadaEm = agora;
        Motivo = "Modo arquivo (homologação): gravada em arquivo, não foi enviada ao paciente.";
    }

    /// <summary>
    /// Aplica um status do webhook ("sent", "delivered", "read", "failed"). Só avança: "delivered" depois de "read" não volta;
    /// o mesmo status duas vezes não muda nada. Devolve se mudou algo (para a trilha).
    /// </summary>
    public bool AplicarStatus(string status, DateTimeOffset quando, string? idNaMeta, string? motivoDaFalha)
    {
        if (!string.IsNullOrWhiteSpace(idNaMeta) && IdNaMeta is null)
        {
            IdNaMeta = idNaMeta.Trim();
        }

        if (Situacao == SituacaoDaMensagem.GravadaEmArquivo)
        {
            return false;
        }

        switch (status)
        {
            case "sent":
                if (Situacao is SituacaoDaMensagem.Preparada or SituacaoDaMensagem.SemConfirmacao)
                {
                    Situacao = SituacaoDaMensagem.Enviada;
                    EnviadaEm ??= quando;
                    Motivo = null;
                    return true;
                }

                return false;
            case "delivered":
                if (Situacao is SituacaoDaMensagem.Lida or SituacaoDaMensagem.Entregue)
                {
                    return false;
                }

                Situacao = SituacaoDaMensagem.Entregue;
                EnviadaEm ??= quando;
                EntregueEm = quando;
                Motivo = null;
                return true;
            case "read":
                if (Situacao == SituacaoDaMensagem.Lida)
                {
                    return false;
                }

                Situacao = SituacaoDaMensagem.Lida;
                EnviadaEm ??= quando;
                EntregueEm ??= quando;
                LidaEm = quando;
                Motivo = null;
                return true;
            case "failed":
                if (Situacao is SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida or SituacaoDaMensagem.Falhou)
                {
                    return false;
                }

                Situacao = SituacaoDaMensagem.Falhou;
                FalhouEm = quando;
                Motivo = Limitar(string.IsNullOrWhiteSpace(motivoDaFalha) ? "A Meta avisou que não conseguiu entregar a mensagem." : motivoDaFalha);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// O paciente tocou num botão. Uma resposta só: a segunda (outro toque, ou a mesma reentregue) não muda a primeira; quem
    /// decide o que fazer com ela é o caso de uso. Responder prova que chegou e foi lida.
    /// </summary>
    public bool RegistrarResposta(RespostaDoPaciente resposta, DateTimeOffset quando)
    {
        if (resposta == RespostaDoPaciente.Nenhuma || Resposta != RespostaDoPaciente.Nenhuma)
        {
            return false;
        }

        Resposta = resposta;
        RespondidaEm = quando;
        if (Situacao is not SituacaoDaMensagem.GravadaEmArquivo)
        {
            Situacao = SituacaoDaMensagem.Lida;
            EnviadaEm ??= quando;
            EntregueEm ??= quando;
            LidaEm ??= quando;
            Motivo = null;
        }

        return true;
    }

    public static string Rotulo(SituacaoDaMensagem s) => s switch
    {
        SituacaoDaMensagem.Preparada => "Enviando",
        SituacaoDaMensagem.Enviada => "Enviada",
        SituacaoDaMensagem.Entregue => "Entregue",
        SituacaoDaMensagem.Lida => "Lida",
        SituacaoDaMensagem.Falhou => "Não enviada",
        SituacaoDaMensagem.SemConfirmacao => "Sem confirmação do envio",
        _ => "Só em arquivo (não enviada)",
    };

    private static string Limitar(string texto)
    {
        var t = string.IsNullOrWhiteSpace(texto) ? "Sem motivo informado." : texto.Trim();
        return t.Length > MotivoMaximo ? t[..(MotivoMaximo - 1)] + "…" : t;
    }
}
