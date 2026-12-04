using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

public enum TipoDoDocumentoParaEntregar
{
    Laudo = 1,
    ResultadoDeExame = 2,
    Receita = 3,
    Atestado = 4,
    Relatorio = 5,
    Declaracao = 6,
    Outro = 9,
}

/// <summary>
/// O caminho do documento: pedido ao profissional (ou aguardando chegar do laboratório) → na clínica → paciente avisado → entregue
/// (retirado ou enviado). Cancelado guarda o motivo. Nada se apaga.
/// </summary>
public enum SituacaoDoDocumento
{
    PedidoAoProfissional = 1,
    AguardandoChegar = 2,
    NaClinica = 3,
    PacienteAvisado = 4,
    Entregue = 5,
    Cancelado = 9,
}

/// <summary>Como o documento começa: pedido a um profissional, aguardando chegar (laboratório de fora) ou já na clínica.</summary>
public enum InicioDoDocumento
{
    PedirAoProfissional = 1,
    AguardarChegar = 2,
    JaNaClinica = 3,
}

public enum FormaDeEntrega
{
    Retirado = 1,
    Email = 2,
    Correio = 3,
    Outro = 9,
}

/// <summary>Quem retirou, em relação ao paciente.</summary>
public enum QuemRetirou
{
    OProprio = 1,
    Responsavel = 2,
    Autorizado = 3,
}

/// <summary>O que a recepção informa ao protocolar.</summary>
public sealed record DadosDoDocumento(Guid PacienteId, TipoDoDocumentoParaEntregar Tipo, string? Descricao, InicioDoDocumento Inicio, Guid? ProfissionalId,
    DateOnly? PrometidoPara, string? Observacao);

/// <summary>O que a recepção informa ao entregar.</summary>
public sealed record DadosDaEntrega(FormaDeEntrega Forma, QuemRetirou? Quem, string? Nome, string? Documento, string? EnviadoPara);

/// <summary>
/// Um documento para entregar ao paciente (laudo, resultado de exame, receita, atestado, relatório, declaração), controlado por
/// protocolo: pedido → na clínica → paciente avisado → retirado (por quem, com que documento, quando) ou enviado. Guarda SÓ o
/// controle: o arquivo do laudo não entra no sistema nesta etapa (docs/decisoes/recepcao-recados-retornos-documentos.md). A
/// descrição diz qual é o documento ("Ultrassom de abdome"), nunca o resultado. Do documento de quem retirou guarda só o tipo e os
/// quatro últimos números (minimização, LGPD).
/// </summary>
public sealed class DocumentoParaEntregar
{
    public const int DescricaoMaxima = 80;
    public const int ObservacaoMaxima = 200;
    public const int NomeMaximo = 120;
    public const int EnviadoParaMaximo = 120;

