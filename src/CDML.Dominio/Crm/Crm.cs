using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Crm;

/// <summary>
/// O que faz a etapa do funil andar sozinha (dono, 21/11/2026): marcou → Agendado; compareceu → Compareceu; faltou → Retorno.
/// "Nenhum": a etapa só muda à mão (ex.: Novo, ou uma etapa que a clínica criou).
/// </summary>
public enum GatilhoDaEtapa
{
    Nenhum = 0,
    Contatou = 1,
    Agendou = 2,
    Compareceu = 3,
    Faltou = 4,
    Perdeu = 5,
}

/// <summary>Cada coisa que acontece com o contato, na linha do tempo do CRM. Os da agenda entram sozinhos; nota, ligação e mensagem, à mão.</summary>
public enum TipoDeInteracao
{
    Nota = 1,
    Ligacao = 2,
    Mensagem = 3,
    ConsultaMarcada = 10,
    ConsultaCancelada = 11,
    Falta = 12,
    Compareceu = 13,
    Confirmou = 14,
    PedidoDeConfirmacao = 20,
    RespostaDaConfirmacao = 21,
    MudancaDeEtapa = 30,
    Retorno = 31,
}

/// <summary>O funil que a clínica recebe pronto (configurável depois: renomear, acrescentar, desligar).</summary>
public static class FunilPadrao
{
    public static readonly IReadOnlyList<(string Nome, GatilhoDaEtapa Gatilho)> Etapas =
    [
        ("Novo", GatilhoDaEtapa.Nenhum),
        ("Contatado", GatilhoDaEtapa.Contatou),
        ("Agendado", GatilhoDaEtapa.Agendou),
        ("Compareceu", GatilhoDaEtapa.Compareceu),
        ("Retorno", GatilhoDaEtapa.Faltou),
        ("Perdido", GatilhoDaEtapa.Perdeu),
    ];

    /// <summary>As origens que a tela sugere ("como conheceu"); a clínica pode escrever outra.</summary>
    public static readonly IReadOnlyList<string> Origens = ["Indicação", "Instagram", "Google", "Site", "Convênio", "Passou na frente", "Agenda", "Outro"];

    public static string Rotulo(TipoDeInteracao t) => t switch
    {
        TipoDeInteracao.Nota => "Nota",
        TipoDeInteracao.Ligacao => "Ligação",
        TipoDeInteracao.Mensagem => "Mensagem",
        TipoDeInteracao.ConsultaMarcada => "Consulta marcada",
        TipoDeInteracao.ConsultaCancelada => "Consulta cancelada",
        TipoDeInteracao.Falta => "Faltou",
        TipoDeInteracao.Compareceu => "Compareceu",
        TipoDeInteracao.Confirmou => "Confirmou",
        TipoDeInteracao.PedidoDeConfirmacao => "Pedido de confirmação",
        TipoDeInteracao.RespostaDaConfirmacao => "Resposta da confirmação",
        TipoDeInteracao.MudancaDeEtapa => "Etapa",
        TipoDeInteracao.Retorno => "Retorno",
        _ => t.ToString(),
    };
}

/// <summary>Uma etapa do funil do CRM. Não se apaga: a que sai de uso é desligada (os contatos nela continuam lá até mudarem).</summary>
public sealed class EtapaDoFunil
{
    public const int NomeMaximo = 40;

    private EtapaDoFunil() => Nome = string.Empty;

    public Guid Id { get; private set; }

    public string Nome { get; private set; }

    public int Ordem { get; private set; }

    public GatilhoDaEtapa Gatilho { get; private set; }

    public bool Ativa { get; private set; }

    public static EtapaDoFunil Criar(string? nome, int ordem, GatilhoDaEtapa gatilho = GatilhoDaEtapa.Nenhum)
    {
        var e = new EtapaDoFunil { Id = Guid.NewGuid(), Ordem = ordem, Gatilho = gatilho, Ativa = true };
        e.Renomear(nome);
        return e;
    }

