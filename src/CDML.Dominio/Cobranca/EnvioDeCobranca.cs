namespace CDML.Dominio.Cobranca;

/// <summary>
/// Um envio da régua (a fila de saída): um e-mail, uma tarefa de WhatsApp ou um aviso interno, para
/// um devedor, cobrindo uma ou mais parcelas. Gravado no mesmo salvamento do planejamento; entregue
/// depois. O texto é congelado na hora de planejar: o histórico mostra exatamente o que saiu.
/// </summary>
public sealed class EnvioDeCobranca
{
    private readonly List<ItemDoEnvio> _itens = [];
    private readonly List<TentativaDeEnvio> _tentativas = [];

    private EnvioDeCobranca()
    {
        NomeDoDevedor = string.Empty;
        NomeDaEtapa = string.Empty;
        Assunto = string.Empty;
        Texto = string.Empty;
        Html = string.Empty;
        TextoCurto = string.Empty;
        ChaveDeIdempotencia = string.Empty;
        CriadoPorNome = string.Empty;
    }

    public EnvioDeCobranca(
        Guid id,
        Guid devedorId,
        string nomeDoDevedor,
        OrigemDoTitulo origem,
        CanalDeCobranca canal,
        Guid? etapaId,
        string nomeDaEtapa,
        int? diasDaEtapa,
        DateOnly diaDeReferencia,
        DateTimeOffset criadoEm,
        string criadoPorNome,
        string? destino,
        MensagemPronta mensagem,
        string? linkWhatsApp,
        string? motivoDoDesvio,
        Guid? pausaId,
        IEnumerable<ItemDoEnvio> itens)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        ArgumentNullException.ThrowIfNull(itens);
        Id = id;
        DevedorId = devedorId;
        NomeDoDevedor = nomeDoDevedor;
        Origem = origem;
        Canal = canal;
        EtapaId = etapaId;
        NomeDaEtapa = nomeDaEtapa;
        DiasDaEtapa = diasDaEtapa;
        DiaDeReferencia = diaDeReferencia;
        CriadoEm = criadoEm;
        CriadoPorNome = criadoPorNome;
        Manual = etapaId is null && pausaId is null;
        Destino = destino;
        Assunto = mensagem.Assunto;
        Texto = mensagem.Texto;
        Html = mensagem.Html;
        TextoCurto = mensagem.TextoCurto;
        LinkWhatsApp = linkWhatsApp;
        MotivoDoDesvio = motivoDoDesvio;
        PausaId = pausaId;
        ChaveDeIdempotencia = $"cobranca-{id:N}";
        _itens.AddRange(itens);
        Valor = _itens.Sum(i => i.Valor);
        Situacao = canal switch
        {
            CanalDeCobranca.Email => SituacaoDoEnvio.Pendente,
            CanalDeCobranca.TarefaWhatsApp => SituacaoDoEnvio.AguardandoEquipe,
            _ => SituacaoDoEnvio.AvisoAberto
        };
    }

    public Guid Id { get; private set; }

    public Guid DevedorId { get; private set; }

    public string NomeDoDevedor { get; private set; }

    public OrigemDoTitulo Origem { get; private set; }

    public CanalDeCobranca Canal { get; private set; }

    /// <summary>A etapa da régua que gerou o envio. Nulo em envio manual e em aviso de promessa vencida.</summary>
    public Guid? EtapaId { get; private set; }

    public string NomeDaEtapa { get; private set; }

    public int? DiasDaEtapa { get; private set; }

    /// <summary>O dia (da clínica) a que o envio pertence. Base do limite de uma mensagem por devedor por dia.</summary>
    public DateOnly DiaDeReferencia { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public bool Manual { get; private set; }

    /// <summary>E-mail ou telefone do próprio devedor; nulo em aviso interno.</summary>
    public string? Destino { get; private set; }

    public string Assunto { get; private set; }

    public string Texto { get; private set; }

    public string Html { get; private set; }

    public string TextoCurto { get; private set; }

    public string? LinkWhatsApp { get; private set; }

    /// <summary>Por que o canal mudou ou virou tarefa manual (sem autorização, pediu para parar, sem contato).</summary>
    public string? MotivoDoDesvio { get; private set; }

    public Guid? PausaId { get; private set; }

    public decimal Valor { get; private set; }

    public SituacaoDoEnvio Situacao { get; private set; }

    /// <summary>Estável por envio: o provedor reconhece o mesmo e-mail e não manda duas vezes.</summary>
    public string ChaveDeIdempotencia { get; private set; }

    public DateTimeOffset? ConcluidoEm { get; private set; }

    public string? ConcluidoPorNome { get; private set; }

    /// <summary>Observação de quem concluiu ("número não existe", "paciente disse que paga sexta").</summary>
    public string? Observacao { get; private set; }

    public IReadOnlyList<ItemDoEnvio> Itens => _itens;

    public IReadOnlyList<TentativaDeEnvio> Tentativas => _tentativas.OrderBy(t => t.Em).ToList();

    /// <summary>Fala com o paciente (conta no limite diário). Aviso interno não fala.</summary>
    public bool FalaComOPaciente => Canal != CanalDeCobranca.AvisoInterno;

    /// <summary>Ainda pede algo de alguém (entrega, equipe ou decisão).</summary>
    public bool EmAberto => Situacao is SituacaoDoEnvio.Pendente or SituacaoDoEnvio.AguardandoEquipe or SituacaoDoEnvio.AvisoAberto
        or SituacaoDoEnvio.NaoConfigurado or SituacaoDoEnvio.GravadoEmArquivo or SituacaoDoEnvio.Recusado or SituacaoDoEnvio.NaoSeSabe;

    /// <summary>Marca "entregando ao provedor" antes de chamar. Se o sistema cair no meio, a recuperação vira isto em <see cref="SituacaoDoEnvio.NaoSeSabe"/>.</summary>
    public void IniciarTentativa(DateTimeOffset agora)
    {
        if (Canal != CanalDeCobranca.Email || Situacao != SituacaoDoEnvio.Pendente)
        {
            throw new RegraDaCobrancaException("Só e-mail na fila pode ser entregue.");
        }

        Situacao = SituacaoDoEnvio.Enviando;
        _tentativas.Add(new TentativaDeEnvio(Guid.NewGuid(), Id, agora, null, null, "Entregando ao provedor de e-mail."));
    }

    /// <param name="soEmArquivo">O e-mail está em modo arquivo (homologação): "sucesso" quer dizer gravado, não enviado.</param>
    public void RegistrarDesfecho(DesfechoDaTentativa desfecho, DateTimeOffset agora, string? identificadorNoProvedor, string? mensagem, bool soEmArquivo = false)
    {
        if (Canal != CanalDeCobranca.Email || Situacao is not (SituacaoDoEnvio.Enviando or SituacaoDoEnvio.Pendente))
        {
            throw new RegraDaCobrancaException("Este envio não está sendo entregue.");
        }

        var tentativa = _tentativas.Where(t => t.Desfecho is null).OrderByDescending(t => t.Em).FirstOrDefault();
        if (tentativa is null)
        {
            _tentativas.Add(new TentativaDeEnvio(Guid.NewGuid(), Id, agora, desfecho, identificadorNoProvedor, mensagem));
        }
        else
        {
            tentativa.Concluir(desfecho, identificadorNoProvedor, mensagem);
        }

        Situacao = desfecho switch
        {
            DesfechoDaTentativa.Sucesso when soEmArquivo => SituacaoDoEnvio.GravadoEmArquivo,
            DesfechoDaTentativa.Sucesso => SituacaoDoEnvio.Enviado,
            DesfechoDaTentativa.Recusado => SituacaoDoEnvio.Recusado,
            DesfechoDaTentativa.NaoConfigurado => SituacaoDoEnvio.NaoConfigurado,
            _ => SituacaoDoEnvio.NaoSeSabe
        };
        if (Situacao == SituacaoDoEnvio.Enviado)
        {
            ConcluidoEm = agora;
            ConcluidoPorNome = "Régua automática";
        }
    }

    /// <summary>O sistema caiu entre entregar e gravar a resposta: não se sabe se saiu. Não reenvia sozinho.</summary>
    public void MarcarInterrompido(DateTimeOffset agora)
    {
        if (Situacao != SituacaoDoEnvio.Enviando)
        {
            return;
        }

        RegistrarDesfecho(DesfechoDaTentativa.NaoSeSabe, agora, null, "O sistema parou durante a entrega. Confira com o paciente antes de reenviar.");
    }

    /// <summary>
    /// Devolve o e-mail à fila por decisão de alguém da equipe. "Não se sabe" para o mesmo endereço
    /// mantém a chave (se já saiu, o provedor não duplica); recusado ou endereço novo ganha chave nova.
    /// </summary>
    public void PrepararReenvio(string? novoDestino, DateTimeOffset agora, string porNome)
    {
        if (Canal != CanalDeCobranca.Email || Situacao is not (SituacaoDoEnvio.NaoConfigurado or SituacaoDoEnvio.GravadoEmArquivo or SituacaoDoEnvio.NaoSeSabe or SituacaoDoEnvio.Recusado))
        {
            throw new RegraDaCobrancaException("Só dá para reenviar e-mail não enviado, recusado ou sem confirmação.");
        }

        var destino = string.IsNullOrWhiteSpace(novoDestino) ? Destino : novoDestino.Trim();
        var mudouODestino = !string.Equals(destino, Destino, StringComparison.OrdinalIgnoreCase);

        // O provedor recusa a mesma chave com corpo diferente (Resend: 409). Mesma mensagem ao mesmo
        // endereço mantém a chave (se a primeira saiu, ele não duplica); recusado ou endereço novo, chave nova.
        if (Situacao == SituacaoDoEnvio.Recusado || mudouODestino)
        {
            ChaveDeIdempotencia = $"cobranca-{Id:N}-r{_tentativas.Count}";
        }

        Destino = destino;

        Situacao = SituacaoDoEnvio.Pendente;
        Observacao = $"Reenvio pedido por {porNome} em {ValoresDaMensagem.Data(DateOnly.FromDateTime(agora.DateTime))} às {agora.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}.";
    }

    public void MarcarFeitoPelaEquipe(DateTimeOffset agora, string porNome, string? observacao)
    {
        if (Situacao != SituacaoDoEnvio.AguardandoEquipe)
        {
            throw new RegraDaCobrancaException("Esta tarefa não está aguardando a equipe.");
        }

        Concluir(SituacaoDoEnvio.FeitoPelaEquipe, agora, porNome, observacao);
    }

    public void MarcarEquipeNaoConseguiu(DateTimeOffset agora, string porNome, string motivo)
    {
        if (Situacao != SituacaoDoEnvio.AguardandoEquipe)
        {
            throw new RegraDaCobrancaException("Esta tarefa não está aguardando a equipe.");
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraDaCobrancaException("Conte em poucas palavras o que aconteceu (ex.: número não existe).");
        }

        Concluir(SituacaoDoEnvio.EquipeNaoConseguiu, agora, porNome, motivo.Trim());
    }

    public void ResolverAviso(DateTimeOffset agora, string porNome, string? observacao)
    {
        if (Situacao != SituacaoDoEnvio.AvisoAberto)
        {
            throw new RegraDaCobrancaException("Este aviso não está aberto.");
        }

        Concluir(SituacaoDoEnvio.AvisoResolvido, agora, porNome, observacao);
    }

    /// <summary>Não precisa mais (paga, cancelada, renegociada). Só o que ainda não saiu pode ser cancelado.</summary>
    public bool Cancelar(DateTimeOffset agora, string motivo)
    {
        if (Situacao is not (SituacaoDoEnvio.Pendente or SituacaoDoEnvio.AguardandoEquipe or SituacaoDoEnvio.AvisoAberto
            or SituacaoDoEnvio.NaoConfigurado or SituacaoDoEnvio.GravadoEmArquivo or SituacaoDoEnvio.Recusado))
        {
            return false;
        }

        Concluir(SituacaoDoEnvio.Cancelado, agora, "Régua automática", motivo);
        return true;
    }

    private void Concluir(SituacaoDoEnvio situacao, DateTimeOffset agora, string porNome, string? observacao)
    {
        Situacao = situacao;
        ConcluidoEm = agora;
        ConcluidoPorNome = porNome;
        Observacao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();
    }
}

