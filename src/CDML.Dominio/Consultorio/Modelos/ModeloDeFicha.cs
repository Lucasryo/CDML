using System.Globalization;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>Onde o modelo de ficha entra no atendimento.</summary>
public enum UsoDoModeloDeFicha
{
    Anamnese = 1,
    Evolucao = 2,
}

/// <summary>O tipo de um campo do modelo: o que a tela desenha e o que a resposta aceita.</summary>
public enum TipoDeCampo
{
    Texto = 1,
    SimNao = 2,
    Numero = 3,
}

/// <summary>Um campo do modelo de ficha ("Fuma?", sim/não; "Glicemia", número, mg/dL).</summary>
public sealed class CampoDoModelo
{
    public const int RotuloMaximo = 60;
    public const int UnidadeMaxima = 12;

    private CampoDoModelo()
    {
        Rotulo = string.Empty;
    }

    public int Ordem { get; private set; }

    public string Rotulo { get; private set; }

    public TipoDeCampo Tipo { get; private set; }

    /// <summary>Só no número: mg/dL, cm, kg…</summary>
    public string? Unidade { get; private set; }

    public static CampoDoModelo Criar(int ordem, string? rotulo, TipoDeCampo tipo, string? unidade)
    {
        if (!Enum.IsDefined(tipo))
        {
            throw new RegraVioladaException($"O campo {ordem} está sem tipo: texto, sim/não ou número.", "campos");
        }

        var r = RegrasDoConsultorio.Texto(rotulo, RotuloMaximo, "campos", $"O nome do campo {ordem}")
            ?? throw new RegraVioladaException($"Dê um nome ao campo {ordem} (por exemplo: Fuma?).", "campos");
        var u = tipo == TipoDeCampo.Numero ? RegrasDoConsultorio.Texto(unidade, UnidadeMaxima, "campos", $"A unidade do campo {ordem}") : null;
        return new CampoDoModelo { Ordem = ordem, Rotulo = r, Tipo = tipo, Unidade = u };
    }
}

/// <summary>
/// Um modelo de anamnese ou de evolução com campos simples (texto, sim/não, número). É do profissional que criou; com a
/// especialidade marcada, vale também para todos os profissionais dessa especialidade. Arquivar tira da lista; as fichas já
/// preenchidas guardam os próprios campos e não mudam.
/// </summary>
public sealed class ModeloDeFicha
{
    public const int NomeMaximo = 80;
    public const int CamposMaximos = 30;

    private readonly List<CampoDoModelo> _campos = [];

