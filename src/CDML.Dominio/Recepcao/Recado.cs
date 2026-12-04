using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>Para quem o recado vai. Cada destino tem quem o recebe (<see cref="RegrasDosRecados"/>).</summary>
public enum DestinoDoRecado
{
    /// <summary>Um profissional: o usuário ligado à agenda dele recebe.</summary>
    Profissional = 1,
    Recepcao = 2,
    Gerencia = 3,
    Faturamento = 4,
    Financeiro = 5,
}

/// <summary>As áreas pelas quais uma pessoa recebe recado (além do profissional, que recebe pelo vínculo com a agenda).</summary>
[Flags]
public enum AreasDoRecado
{
    Nenhuma = 0,
    Recepcao = 1,
    Gerencia = 2,
    Faturamento = 4,
    Financeiro = 8,
}

public enum UrgenciaDoRecado
{
    Normal = 1,
    Urgente = 2,
}

/// <summary>
/// Aberto: quem recebe ainda não respondeu. Respondido: quem recebe respondeu e a recepção precisa dar o retorno a quem ligou.
/// Resolvido: acabou (com o desfecho). Nada se apaga.
/// </summary>
public enum SituacaoDoRecado
{
    Aberto = 1,
    Respondido = 2,
    Resolvido = 3,
}

public enum TipoDeAndamentoDoRecado
{
    Resposta = 1,

    /// <summary>A recepção ligou de volta (conseguiu falar ou não).</summary>
    RetornoAQuemLigou = 2,

    Resolvido = 3,
}

/// <summary>Os dados que a recepção anota (o formulário do recado).</summary>
public sealed record DadosDoRecado(
    Guid? PacienteId,
    string? DeQuem,
    string? Telefone,
    string? Assunto,
    string? Texto,
    bool SobreSaude,
    DestinoDoRecado Destino,
    Guid? ProfissionalId,
    UrgenciaDoRecado Urgencia,
    DateTimeOffset? Prazo);

/// <summary>
/// Um recado do livro de recados da recepção: quem ligou (paciente cadastrado ou não), o telefone para ligar de volta, o
/// assunto, para quem (um profissional, a gerência, o faturamento, o financeiro ou a própria recepção), a urgência e o prazo.
/// Quem recebe responde; a recepção dá o retorno a quem ligou e resolve. LGPD: o recado marcado "sobre saúde" só vai para um
/// profissional, e o assunto e o texto dele só aparecem a quem anotou e ao profissional (os outros veem "Assunto de saúde").
/// Nada se apaga: cada passo é um <see cref="AndamentoDoRecado"/>, com quem e quando.
/// </summary>
public sealed class Recado
{
    public const int DeQuemMaximo = 120;
    public const int TelefoneMaximo = 20;
    public const int AssuntoMaximo = 120;
    public const int TextoMaximo = 1000;
    public const int DesfechoMaximo = 300;