    private DocumentoParaEntregar()
    {
        Protocolo = string.Empty;
        Descricao = string.Empty;
        PedidoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O número que o paciente leva no papel ("2026-4F7A21") e que a recepção procura na retirada.</summary>
    public string Protocolo { get; private set; }

    public Guid PacienteId { get; private set; }

    public TipoDoDocumentoParaEntregar Tipo { get; private set; }

    public string Descricao { get; private set; }

    /// <summary>O profissional que faz o documento (no pedido, ele vê na lista dele).</summary>
    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public SituacaoDoDocumento Situacao { get; private set; }

    /// <summary>O dia prometido ao paciente.</summary>
    public DateOnly? PrometidoPara { get; private set; }

    public string? Observacao { get; private set; }

    public DateTimeOffset PedidoEm { get; private set; }

    public string PedidoPorNome { get; private set; }

    public DateTimeOffset? NaClinicaEm { get; private set; }

    public string? NaClinicaPorNome { get; private set; }

    public DateTimeOffset? AvisadoEm { get; private set; }

    public string? AvisadoPorNome { get; private set; }

    public MeioDeContato? MeioDoAviso { get; private set; }

    public DateTimeOffset? EntregueEm { get; private set; }

    public string? EntreguePorNome { get; private set; }

    public FormaDeEntrega? Forma { get; private set; }

    public QuemRetirou? QuemRetirou { get; private set; }

    public string? RetiradoPorNome { get; private set; }

    /// <summary>Só o tipo e os 4 últimos números ("RG final 6789").</summary>
    public string? DocumentoDeQuemRetirou { get; private set; }

    public string? EnviadoPara { get; private set; }

    public DateTimeOffset? CanceladoEm { get; private set; }

    public string? CanceladoPorNome { get; private set; }

    public string? MotivoDoCancelamento { get; private set; }

    public bool Aberto => Situacao is not (SituacaoDoDocumento.Entregue or SituacaoDoDocumento.Cancelado);

    public static DocumentoParaEntregar Protocolar(DadosDoDocumento dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        if (!Enum.IsDefined(dados.Tipo))
        {
            throw new RegraVioladaException("Escolha o tipo do documento.", "tipo");
        }

        var descricao = string.IsNullOrWhiteSpace(dados.Descricao) ? null : dados.Descricao.Trim();
        if (descricao is null)
        {
            throw new RegraVioladaException("Diga qual é o documento, como o paciente reconhece (por exemplo: Ultrassom de abdome). Nunca o resultado.", "descricao");
        }

        if (descricao.Length > DescricaoMaxima)
        {
            throw new RegraVioladaException($"A descrição passa de {DescricaoMaxima} caracteres: resuma.", "descricao");
        }

        if (!Enum.IsDefined(dados.Inicio))
        {
            throw new RegraVioladaException("Diga onde o documento está agora.", "inicio");
        }

        if (dados.Inicio == InicioDoDocumento.PedirAoProfissional && dados.ProfissionalId is null)
        {
            throw new RegraVioladaException("Escolha o profissional a quem o documento é pedido.", "profissional");
        }

        var hoje = DiaEmBrasilia.De(agora);
        if (dados.PrometidoPara is { } p && p < hoje)
        {
            throw new RegraVioladaException("O dia prometido já passou: escolha hoje ou um dia à frente.", "prometido");
        }

        if (dados.Inicio != InicioDoDocumento.JaNaClinica && dados.PrometidoPara is null)
        {
            throw new RegraVioladaException("Diga o dia prometido ao paciente: é por ele que o sistema avisa o atraso.", "prometido");
        }

        var obs = string.IsNullOrWhiteSpace(dados.Observacao) ? null : dados.Observacao.Trim();
        if (obs?.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"A observação passa de {ObservacaoMaxima} caracteres (e nunca leva resultado nem diagnóstico).", "observacao");
        }

        var id = Guid.NewGuid();
        var d = new DocumentoParaEntregar
        {
            Id = id, Protocolo = $"{hoje:yyyy}-{id.ToString("N")[..6].ToUpperInvariant()}", PacienteId = dados.PacienteId, Tipo = dados.Tipo, Descricao = descricao,
            ProfissionalId = dados.ProfissionalId, PrometidoPara = dados.PrometidoPara, Observacao = obs, PedidoEm = agora, PedidoPorNome = autor.Nome,
            Situacao = dados.Inicio switch
            {
                InicioDoDocumento.PedirAoProfissional => SituacaoDoDocumento.PedidoAoProfissional,
                InicioDoDocumento.AguardarChegar => SituacaoDoDocumento.AguardandoChegar,
                _ => SituacaoDoDocumento.NaClinica,
            },
        };
        if (d.Situacao == SituacaoDoDocumento.NaClinica)
        {
            d.NaClinicaEm = agora;
            d.NaClinicaPorNome = autor.Nome;
        }

        return d;
    }

    /// <summary>O documento ficou pronto (o profissional entregou à recepção) ou chegou do laboratório.</summary>
    public void ChegouNaClinica(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao is not (SituacaoDoDocumento.PedidoAoProfissional or SituacaoDoDocumento.AguardandoChegar))
        {
            throw new RegraVioladaException(Situacao == SituacaoDoDocumento.Cancelado ? "Este documento foi cancelado." : "Este documento já está na clínica.", "situacao");
        }