    private ModeloDeFicha()
    {
        Nome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public UsoDoModeloDeFicha Uso { get; private set; }

    public string Nome { get; private set; }

    /// <summary>Nula: só o profissional que criou usa. Preenchida: todos os profissionais dessa especialidade usam.</summary>
    public string? Especialidade { get; private set; }

    public IReadOnlyList<CampoDoModelo> Campos => _campos;

    public bool Ativo { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    public static ModeloDeFicha Criar(Guid profissionalId, UsoDoModeloDeFicha uso, string? nome, string? especialidade,
        IEnumerable<(string? Rotulo, TipoDeCampo Tipo, string? Unidade)>? campos, DateTimeOffset agora)
    {
        if (!Enum.IsDefined(uso))
        {
            throw new RegraVioladaException("Escolha se o modelo é de anamnese ou de evolução.", "uso");
        }

        var m = new ModeloDeFicha { Id = Guid.NewGuid(), ProfissionalId = profissionalId, Uso = uso, Ativo = true };
        m.Alterar(nome, especialidade, campos, agora);
        return m;
    }

    public void Alterar(string? nome, string? especialidade, IEnumerable<(string? Rotulo, TipoDeCampo Tipo, string? Unidade)>? campos, DateTimeOffset agora)
    {
        var n = RegrasDoConsultorio.Texto(nome, NomeMaximo, "nome", "O nome do modelo")
            ?? throw new RegraVioladaException("Dê um nome ao modelo (por exemplo: Primeira consulta de cardiologia).", "nome");
        var lista = (campos ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Rotulo)).ToList();
        if (lista.Count == 0)
        {
            throw new RegraVioladaException("O modelo precisa de pelo menos um campo.", "campos");
        }

        if (lista.Count > CamposMaximos)
        {
            throw new RegraVioladaException($"O modelo passa de {CamposMaximos} campos: divida em dois.", "campos");
        }

        var novos = lista.Select((c, i) => CampoDoModelo.Criar(i + 1, c.Rotulo, c.Tipo, c.Unidade)).ToList();
        var repetido = novos.GroupBy(c => c.Rotulo, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
        {
            throw new RegraVioladaException($"Dois campos com o nome \"{repetido.Key}\": troque um deles.", "campos");
        }

        Nome = n;
        Especialidade = RegrasDoConsultorio.Texto(especialidade, DocumentoClinico.EspecialidadeMaxima, "especialidade", "A especialidade");
        _campos.Clear();
        _campos.AddRange(novos);
        AlteradoEm = agora;
    }

    public void Arquivar(DateTimeOffset agora)
    {
        Ativo = false;
        AlteradoEm = agora;
    }

    /// <summary>Quem pode usar: o dono, ou quem é da especialidade marcada.</summary>
    public bool ServePara(Guid profissionalId, string? especialidadeDoProfissional) =>
        Ativo && (ProfissionalId == profissionalId
            || (Especialidade is not null && especialidadeDoProfissional is not null && string.Equals(Especialidade, especialidadeDoProfissional, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>Uma resposta da ficha, com o campo copiado do modelo (o modelo pode mudar depois; a ficha não).</summary>
public sealed class RespostaDaFicha
{
    private RespostaDaFicha()
    {
        Rotulo = string.Empty;
    }

    public int Ordem { get; private set; }

    public string Rotulo { get; private set; }

    public TipoDeCampo Tipo { get; private set; }

    public string? Unidade { get; private set; }

    /// <summary>"sim"/"não", o número em pt-BR ("36,5") ou o texto. Nulo: não preenchido.</summary>
    public string? Valor { get; private set; }

    internal static RespostaDaFicha De(CampoDoModelo campo, string? valor) =>
        new() { Ordem = campo.Ordem, Rotulo = campo.Rotulo, Tipo = campo.Tipo, Unidade = campo.Unidade, Valor = valor };
}

/// <summary>
/// A ficha estruturada de um atendimento (uma de anamnese e uma de evolução). Grava quantas vezes quiser enquanto o
/// atendimento está aberto; finalizado, fica como está, como a evolução.
/// </summary>
public sealed class FichaPreenchida
{
    public const int TextoMaximo = 500;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");
    private readonly List<RespostaDaFicha> _respostas = [];

    private FichaPreenchida()
    {
        ModeloNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    public UsoDoModeloDeFicha Uso { get; private set; }

    public Guid ModeloId { get; private set; }

    public string ModeloNome { get; private set; }

    public IReadOnlyList<RespostaDaFicha> Respostas => _respostas;

    public DateTimeOffset AlteradaEm { get; private set; }

    public static FichaPreenchida Nova(AtendimentoClinico atendimento, UsoDoModeloDeFicha uso)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        return new FichaPreenchida { Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, Uso = uso };
    }

    /// <summary>Grava as respostas pelo modelo (troca o modelo, se for outro). A resposta vem pelo nome do campo.</summary>
    public void Preencher(AtendimentoClinico atendimento, ModeloDeFicha modelo, IReadOnlyDictionary<string, string?> respostas, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(modelo);
        ArgumentNullException.ThrowIfNull(respostas);
        if (atendimento.Id != AtendimentoId)
        {
            throw new RegraVioladaException("A ficha é de outro atendimento: recarregue a tela.", "modelo");
        }

        if (atendimento.Finalizado)
        {
            throw new RegraVioladaException("O atendimento já foi finalizado: a ficha não muda mais. Acrescente um adendo.", "modelo");
        }

        if (modelo.Uso != Uso)
        {
            throw new RegraVioladaException(Uso == UsoDoModeloDeFicha.Anamnese ? "Este modelo é de evolução: escolha um de anamnese." : "Este modelo é de anamnese: escolha um de evolução.", "modelo");
        }

        var lidas = new Dictionary<string, string?>(respostas, StringComparer.OrdinalIgnoreCase);
        var novas = modelo.Campos.OrderBy(c => c.Ordem)
            .Select(c => RespostaDaFicha.De(c, Normalizar(c, lidas.GetValueOrDefault(c.Rotulo))))
            .ToList();
        ModeloId = modelo.Id;
        ModeloNome = modelo.Nome;
        _respostas.Clear();
        _respostas.AddRange(novas);
        AlteradaEm = agora;
    }

    /// <summary>As respostas preenchidas numa linha ("Fuma?: não · Glicemia: 98 mg/dL"); nulo quando nada foi preenchido.</summary>
    public static string? Resumo(IEnumerable<(string Rotulo, string? Valor, string? Unidade)> respostas)
    {
        var partes = respostas.Where(r => !string.IsNullOrWhiteSpace(r.Valor))
            .Select(r => $"{r.Rotulo.TrimEnd(':')}: {r.Valor}{(r.Unidade is null ? null : " " + r.Unidade)}")
            .ToList();
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    /// <summary>Confere a resposta pelo tipo do campo e devolve como ela fica gravada.</summary>
    public static string? Normalizar(CampoDoModelo campo, string? valor)
    {
        ArgumentNullException.ThrowIfNull(campo);
        var v = valor?.Trim();
        if (string.IsNullOrEmpty(v))
        {
            return null;
        }

        switch (campo.Tipo)
        {
            case TipoDeCampo.SimNao:
                var s = v.ToLowerInvariant();
                return s is "sim" or "s" or "true" ? "sim"
                    : s is "não" or "nao" or "n" or "false" ? "não"
                    : throw new RegraVioladaException($"{campo.Rotulo}: responda sim ou não.", "respostas");
            case TipoDeCampo.Numero:
                return decimal.TryParse(v, NumberStyles.Number, PtBr, out var n)
                    ? n.ToString("0.##", PtBr)
                    : throw new RegraVioladaException($"{campo.Rotulo}: só o número (por exemplo: 36,5).", "respostas");
            default:
                return v.Length > TextoMaximo
                    ? throw new RegraVioladaException($"{campo.Rotulo} passa de {TextoMaximo} caracteres: resuma ou use a evolução.", "respostas")
                    : v;
        }
    }
}
