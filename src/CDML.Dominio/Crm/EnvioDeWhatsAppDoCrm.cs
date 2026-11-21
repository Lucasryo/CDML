using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Crm;

/// <summary>Onde o envio está. Só anda para a frente: um "entregue" que chega depois de um "lido" não volta atrás.</summary>
public enum SituacaoDoEnvioDoCrm
{
    Enfileirado = 1,
    Enviado = 2,
    Entregue = 3,
    Lido = 4,
    Respondido = 5,
    Falhou = 6,
}

/// <summary>O que a resposta do paciente pede, pelo botão que ele tocou.</summary>
public enum IntencaoDaResposta
{
    Confirmou = 1,
    Remarcar = 2,
    Cancelar = 3,
    Outra = 4,
}

/// <summary>
/// Um envio da fila de saída do CRM. A <see cref="ChaveDeIdempotencia"/> é única no banco: a mesma chave é o mesmo envio, e o
/// sistema nunca manda de novo sozinho (regra do projeto para cobrança e confirmação). Um "não sei" da Meta fica
/// <see cref="Incerto"/>: a mensagem pode ter saído, e só uma pessoa decide reenviar, com motivo.
/// <para><see cref="Simulado"/>: sem a API configurada (ou com o recurso desligado), nada vai à rede; o envio fica marcado como
/// "enviaria" e a tela diz isso.</para>
/// </summary>
public sealed class EnvioDeWhatsAppDoCrm
{
    public const int ChaveMaxima = 200;
    public const int MotivoMaximo = 500;

    private EnvioDeWhatsAppDoCrm()
    {
        ChaveDeIdempotencia = Modelo = Idioma = Para = Texto = VariaveisJson = string.Empty;
    }

    public Guid Id { get; private set; }

    public string ChaveDeIdempotencia { get; private set; }

    public Guid ModeloId { get; private set; }

    /// <summary>O nome do modelo na hora do envio (o modelo pode mudar depois; o envio guarda o que foi).</summary>
    public string Modelo { get; private set; }

    public string Idioma { get; private set; }

    /// <summary>O celular só com algarismos, com o 55.</summary>
    public string Para { get; private set; }