        Situacao = SituacaoDoDocumento.NaClinica;
        NaClinicaEm = agora;
        NaClinicaPorNome = autor.Nome;
    }

    /// <summary>A recepção avisou o paciente de que pode retirar (pode avisar de novo; guarda o último aviso).</summary>
    public void RegistrarAviso(MeioDeContato meio, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao is not (SituacaoDoDocumento.NaClinica or SituacaoDoDocumento.PacienteAvisado))
        {
            throw new RegraVioladaException("Só se avisa o paciente quando o documento já está na clínica.", "situacao");
        }

        if (!Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha por onde avisou.", "meio");
        }

        Situacao = SituacaoDoDocumento.PacienteAvisado;
        AvisadoEm = agora;
        AvisadoPorNome = autor.Nome;
        MeioDoAviso = meio;
    }

    public void Entregar(DadosDaEntrega dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao is not (SituacaoDoDocumento.NaClinica or SituacaoDoDocumento.PacienteAvisado))
        {
            throw new RegraVioladaException(Situacao switch
            {
                SituacaoDoDocumento.Entregue => "Este documento já foi entregue.",
                SituacaoDoDocumento.Cancelado => "Este documento foi cancelado.",
                _ => "O documento ainda não chegou à clínica: marque que chegou antes de entregar.",
            }, "situacao");
        }

        if (!Enum.IsDefined(dados.Forma))
        {
            throw new RegraVioladaException("Escolha como foi entregue.", "forma");
        }

        if (dados.Forma == FormaDeEntrega.Retirado)
        {
            if (dados.Quem is not { } quem || !Enum.IsDefined(quem))
            {
                throw new RegraVioladaException("Diga quem retirou: o próprio paciente, o responsável ou alguém autorizado.", "quem");
            }

            var nome = string.IsNullOrWhiteSpace(dados.Nome) ? null : dados.Nome.Trim();
            if (quem != Recepcao.QuemRetirou.OProprio && nome is null)
            {
                throw new RegraVioladaException("Escreva o nome de quem retirou.", "nome");
            }

            if (nome?.Length > NomeMaximo)
            {
                throw new RegraVioladaException($"O nome passa de {NomeMaximo} caracteres.", "nome");
            }

            var doc = RegrasDosDocumentos.SoOFinal(dados.Documento)
                ?? throw new RegraVioladaException("Confira o documento de quem retirou (tipo e número; o sistema guarda só o final).", "documento");
            QuemRetirou = quem;
            RetiradoPorNome = nome;
            DocumentoDeQuemRetirou = doc;
        }
        else
        {
            var para = string.IsNullOrWhiteSpace(dados.EnviadoPara) ? null : dados.EnviadoPara.Trim();
            if (para is null)
            {
                throw new RegraVioladaException("Diga para onde foi enviado (o e-mail ou o endereço do paciente).", "enviadoPara");
            }

            if (para.Length > EnviadoParaMaximo)
            {
                throw new RegraVioladaException($"O destino passa de {EnviadoParaMaximo} caracteres.", "enviadoPara");
            }

            EnviadoPara = para;
        }

        Forma = dados.Forma;
        Situacao = SituacaoDoDocumento.Entregue;
        EntregueEm = agora;
        EntreguePorNome = autor.Nome;
    }

    public void Cancelar(string? motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (!Aberto)
        {
            throw new RegraVioladaException(Situacao == SituacaoDoDocumento.Entregue ? "Documento entregue não se cancela." : "Este documento já foi cancelado.", "situacao");
        }

        var m = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (m is null)
        {
            throw new RegraVioladaException("Diga o motivo do cancelamento.", "motivo");
        }

        if (m.Length > ObservacaoMaxima)
        {
            throw new RegraVioladaException($"O motivo passa de {ObservacaoMaxima} caracteres.", "motivo");
        }

        Situacao = SituacaoDoDocumento.Cancelado;
        CanceladoEm = agora;
        CanceladoPorNome = autor.Nome;
        MotivoDoCancelamento = m;
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}

/// <summary>O que vale para os documentos num lugar só: quando o documento está parado e o mascaramento do documento de quem retira.</summary>
public static class RegrasDosDocumentos
{
    /// <summary>Pronto na clínica e o paciente ainda não foi avisado depois deste número de dias: parado.</summary>
    public const int DiasParaAvisar = 1;

    /// <summary>Avisado e não retirou depois deste número de dias: parado (ligar de novo).</summary>
    public const int DiasParaRetirar = 30;