    private Recado()
    {
        Assunto = string.Empty;
        AnotadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O paciente cadastrado de quem é o recado (nulo: quem ligou não é paciente, ou ainda não tem cadastro).</summary>
    public Guid? PacienteId { get; private set; }

    /// <summary>Quem ligou ou veio ao balcão, se não foi o próprio paciente cadastrado (a filha, o laboratório, o representante).</summary>
    public string? DeQuem { get; private set; }

    public string? Telefone { get; private set; }

    public string Assunto { get; private set; }

    public string? Texto { get; private set; }

    /// <summary>Assunto de saúde (sintoma, remédio, resultado): dado sensível, só para quem anotou e o profissional.</summary>
    public bool SobreSaude { get; private set; }

    public DestinoDoRecado Destino { get; private set; }

    public Guid? ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public UrgenciaDoRecado Urgencia { get; private set; }

    /// <summary>Até quando quem ligou espera a resposta.</summary>
    public DateTimeOffset Prazo { get; private set; }

    public SituacaoDoRecado Situacao { get; private set; }

    public DateTimeOffset AnotadoEm { get; private set; }

    public Guid? AnotadoPorId { get; private set; }

    public string AnotadoPorNome { get; private set; }

    public DateTimeOffset? RespondidoEm { get; private set; }

    public DateTimeOffset? ResolvidoEm { get; private set; }

    public string? ResolvidoPorNome { get; private set; }

    public string? Desfecho { get; private set; }

    public static Recado Anotar(DadosDoRecado dados, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        ArgumentNullException.ThrowIfNull(autor);
        var deQuem = Limpo(dados.DeQuem);
        var telefone = Limpo(dados.Telefone);
        var assunto = Limpo(dados.Assunto);
        var texto = Limpo(dados.Texto);
        // Todos os campos de uma vez (lição 3, B39 da v13): a recepção corrige o recado num clique só.
        var erros = new List<ErroDeCampo>();
        if (dados.PacienteId is null && deQuem is null)
        {
            erros.Add(new ErroDeCampo("deQuem", "Diga quem ligou (ou escolha o paciente cadastrado)."));
        }

        if (deQuem?.Length > DeQuemMaximo)
        {
            erros.Add(new ErroDeCampo("deQuem", $"O nome de quem ligou passa de {DeQuemMaximo} caracteres."));
        }

        if (dados.PacienteId is null && telefone is null)
        {
            erros.Add(new ErroDeCampo("telefone", "Anote um telefone para ligar de volta (quem ligou não tem cadastro)."));
        }

        if (telefone is not null && (telefone.Length > TelefoneMaximo || telefone.Count(char.IsDigit) < 8))
        {
            erros.Add(new ErroDeCampo("telefone", "Confira o telefone: com DDD, só números, parênteses, espaço e traço."));
        }

        if (assunto is null)
        {
            erros.Add(new ErroDeCampo("assunto", "Escreva o assunto em poucas palavras (por exemplo: quer remarcar, pede o relatório)."));
        }

        if (assunto?.Length > AssuntoMaximo)
        {
            erros.Add(new ErroDeCampo("assunto", $"O assunto passa de {AssuntoMaximo} caracteres: resuma e use o recado para o resto."));
        }

        if (texto?.Length > TextoMaximo)
        {
            erros.Add(new ErroDeCampo("texto", $"O recado passa de {TextoMaximo} caracteres: resuma."));
        }

        if (!Enum.IsDefined(dados.Destino))
        {
            erros.Add(new ErroDeCampo("destino", "Escolha para quem é o recado."));
        }

        if (dados.Destino == DestinoDoRecado.Profissional && dados.ProfissionalId is null)
        {
            erros.Add(new ErroDeCampo("profissional", "Escolha o profissional que vai receber o recado."));
        }

        if (dados.SobreSaude && dados.Destino != DestinoDoRecado.Profissional)
        {
            erros.Add(new ErroDeCampo("destino", "Assunto de saúde vai para o profissional que atende o paciente: escolha o profissional."));
        }

        if (!Enum.IsDefined(dados.Urgencia))
        {
            erros.Add(new ErroDeCampo("urgencia", "Escolha a urgência."));
        }

        var prazo = dados.Prazo ?? (Enum.IsDefined(dados.Urgencia) ? RegrasDosRecados.PrazoSugerido(dados.Urgencia, agora) : agora);
        if (prazo < agora.AddMinutes(-1))
        {
            erros.Add(new ErroDeCampo("prazo", "O prazo já passou: escolha uma hora daqui para a frente."));
        }

        if (erros.Count > 0)
        {
            throw new RegrasVioladasException(erros.DistinctBy(e => e.Campo).ToList());
        }

        return new Recado
        {
            Id = Guid.NewGuid(), PacienteId = dados.PacienteId, DeQuem = deQuem, Telefone = telefone, Assunto = assunto!, Texto = texto, SobreSaude = dados.SobreSaude,
            Destino = dados.Destino, ProfissionalId = dados.Destino == DestinoDoRecado.Profissional ? dados.ProfissionalId : null, Urgencia = dados.Urgencia,
            Prazo = prazo, Situacao = SituacaoDoRecado.Aberto, AnotadoEm = agora, AnotadoPorId = autor.Id, AnotadoPorNome = autor.Nome,
        };
    }

    /// <summary>Quem recebe responde: o recado volta para a recepção dar o retorno (o da própria recepção não passa por aqui).</summary>
    public AndamentoDoRecado Responder(string? resposta, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao == SituacaoDoRecado.Resolvido)
        {
            throw new RegraVioladaException("Este recado já foi resolvido.", "situacao");
        }

        var r = Limpo(resposta) ?? throw new RegraVioladaException("Escreva a resposta que a recepção vai passar a quem ligou.", "resposta");
        if (r.Length > TextoMaximo)
        {
            throw new RegraVioladaException($"A resposta passa de {TextoMaximo} caracteres: resuma.", "resposta");
        }

        Situacao = SituacaoDoRecado.Respondido;
        RespondidoEm = agora;
        return AndamentoDoRecado.Novo(Id, TipoDeAndamentoDoRecado.Resposta, r, null, autor, agora);
    }