    public void Renomear(string? nome)
    {
        var n = nome?.Trim();
        if (string.IsNullOrEmpty(n)) throw new RegraVioladaException("Dê um nome à etapa.", "nome");
        if (n.Length > NomeMaximo) throw new RegraVioladaException($"O nome da etapa tem até {NomeMaximo} caracteres.", "nome");
        Nome = n;
    }

    public void Ativar(bool ativa) => Ativa = ativa;

    public void MudarOrdem(int ordem) => Ordem = ordem;
}

/// <summary>
/// Um contato do CRM: o paciente (ligado à ficha) ou alguém que ainda não é paciente (pré-cadastro, lead). Guarda como conheceu a
/// clínica, quem cuida dele, as etiquetas e a etapa do funil. Nunca dado de saúde: o CRM é relacionamento, não prontuário.
/// </summary>
public sealed class ContatoDoCrm
{
    public const int NomeMaximo = 150;
    public const int TelefoneMaximo = 20;
    public const int EmailMaximo = 150;
    public const int OrigemMaxima = 60;
    public const int ObservacaoMaxima = 1000;
    public const int EtiquetasMaximas = 10;
    public const int EtiquetaMaxima = 30;

    private ContatoDoCrm()
    {
        Nome = string.Empty;
        CriadoPorNome = string.Empty;
        Etiquetas = [];
    }

    public Guid Id { get; private set; }

    /// <summary>O paciente da ficha; nulo enquanto é só um contato (lead).</summary>
    public Guid? PacienteId { get; private set; }

    public string Nome { get; private set; }

    public string? Telefone { get; private set; }

    public string? Email { get; private set; }

    /// <summary>Como conheceu a clínica ("Indicação", "Instagram"…).</summary>
    public string? Origem { get; private set; }

    public Guid? ResponsavelId { get; private set; }

    public string? ResponsavelNome { get; private set; }

    public string[] Etiquetas { get; private set; }

    public string? Observacao { get; private set; }

    public Guid EtapaId { get; private set; }