    /// <summary>Por que o documento está parado (nulo: não está). A frase já diz o que fazer.</summary>
    public static string? Parado(DocumentoParaEntregar d, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(d);
        switch (d.Situacao)
        {
            case SituacaoDoDocumento.PedidoAoProfissional or SituacaoDoDocumento.AguardandoChegar when d.PrometidoPara is { } p && hoje > p:
                return $"Prometido para {p:dd/MM} e ainda não chegou: {(d.Situacao == SituacaoDoDocumento.PedidoAoProfissional ? "cobre o profissional" : "cobre o laboratório")} e avise o paciente.";
            case SituacaoDoDocumento.NaClinica when d.NaClinicaEm is { } em && hoje.DayNumber - DiaEmBrasilia.De(em).DayNumber >= DiasParaAvisar:
                return $"Na clínica há {Dias(hoje.DayNumber - DiaEmBrasilia.De(em).DayNumber)} e o paciente não foi avisado.";
            case SituacaoDoDocumento.PacienteAvisado when d.AvisadoEm is { } av && hoje.DayNumber - DiaEmBrasilia.De(av).DayNumber >= DiasParaRetirar:
                return $"Avisado há {Dias(hoje.DayNumber - DiaEmBrasilia.De(av).DayNumber)} e não retirou: ligue de novo.";
            default:
                return null;
        }
    }

    /// <summary>
    /// Do documento de quem retira, só o tipo e os quatro últimos números ("RG 12.345.678-9" → "RG final 6789"). Menos de quatro
    /// números: nulo (não dá para conferir depois).
    /// </summary>
    public static string? SoOFinal(string? documento)
    {
        if (string.IsNullOrWhiteSpace(documento)) return null;
        var digitos = new string(documento.Where(char.IsDigit).ToArray());
        if (digitos.Length < 4) return null;
        var tipo = new string(documento.TakeWhile(c => !char.IsDigit(c)).ToArray()).Trim().TrimEnd(':', '-', '.').Trim();
        var final = digitos[^4..];
        return tipo.Length is > 0 and <= 12 ? $"{tipo.ToUpperInvariant()} final {final}" : $"Doc. final {final}";
    }

    public static string Rotulo(TipoDoDocumentoParaEntregar t) => t switch
    {
        TipoDoDocumentoParaEntregar.Laudo => "Laudo",
        TipoDoDocumentoParaEntregar.ResultadoDeExame => "Resultado de exame",
        TipoDoDocumentoParaEntregar.Receita => "Receita",
        TipoDoDocumentoParaEntregar.Atestado => "Atestado",
        TipoDoDocumentoParaEntregar.Relatorio => "Relatório",
        TipoDoDocumentoParaEntregar.Declaracao => "Declaração",
        _ => "Outro",
    };

    public static string Rotulo(SituacaoDoDocumento s) => s switch
    {
        SituacaoDoDocumento.PedidoAoProfissional => "Pedido ao profissional",
        SituacaoDoDocumento.AguardandoChegar => "Aguardando chegar",
        SituacaoDoDocumento.NaClinica => "Na clínica",
        SituacaoDoDocumento.PacienteAvisado => "Paciente avisado",
        SituacaoDoDocumento.Entregue => "Entregue",
        _ => "Cancelado",
    };

    public static string Rotulo(QuemRetirou q) => q switch
    {
        QuemRetirou.OProprio => "O próprio paciente",
        QuemRetirou.Responsavel => "Responsável",
        _ => "Pessoa autorizada",
    };

    public static string Rotulo(FormaDeEntrega f) => f switch
    {
        FormaDeEntrega.Retirado => "Retirado na clínica",
        FormaDeEntrega.Email => "Enviado por e-mail",
        FormaDeEntrega.Correio => "Enviado pelo correio",
        _ => "Outra forma",
    };

    /// <summary>Quantos passos da barra (pedido, na clínica, avisado, entregue) já foram dados.</summary>
    public static int Passos(SituacaoDoDocumento s) => s switch
    {
        SituacaoDoDocumento.PedidoAoProfissional or SituacaoDoDocumento.AguardandoChegar => 1,
        SituacaoDoDocumento.NaClinica => 2,
        SituacaoDoDocumento.PacienteAvisado => 3,
        SituacaoDoDocumento.Entregue => 4,
        _ => 0,
    };

    private static string Dias(int n) => n == 1 ? "1 dia" : $"{n} dias";
}