    /// <summary>A recepção ligou de volta. Se falou com a pessoa, pode resolver no mesmo passo (com o que foi dito).</summary>
    public AndamentoDoRecado RegistrarRetorno(MeioDeContato meio, bool falou, string? resumo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao == SituacaoDoRecado.Resolvido)
        {
            throw new RegraVioladaException("Este recado já foi resolvido.", "situacao");
        }

        if (!Enum.IsDefined(meio))
        {
            throw new RegraVioladaException("Escolha por onde foi o retorno.", "meio");
        }

        var r = Limpo(resumo);
        if (r?.Length > DesfechoMaximo)
        {
            throw new RegraVioladaException($"O resumo passa de {DesfechoMaximo} caracteres.", "resumo");
        }

        var texto = falou ? r ?? "Falou com quem ligou." : r is null ? "Não conseguiu falar." : $"Não conseguiu falar: {r}";
        if (falou)
        {
            Resolver(r ?? "Retorno dado a quem ligou.", autor, agora);
        }

        return AndamentoDoRecado.Novo(Id, TipoDeAndamentoDoRecado.RetornoAQuemLigou, texto, meio, autor, agora);
    }

    public AndamentoDoRecado Resolver(string? desfecho, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Situacao == SituacaoDoRecado.Resolvido)
        {
            throw new RegraVioladaException("Este recado já foi resolvido.", "situacao");
        }

        var d = Limpo(desfecho) ?? throw new RegraVioladaException("Diga em poucas palavras como ficou (por exemplo: remarcado para terça).", "desfecho");
        if (d.Length > DesfechoMaximo)
        {
            throw new RegraVioladaException($"O desfecho passa de {DesfechoMaximo} caracteres.", "desfecho");
        }

        Situacao = SituacaoDoRecado.Resolvido;
        ResolvidoEm = agora;
        ResolvidoPorNome = autor.Nome;
        Desfecho = d;
        return AndamentoDoRecado.Novo(Id, TipoDeAndamentoDoRecado.Resolvido, d, null, autor, agora);
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