    public Guid? PacienteId { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    /// <summary>As variáveis preenchidas (JSON), para o reenvio manual mandar exatamente o mesmo.</summary>
    public string VariaveisJson { get; private set; }

    /// <summary>O texto como o paciente leria (o modelo com as variáveis).</summary>
    public string Texto { get; private set; }

    public SituacaoDoEnvioDoCrm Situacao { get; private set; }

    public bool Simulado { get; private set; }

    /// <summary>A Meta não respondeu se aceitou (rede, tempo): pode ter saído. Nunca reenviado sozinho.</summary>
    public bool Incerto { get; private set; }

    public string? IdNaMeta { get; private set; }

    public string? Motivo { get; private set; }

    public int Tentativas { get; private set; }

    public IntencaoDaResposta? Intencao { get; private set; }

    public string? TextoDaResposta { get; private set; }

    public DateTimeOffset EnfileiradoEm { get; private set; }

    public string EnfileiradoPorNome { get; private set; } = string.Empty;

    public DateTimeOffset? EnviadoEm { get; private set; }

    public DateTimeOffset? EntregueEm { get; private set; }

    public DateTimeOffset? LidoEm { get; private set; }

    public DateTimeOffset? RespondidoEm { get; private set; }

    public DateTimeOffset? FalhouEm { get; private set; }

    public uint Versao { get; private set; }

    public string ParaMascarado => Para.Length > 4 ? new string('•', Para.Length - 4) + Para[^4..] : Para;

    public static EnvioDeWhatsAppDoCrm Enfileirar(string chave, ModeloDeWhatsAppDoCrm modelo, string para, Guid? pacienteId, Guid? agendamentoId, string variaveisJson, string texto,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(modelo);
        ArgumentNullException.ThrowIfNull(autor);
        var c = (chave ?? string.Empty).Trim();
        if (c.Length == 0 || c.Length > ChaveMaxima)
        {
            throw new RegraVioladaException("Falta a chave do envio (a mesma chave é o mesmo envio).", "chave");
        }

        if (!modelo.Ativo)
        {
            throw new RegraVioladaException($"O modelo {modelo.Nome} está desativado: ative-o ou escolha outro.", "modelo");
        }

        return new EnvioDeWhatsAppDoCrm
        {
            Id = Guid.NewGuid(), ChaveDeIdempotencia = c, ModeloId = modelo.Id, Modelo = modelo.Nome, Idioma = modelo.Idioma, Para = para,
            PacienteId = pacienteId, AgendamentoId = agendamentoId, VariaveisJson = variaveisJson, Texto = texto, Situacao = SituacaoDoEnvioDoCrm.Enfileirado,
            EnfileiradoEm = agora, EnfileiradoPorNome = autor.Nome,
        };
    }

    /// <summary>Texto livre (resposta na conversa): sem modelo. A Meta só aceita dentro das 24 h desde a última mensagem do paciente.</summary>
    public bool TextoLivre { get; private set; }

    public const int TextoLivreMaximo = 1000;

    /// <summary>A resposta escrita na conversa. Quem chama confere a janela de 24 h (regra da Meta) antes.</summary>
    public static EnvioDeWhatsAppDoCrm EnfileirarTexto(string chave, string para, Guid? pacienteId, string texto, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var t = (texto ?? string.Empty).Trim();
        if (t.Length == 0)
        {
            throw new RegraVioladaException("Escreva a mensagem.", "texto");
        }

        if (t.Length > TextoLivreMaximo)
        {
            throw new RegraVioladaException($"A mensagem passa de {TextoLivreMaximo} caracteres: encurte.", "texto");
        }

        return new EnvioDeWhatsAppDoCrm
        {
            Id = Guid.NewGuid(), ChaveDeIdempotencia = chave, ModeloId = Guid.Empty, Modelo = "texto", Idioma = "pt_BR", Para = para, PacienteId = pacienteId,
            VariaveisJson = "{}", Texto = t, TextoLivre = true, Situacao = SituacaoDoEnvioDoCrm.Enfileirado, EnfileiradoEm = agora, EnfileiradoPorNome = autor.Nome,
        };
    }

    /// <summary>Sem rede: o envio fica "enviado (simulado)". Nada saiu.</summary>
    public void MarcarSimulado(DateTimeOffset agora)
    {
        Tentativas++;
        (Situacao, Simulado, Incerto, EnviadoEm, Motivo) = (SituacaoDoEnvioDoCrm.Enviado, true, false, agora, "Modo simulado: nada saiu. Configure a API do WhatsApp para enviar de verdade.");
    }

    public void MarcarEnviado(string idNaMeta, DateTimeOffset agora)
    {
        Tentativas++;
        (Situacao, Simulado, Incerto, IdNaMeta, EnviadoEm, Motivo) = (SituacaoDoEnvioDoCrm.Enviado, false, false, idNaMeta, agora, null);
    }

    public void MarcarFalhou(string motivo, DateTimeOffset agora)
    {
        Tentativas++;
        (Situacao, Incerto, FalhouEm, Motivo) = (SituacaoDoEnvioDoCrm.Falhou, false, agora, Corte(motivo));
    }

    /// <summary>A Meta não respondeu: fica enfileirado e incerto, à espera de uma pessoa (ou do status no webhook).</summary>
    public void MarcarIncerto(string motivo)
    {
        Tentativas++;
        (Incerto, Motivo) = (true, Corte(motivo));
    }

    /// <summary>
    /// O status que a Meta mandou ("sent", "delivered", "read", "failed"). Só anda para a frente; falso quando nada muda.
    /// </summary>
    public bool AplicarStatus(string status, DateTimeOffset quando, string? idNaMeta, string? motivo)
    {
        IdNaMeta ??= idNaMeta;
        var nova = status switch
        {
            "sent" => SituacaoDoEnvioDoCrm.Enviado,
            "delivered" => SituacaoDoEnvioDoCrm.Entregue,
            "read" => SituacaoDoEnvioDoCrm.Lido,
            "failed" => SituacaoDoEnvioDoCrm.Falhou,
            _ => (SituacaoDoEnvioDoCrm?)null,
        };
        if (nova is null || Situacao == SituacaoDoEnvioDoCrm.Respondido)
        {
            return false;
        }

        if (nova == SituacaoDoEnvioDoCrm.Falhou)
        {
            if (Situacao == SituacaoDoEnvioDoCrm.Falhou) return false;
            (Situacao, Incerto, FalhouEm, Motivo) = (SituacaoDoEnvioDoCrm.Falhou, false, quando, Corte(motivo ?? "A Meta informou falha na entrega."));
            return true;
        }

        if (Situacao != SituacaoDoEnvioDoCrm.Falhou && nova <= Situacao && !Incerto)
        {
            return false;
        }

        Incerto = false;
        Situacao = nova.Value > Situacao || Situacao == SituacaoDoEnvioDoCrm.Falhou ? nova.Value : Situacao;
        EnviadoEm ??= quando;
        if (nova >= SituacaoDoEnvioDoCrm.Entregue) EntregueEm ??= quando;
        if (nova >= SituacaoDoEnvioDoCrm.Lido) LidoEm ??= quando;
        return true;
    }

    public void RegistrarResposta(IntencaoDaResposta intencao, string? texto, DateTimeOffset quando)
    {
        (Situacao, Intencao, TextoDaResposta, RespondidoEm, Incerto) = (SituacaoDoEnvioDoCrm.Respondido, intencao, texto is null ? null : Corte(texto), quando, false);
        EntregueEm ??= quando;
        LidoEm ??= quando;
    }

    /// <summary>Reenvio é sempre de uma pessoa, com motivo: só o que falhou ou ficou incerto (o que saiu não se manda de novo).</summary>
    public void PrepararReenvio(string motivo)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga o motivo do reenvio: ele fica na trilha.", "motivo");
        }

        if (Situacao != SituacaoDoEnvioDoCrm.Falhou && !Incerto)
        {
            throw new RegraVioladaException("Só se reenvia o que falhou ou ficou sem resposta da Meta: este envio já saiu.", "envio");
        }

        (Situacao, Motivo) = (SituacaoDoEnvioDoCrm.Enfileirado, null);
    }

    private static string Corte(string texto) => texto.Length > MotivoMaximo ? texto[..MotivoMaximo] : texto;
}
