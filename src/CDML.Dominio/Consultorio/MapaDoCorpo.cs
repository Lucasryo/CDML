using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>O lado da região avaliada, quando a região tem dois lados (carótidas, pulmões, rins, pele).</summary>
public enum LadoDoCorpo
{
    Direito = 1,
    Esquerdo = 2,
    Ambos = 3,
}

/// <summary>Como a região está no exame de hoje (a cor do ponto no mapa e na folha).</summary>
public enum EstadoDaRegiao
{
    SemAlteracao = 1,
    Acompanhar = 2,
    Alterado = 3,
}

/// <summary>
/// Uma região do mapa do corpo (proposta aprovada pelo dono em 20/11/2026): a chave é a mesma do modelo 3D (BodyParts3D), o grupo
/// é o filtro da tela (cardio, abdome, pele; "corpo" é o resto), a ordem é a do corpo (de cima para baixo) e as frases prontas são
/// os achados mais comuns, para o médico escrever menos.
/// </summary>
public sealed record RegiaoDoCorpo(string Chave, string Nome, string Grupo, int Ordem, bool TemLado, IReadOnlyList<string> Frases);

/// <summary>As regiões do mapa do corpo, num lugar só (tela, folha, serviço e prévia usam esta lista).</summary>
public static class RegioesDoCorpo
{
    public const string Corpo = "corpo";
    public const string Cardio = "cardio";
    public const string Abdome = "abdome";
    public const string Pele = "pele";

    public static readonly IReadOnlyList<RegiaoDoCorpo> Todas =
    [
        new("cerebro", "Cérebro", Corpo, 1, false, ["Sem déficit neurológico focal.", "Pupilas isocóricas e fotorreagentes.", "Cefaleia sem sinais de alarme."]),
        new("carotidas", "Carótidas", Cardio, 2, true, ["Pulsos carotídeos simétricos, sem sopro.", "Sopro carotídeo.", "Placa ao Doppler, em acompanhamento."]),
        new("coracao", "Coração", Cardio, 3, false, ["Ritmo regular em 2 tempos, bulhas normofonéticas, sem sopros.", "Sopro sistólico.", "Ritmo irregular."]),
        new("pulmoes", "Pulmões", Cardio, 4, true, ["Murmúrio vesicular presente, sem ruídos adventícios.", "Sibilos.", "Estertores crepitantes."]),
        new("figado", "Fígado", Abdome, 5, false, ["Fígado não palpável.", "Hepatomegalia.", "Dor à palpação do hipocôndrio direito."]),
        new("estomago", "Estômago", Abdome, 6, false, ["Epigástrio indolor.", "Dor à palpação do epigástrio."]),
        new("rins", "Rins", Abdome, 7, true, ["Giordano negativo.", "Giordano positivo."]),
        new("intestinos", "Intestinos", Abdome, 8, false, ["Ruídos hidroaéreos presentes, abdome flácido e indolor.", "Distensão abdominal."]),
        new("pelve", "Bexiga e pelve", Abdome, 9, false, ["Hipogástrio indolor.", "Bexiga não palpável."]),
        new("pele", "Pele", Pele, 10, true, ["Pele íntegra, sem lesões.", "Nevo de bordas regulares.", "Lesão a acompanhar com foto."]),
    ];

    public static RegiaoDoCorpo? Achar(string? chave) => Todas.FirstOrDefault(r => string.Equals(r.Chave, chave, StringComparison.Ordinal));

    public static string Rotulo(EstadoDaRegiao e) => e switch
    {
        EstadoDaRegiao.SemAlteracao => "Sem alteração",
        EstadoDaRegiao.Acompanhar => "Acompanhar",
        EstadoDaRegiao.Alterado => "Alterado",
        _ => e.ToString(),
    };

    public static string Rotulo(LadoDoCorpo l) => l switch
    {
        LadoDoCorpo.Direito => "Direito",
        LadoDoCorpo.Esquerdo => "Esquerdo",
        LadoDoCorpo.Ambos => "Ambos",
        _ => l.ToString(),
    };
}

/// <summary>
/// O achado de uma região do corpo no exame físico de um atendimento ("Avaliar esta região"): uma por região e atendimento. Faz
/// parte da evolução: depois de finalizado (assinado), não muda mais; a correção entra como adendo, pela regra que já existe.
/// </summary>
public sealed class AchadoPorRegiao
{
    public const int AchadoMaximo = 500;
    public const int CondutaMaxima = 500;

    public const string FraseSemEstado = "Escolha o estado: sem alteração, acompanhar ou alterado.";