/// <summary>Um passo do recado (resposta, retorno a quem ligou, resolvido), com quem e quando. Só se acrescenta.</summary>
public sealed class AndamentoDoRecado
{
    private AndamentoDoRecado()
    {
        Texto = string.Empty;
        PorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid RecadoId { get; private set; }

    public TipoDeAndamentoDoRecado Tipo { get; private set; }

    public string Texto { get; private set; }

    public MeioDeContato? Meio { get; private set; }

    public DateTimeOffset Em { get; private set; }

    public Guid? PorId { get; private set; }

    public string PorNome { get; private set; }

    internal static AndamentoDoRecado Novo(Guid recadoId, TipoDeAndamentoDoRecado tipo, string texto, MeioDeContato? meio, Autor autor, DateTimeOffset agora) =>
        new() { Id = Guid.NewGuid(), RecadoId = recadoId, Tipo = tipo, Texto = texto, Meio = meio, Em = agora, PorId = autor.Id, PorNome = autor.Nome };
}

/// <summary>O que vale para os recados num lugar só: prazo sugerido, atraso, quem lê o conteúdo e os rótulos.</summary>
public static class RegrasDosRecados
{
    /// <summary>Recado urgente: resposta em 2 horas. Normal: até o fim do dia seguinte (18h). O formulário já vem com ele.</summary>
    public static DateTimeOffset PrazoSugerido(UrgenciaDoRecado urgencia, DateTimeOffset agora)
    {
        if (urgencia == UrgenciaDoRecado.Urgente)
        {
            return agora.AddHours(2);
        }

        var dia = agora.ToOffset(DiaEmBrasilia.Deslocamento);
        var amanha = DateOnly.FromDateTime(dia.DateTime).AddDays(1);
        if (amanha.DayOfWeek == DayOfWeek.Saturday) amanha = amanha.AddDays(2);
        if (amanha.DayOfWeek == DayOfWeek.Sunday) amanha = amanha.AddDays(1);
        return new DateTimeOffset(amanha.ToDateTime(new TimeOnly(18, 0)), DiaEmBrasilia.Deslocamento);
    }

    /// <summary>Atrasado: ainda pede alguém (aberto ou respondido sem retorno) e o prazo passou.</summary>
    public static bool Atrasado(Recado r, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Situacao != SituacaoDoRecado.Resolvido && agora > r.Prazo;
    }

    /// <summary>
    /// Quem lê o assunto e o texto. Recado comum: quem pode ver o recado. Recado sobre saúde: só quem anotou e o profissional
    /// destinatário (LGPD: dado sensível só para quem precisa). A resposta do profissional é escrita PARA a recepção passar
    /// adiante, e por isso aparece a quem acompanha o recado.
    /// </summary>
    public static bool LeOConteudo(Recado r, Guid? usuarioId, bool eODestinatario)
    {
        ArgumentNullException.ThrowIfNull(r);
        return !r.SobreSaude || eODestinatario || (usuarioId is not null && r.AnotadoPorId == usuarioId);
    }

    /// <summary>
    /// Quem recebe o recado: o profissional destinatário (o ligado à agenda dele) ou quem responde pela área (a recepção, a
    /// gerência, o faturamento, o financeiro). As áreas de quem entrou vêm das permissões dele (a aplicação traduz).
    /// </summary>
    public static bool Recebe(Recado r, Guid? meuProfissional, AreasDoRecado minhasAreas)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Destino switch
        {
            DestinoDoRecado.Profissional => meuProfissional is not null && r.ProfissionalId == meuProfissional,
            DestinoDoRecado.Recepcao => minhasAreas.HasFlag(AreasDoRecado.Recepcao),
            DestinoDoRecado.Gerencia => minhasAreas.HasFlag(AreasDoRecado.Gerencia),
            DestinoDoRecado.Faturamento => minhasAreas.HasFlag(AreasDoRecado.Faturamento),
            DestinoDoRecado.Financeiro => minhasAreas.HasFlag(AreasDoRecado.Financeiro),
            _ => false,
        };
    }

    public const string AssuntoReservado = "Assunto reservado (saúde)";

    public static string Rotulo(DestinoDoRecado d) => d switch
    {
        DestinoDoRecado.Profissional => "Profissional",
        DestinoDoRecado.Recepcao => "Recepção",
        DestinoDoRecado.Gerencia => "Gerência",
        DestinoDoRecado.Faturamento => "Faturamento",
        DestinoDoRecado.Financeiro => "Financeiro",
        _ => "—",
    };

    public static string Rotulo(SituacaoDoRecado s) => s switch
    {
        SituacaoDoRecado.Aberto => "Aguardando resposta",
        SituacaoDoRecado.Respondido => "Respondido: dar retorno",
        _ => "Resolvido",
    };
}