/// <summary>Uma parcela coberta por um envio. Com etapa, é também a marca de idempotência (parcela + etapa, uma vez só).</summary>
public sealed class ItemDoEnvio
{
    private ItemDoEnvio()
    {
    }

    public ItemDoEnvio(Guid id, Guid parcelaId, Guid? etapaId, decimal valor, DateOnly vencimento, int diasEmAtraso)
    {
        Id = id;
        ParcelaId = parcelaId;
        EtapaId = etapaId;
        Valor = valor;
        Vencimento = vencimento;
        DiasEmAtraso = diasEmAtraso;
    }

    public Guid Id { get; private set; }

    public Guid EnvioId { get; private set; }

    public Guid ParcelaId { get; private set; }

    public Guid? EtapaId { get; private set; }

    public decimal Valor { get; private set; }

    public DateOnly Vencimento { get; private set; }

    public int DiasEmAtraso { get; private set; }
}

/// <summary>Uma tentativa de entrega de e-mail e a resposta do provedor, nos quatro estados.</summary>
public sealed class TentativaDeEnvio
{
    private TentativaDeEnvio()
    {
    }

    internal TentativaDeEnvio(Guid id, Guid envioId, DateTimeOffset em, DesfechoDaTentativa? desfecho, string? identificadorNoProvedor, string? mensagem)
    {
        Id = id;
        EnvioId = envioId;
        Em = em;
        Desfecho = desfecho;
        IdentificadorNoProvedor = identificadorNoProvedor;
        Mensagem = mensagem;
    }

    public Guid Id { get; private set; }

    public Guid EnvioId { get; private set; }

    public DateTimeOffset Em { get; private set; }

    /// <summary>Nulo enquanto a resposta não chegou.</summary>
    public DesfechoDaTentativa? Desfecho { get; private set; }

    public string? IdentificadorNoProvedor { get; private set; }

    public string? Mensagem { get; private set; }

    internal void Concluir(DesfechoDaTentativa desfecho, string? identificadorNoProvedor, string? mensagem)
    {
        Desfecho = desfecho;
        IdentificadorNoProvedor = identificadorNoProvedor;
        Mensagem = mensagem;
    }
}