    private AchadoPorRegiao()
    {
        Regiao = string.Empty;
        Achado = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>v118 (A1): a recepção corrige o paciente do horário (o registro acompanha o atendimento); e a mescla de cadastros.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    /// <summary>A chave da região (RegioesDoCorpo).</summary>
    public string Regiao { get; private set; }

    public string Achado { get; private set; }

    public LadoDoCorpo? Lado { get; private set; }

    public EstadoDaRegiao Estado { get; private set; }

    public string? Conduta { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public DateTimeOffset? AlteradoEm { get; private set; }

    public string? AlteradoPorNome { get; private set; }

    public static AchadoPorRegiao Registrar(AtendimentoClinico atendimento, string? regiao, string? achado, LadoDoCorpo? lado, EstadoDaRegiao? estado, string? conduta,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        var r = ConferirRegiao(regiao);
        var a = new AchadoPorRegiao
        {
            Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, PacienteId = atendimento.PacienteId, ProfissionalId = atendimento.ProfissionalId, Regiao = r.Chave,
            RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
        a.Preencher(atendimento, r, achado, lado, estado, conduta);
        return a;
    }

    public void Alterar(AtendimentoClinico atendimento, string? achado, LadoDoCorpo? lado, EstadoDaRegiao? estado, string? conduta, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (atendimento.Id != AtendimentoId)
        {
            throw new RegraVioladaException("Este achado é de outro atendimento: recarregue a tela.", "regiao");
        }

        Preencher(atendimento, ConferirRegiao(Regiao), achado, lado, estado, conduta);
        AlteradoEm = agora;
        AlteradoPorNome = autor.Nome;
    }

    private void Preencher(AtendimentoClinico atendimento, RegiaoDoCorpo r, string? achado, LadoDoCorpo? lado, EstadoDaRegiao? estado, string? conduta)
    {
        if (atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: a correção do exame entra como adendo à evolução.", "atendimento");
        }

        Validar(r, achado, lado, estado, conduta);
    }

    private void Validar(RegiaoDoCorpo r, string? achado, LadoDoCorpo? lado, EstadoDaRegiao? estado, string? conduta) =>
        (Achado, Lado, Estado, Conduta) = Conferir(r, achado, lado, estado, conduta);

    /// <summary>A conferência do achado (avaliação e adendo): todos os erros de uma vez; devolve os valores limpos.</summary>
    internal static (string Achado, LadoDoCorpo? Lado, EstadoDaRegiao Estado, string? Conduta) Conferir(RegiaoDoCorpo r, string? achado, LadoDoCorpo? lado,
        EstadoDaRegiao? estado, string? conduta)
    {
        // Todos os erros de uma vez, cada um no seu campo.
        var erros = new List<ErroDeCampo>();
        var texto = achado?.Trim();
        if (string.IsNullOrEmpty(texto)) erros.Add(new ErroDeCampo("achado", "Escreva o achado ou escolha uma frase pronta."));
        else if (texto.Length > AchadoMaximo) erros.Add(new ErroDeCampo("achado", $"O achado tem até {AchadoMaximo} caracteres."));
        if (lado is { } l && (!r.TemLado || !Enum.IsDefined(l))) erros.Add(new ErroDeCampo("lado", $"{r.Nome}: sem lado para escolher."));
        // Sem estado pré-marcado (QA de Design, 20/11): "sem alteração" só quando o médico escolhe; em branco não grava.
        if (estado is not { } est || !Enum.IsDefined(est)) erros.Add(new ErroDeCampo("estado", FraseSemEstado));
        var c = conduta?.Trim();
        if (c is { Length: > CondutaMaxima }) erros.Add(new ErroDeCampo("conduta", $"A conduta tem até {CondutaMaxima} caracteres."));
        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        return (texto!, r.TemLado ? lado : null, estado!.Value, string.IsNullOrEmpty(c) ? null : c);
    }

    internal static RegiaoDoCorpo ConferirRegiao(string? regiao) =>
        RegioesDoCorpo.Achar(regiao) ?? throw new RegraVioladaException("Escolha a região no mapa do corpo.", "regiao");
}

/// <summary>
/// O adendo ao exame por região (dono, fase 2: "depois de assinada, vira adendo"): gravado depois de o atendimento ser finalizado,
/// pelo profissional que atendeu, com data, hora e autor. Nunca muda e nunca substitui o achado assinado: cada correção é um
/// adendo novo. O mapa pinta o estado do mais novo; a lista e a folha mostram o assinado e os adendos.
/// </summary>
public sealed class AdendoAoExamePorRegiao
{
    private AdendoAoExamePorRegiao()
    {
        Regiao = string.Empty;
        Achado = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    public Guid PacienteId { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    /// <summary>v118 (A1): a recepção corrige o paciente do horário (o registro acompanha o atendimento); e a mescla de cadastros.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;

    public string Regiao { get; private set; }

    public string Achado { get; private set; }

    public LadoDoCorpo? Lado { get; private set; }

    public EstadoDaRegiao Estado { get; private set; }

    public string? Conduta { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public static AdendoAoExamePorRegiao Registrar(AtendimentoClinico atendimento, string? regiao, string? achado, LadoDoCorpo? lado, EstadoDaRegiao? estado,
        string? conduta, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        if (!atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento ainda está aberto: avalie a região direto, sem adendo.", "atendimento");
        }

        var r = AchadoPorRegiao.ConferirRegiao(regiao);
        var (texto, l, e, c) = AchadoPorRegiao.Conferir(r, achado, lado, estado, conduta);
        return new AdendoAoExamePorRegiao
        {
            Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, PacienteId = atendimento.PacienteId, ProfissionalId = atendimento.ProfissionalId, Regiao = r.Chave,
            Achado = texto, Lado = l, Estado = e, Conduta = c, RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
    }
}

/// <summary>
/// O resultado de um exame do paciente, ligado ao órgão pelo tipo de exame do cadastro (fase 2 do mapa do corpo): a data em que
/// foi feito, quem laudou, a leitura (resumo do laudo) e, quando o tipo dá número, o valor que entra na série do gráfico.
/// Não se apaga nem muda: um resultado novo é outro registro.
/// </summary>
public sealed class ResultadoDeExame
{
    public const int ResumoMaximo = 1000;
    public const int LaudadoPorMaximo = 200;

    private ResultadoDeExame()
    {
        Resumo = string.Empty;
        RegistradoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>O tipo de exame do cadastro (TipoDeAtendimentoDaAgenda), que diz a região e a medida.</summary>
    public Guid TipoDeExameId { get; private set; }

    /// <summary>O atendimento em que foi lançado, quando há.</summary>
    public Guid? AtendimentoId { get; private set; }

    public DateOnly RealizadoEm { get; private set; }

    public decimal? Valor { get; private set; }

    public string Resumo { get; private set; }

    /// <summary>Quem assinou o laudo (pode ser de fora da clínica). Nulo: quem lançou.</summary>
    public string? LaudadoPor { get; private set; }

    public DateTimeOffset RegistradoEm { get; private set; }

    public string RegistradoPorNome { get; private set; }

    public static ResultadoDeExame Registrar(Guid pacienteId, Recepcao.TipoDeAtendimentoDaAgenda tipo, Guid? atendimentoId, DateOnly? realizadoEm, decimal? valor,
        string? resumo, string? laudadoPor, Autor autor, DateTimeOffset agora, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(tipo);
        ArgumentNullException.ThrowIfNull(autor);
        var erros = new List<ErroDeCampo>();
        if (tipo.RegiaoDoCorpo is null) erros.Add(new ErroDeCampo("exame", "Este exame não está ligado a uma região do corpo no cadastro."));
        if (realizadoEm is not { } data) erros.Add(new ErroDeCampo("realizadoEm", "Diga a data do exame."));
        else if (data > hoje) erros.Add(new ErroDeCampo("realizadoEm", "A data do exame não pode ser depois de hoje."));
        var texto = resumo?.Trim();
        if (string.IsNullOrEmpty(texto)) erros.Add(new ErroDeCampo("resumo", "Escreva a leitura do laudo (o resumo)."));
        else if (texto.Length > ResumoMaximo) erros.Add(new ErroDeCampo("resumo", $"A leitura tem até {ResumoMaximo} caracteres."));
        if (valor is not null && tipo.MedidaDaSerie is null) erros.Add(new ErroDeCampo("valor", "Este exame não tem medida em número no cadastro."));
        if (valor is < 0 or > 100000) erros.Add(new ErroDeCampo("valor", "Confira o valor."));
        var por = laudadoPor?.Trim();
        if (por is { Length: > LaudadoPorMaximo }) erros.Add(new ErroDeCampo("laudadoPor", $"O nome tem até {LaudadoPorMaximo} caracteres."));
        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        return new ResultadoDeExame
        {
            Id = Guid.NewGuid(), PacienteId = pacienteId, TipoDeExameId = tipo.Id, AtendimentoId = atendimentoId, RealizadoEm = realizadoEm!.Value, Valor = valor,
            Resumo = texto!, LaudadoPor = string.IsNullOrEmpty(por) ? null : por, RegistradoEm = agora, RegistradoPorNome = autor.Nome,
        };
    }

    /// <summary>Só pela mescla de cadastros duplicados.</summary>
    public void TransferirPaciente(Guid pacienteId) => PacienteId = pacienteId;
}