    public DateTimeOffset EtapaDesde { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static ContatoDoCrm Criar(string? nome, string? telefone, string? email, string? origem, string? observacao, IEnumerable<string>? etiquetas,
        Guid? pacienteId, EtapaDoFunil etapa, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        ArgumentNullException.ThrowIfNull(autor);
        var c = new ContatoDoCrm { Id = Guid.NewGuid(), PacienteId = pacienteId, EtapaId = etapa.Id, EtapaDesde = agora, CriadoEm = agora, CriadoPorNome = autor.Nome };
        c.Preencher(nome, telefone, email, origem, observacao, etiquetas);
        return c;
    }

    public void Alterar(string? nome, string? telefone, string? email, string? origem, string? observacao, IEnumerable<string>? etiquetas, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Preencher(nome, telefone, email, origem, observacao, etiquetas);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>Passa para a etapa (à mão ou pela agenda). Falso quando já estava nela.</summary>
    public bool MoverPara(EtapaDoFunil etapa, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(etapa);
        if (etapa.Id == EtapaId) return false;
        if (!etapa.Ativa) throw new RegraVioladaException("Esta etapa está desligada no funil.", "etapa");
        EtapaId = etapa.Id;
        EtapaDesde = agora;
        return true;
    }

    /// <summary>"Eu cuido": quem passa a responder pelo contato.</summary>
    public void Assumir(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        ResponsavelId = autor.Id;
        ResponsavelNome = autor.Nome;
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    /// <summary>O lead virou paciente (cadastrado na ficha).</summary>
    public void LigarAoPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private void Preencher(string? nome, string? telefone, string? email, string? origem, string? observacao, IEnumerable<string>? etiquetas)
    {
        // Todos os erros de uma vez, cada um no seu campo.
        var erros = new List<ErroDeCampo>();
        var n = nome?.Trim();
        if (string.IsNullOrEmpty(n)) erros.Add(new ErroDeCampo("nome", "Escreva o nome do contato."));
        else if (n.Length > NomeMaximo) erros.Add(new ErroDeCampo("nome", $"O nome tem até {NomeMaximo} caracteres."));
        var tel = SoAlgarismos(telefone);
        if (tel is not null && (tel.Length < 10 || tel.Length > 13)) erros.Add(new ErroDeCampo("telefone", "Telefone com DDD, como (21) 99999-0000."));
        var mail = email?.Trim();
        if (string.IsNullOrEmpty(mail)) mail = null;
        else if (mail.Length > EmailMaximo || !mail.Contains('@', StringComparison.Ordinal)) erros.Add(new ErroDeCampo("email", "Confira o e-mail."));
        if (tel is null && mail is null && PacienteId is null) erros.Add(new ErroDeCampo("telefone", "Diga um telefone ou um e-mail para falar com o contato."));
        var o = origem?.Trim();
        if (o is { Length: > OrigemMaxima }) erros.Add(new ErroDeCampo("origem", $"A origem tem até {OrigemMaxima} caracteres."));
        var obs = observacao?.Trim();
        if (obs is { Length: > ObservacaoMaxima }) erros.Add(new ErroDeCampo("observacao", $"A observação tem até {ObservacaoMaxima} caracteres."));
        var tags = (etiquetas ?? []).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (tags.Length > EtiquetasMaximas || tags.Any(t => t.Length > EtiquetaMaxima))
            erros.Add(new ErroDeCampo("etiquetas", $"Até {EtiquetasMaximas} etiquetas, com até {EtiquetaMaxima} caracteres cada."));
        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        Nome = n!;
        Telefone = tel;
        Email = mail;
        Origem = string.IsNullOrEmpty(o) ? null : o;
        Observacao = string.IsNullOrEmpty(obs) ? null : obs;
        Etiquetas = tags;
    }

    private static string? SoAlgarismos(string? telefone)
    {
        var s = new string((telefone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return s.Length == 0 ? null : s;
    }
}

/// <summary>
/// Um item da linha do tempo do CRM. Não muda nem se apaga. Os que vêm da agenda têm a <see cref="Chave"/> ("ag:{id}:marcada"),
/// para entrar uma vez só, por mais que a agenda seja relida.
/// </summary>
public sealed class InteracaoDoCrm
{
    public const int TextoMaximo = 1000;

    private InteracaoDoCrm()
    {
        Texto = string.Empty;
        AutorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContatoId { get; private set; }

    public TipoDeInteracao Tipo { get; private set; }

    public string Texto { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public string AutorNome { get; private set; }

    public Guid? AgendamentoId { get; private set; }

    /// <summary>A chave dos que vêm da agenda (idempotência). Nula nos registrados à mão.</summary>
    public string? Chave { get; private set; }

    /// <summary>No pedido de confirmação: como foi o envio ("Simulado: nada saiu", "Aceito pelo WhatsApp", "Recusado: …").</summary>
    public string? Envio { get; private set; }

    public static InteracaoDoCrm Registrar(Guid contatoId, TipoDeInteracao tipo, string? texto, string autor, DateTimeOffset em, Guid? agendamentoId = null, string? chave = null)
    {
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t)) throw new RegraVioladaException("Escreva o que aconteceu.", "texto");
        if (t.Length > TextoMaximo) throw new RegraVioladaException($"O texto tem até {TextoMaximo} caracteres.", "texto");
        return new InteracaoDoCrm
        {
            Id = Guid.NewGuid(), ContatoId = contatoId, Tipo = tipo, Texto = t, Em = em, AutorNome = string.IsNullOrWhiteSpace(autor) ? "Sistema" : autor,
            AgendamentoId = agendamentoId, Chave = chave,
        };
    }

    public void MarcarEnvio(string envio) => Envio = envio.Length > 200 ? envio[..200] : envio;
}
