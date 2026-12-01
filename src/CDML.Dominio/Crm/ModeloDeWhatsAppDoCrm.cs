using System.Text.RegularExpressions;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Crm;

/// <summary>Utilidade: ligada a um serviço que o paciente pediu (o horário dele). Marketing: relacionamento; a Meta cobra mais e
/// exige o aceite do paciente.</summary>
public enum CategoriaDoModeloDoCrm
{
    Utilidade = 1,
    Marketing = 2,
}

/// <summary>Para que o modelo serve. A confirmação e o lembrete são os que o CRM manda sozinho antes da consulta.</summary>
public enum FinalidadeDoModeloDoCrm
{
    ConfirmacaoDeConsulta = 1,
    LembreteDeConsulta = 2,
    Outro = 3,
    Retorno = 4,
    Reativacao = 5,

    /// <summary>v100: o texto que a recepção manda pelo próprio WhatsApp (wa.me) avisando o horário marcado. Nunca vai à Meta.</summary>
    AvisoPeloBalcao = 6,

    /// <summary>v100: o texto que a recepção manda pelo próprio WhatsApp (wa.me) pedindo a confirmação da presença. Nunca vai à Meta.</summary>
    ConfirmacaoPeloBalcao = 7,
}

/// <summary>
/// Um modelo de mensagem (template HSM) do CRM, cadastrado pela clínica no sistema e na Meta com o MESMO nome. O sistema manda
/// só o nome, o idioma e as variáveis nomeadas; o texto aprovado pela Meta é o que o paciente lê. As variáveis vêm de uma lista
/// fechada (<see cref="VariaveisPermitidas"/>): nenhuma é dado de saúde (LGPD).
/// </summary>
public sealed partial class ModeloDeWhatsAppDoCrm
{
    public const int NomeMaximo = 120;
    public const int CorpoMaximo = 1024;
    public const int BotoesMaximo = 300;

    /// <summary>As variáveis que o sistema sabe preencher, com o que cada uma é. Só o necessário para marcar presença.</summary>
    public static readonly IReadOnlyDictionary<string, string> VariaveisPermitidas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["primeiro_nome"] = "Primeiro nome do paciente",
        ["clinica"] = "Nome da clínica",
        ["profissional"] = "Nome do profissional",
        ["data"] = "Data da consulta (dd/mm/aaaa)",
        ["hora"] = "Hora da consulta (hh:mm)",
    };

    /// <summary>
    /// v100: o que só os textos do balcão (wa.me) podem usar, além das <see cref="VariaveisPermitidas"/>: o endereço da clínica e a
    /// natureza do horário ("consulta", "retorno"), nunca o tipo de atendimento (pode ser delicado). Os modelos que vão à Meta não
    /// usam: lá o sistema só preenche as cinco.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> VariaveisDoBalcao = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["endereco"] = "Endereço da clínica",
        ["atendimento"] = "Consulta ou retorno",
    };

    /// <summary>A finalidade é um texto do balcão (wa.me, a recepção manda pelo próprio WhatsApp), não um modelo da Meta.</summary>
    public static bool DoBalcao(FinalidadeDoModeloDoCrm f) => f is FinalidadeDoModeloDoCrm.AvisoPeloBalcao or FinalidadeDoModeloDoCrm.ConfirmacaoPeloBalcao;

    private ModeloDeWhatsAppDoCrm()
    {
        Nome = Idioma = Corpo = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>O nome como está na Meta: minúsculas, algarismos e "_" (regra da Meta).</summary>
    public string Nome { get; private set; }

    public string Idioma { get; private set; }

    public CategoriaDoModeloDoCrm Categoria { get; private set; }

    public FinalidadeDoModeloDoCrm Finalidade { get; private set; }

    /// <summary>O texto com as variáveis nomeadas, como se digita na Meta: "Olá, {{primeiro_nome}}!".</summary>
    public string Corpo { get; private set; }

    /// <summary>Os botões de resposta rápida, separados por "|", na ordem. Vazio: sem botões.</summary>
    public string? Botoes { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public string CriadoPorNome { get; private set; } = string.Empty;

    public DateTimeOffset? AlteradoEm { get; private set; }

    public uint Versao { get; private set; }

    public IReadOnlyList<string> Variaveis => VariaveisDo(Corpo);

    public IReadOnlyList<string> ListaDeBotoes => string.IsNullOrWhiteSpace(Botoes) ? [] : Botoes.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public static ModeloDeWhatsAppDoCrm Criar(string nome, string idioma, CategoriaDoModeloDoCrm categoria, FinalidadeDoModeloDoCrm finalidade, string corpo, string? botoes,
        Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        var m = new ModeloDeWhatsAppDoCrm { Id = Guid.NewGuid(), CriadoEm = agora, CriadoPorNome = autor.Nome, Ativo = true };
        m.Definir(nome, idioma, categoria, finalidade, corpo, botoes);
        return m;
    }

    public void Alterar(string nome, string idioma, CategoriaDoModeloDoCrm categoria, FinalidadeDoModeloDoCrm finalidade, string corpo, string? botoes, DateTimeOffset agora)
    {
        Definir(nome, idioma, categoria, finalidade, corpo, botoes);
        AlteradoEm = agora;
    }

    public void DefinirAtivo(bool ativo, DateTimeOffset agora)
    {
        Ativo = ativo;
        AlteradoEm = agora;
    }

    /// <summary>O texto com as variáveis preenchidas, como o paciente leria. Falta de variável é recusa (nunca vai em branco).</summary>
    public string Preencher(IReadOnlyDictionary<string, string> valores)
    {
        ArgumentNullException.ThrowIfNull(valores);
        var faltam = Variaveis.Where(v => !valores.TryGetValue(v, out var x) || string.IsNullOrWhiteSpace(x)).ToList();
        if (faltam.Count > 0)
        {
            throw new RegraVioladaException($"Falta preencher no modelo {Nome}: {string.Join(", ", faltam)}.", "variaveis");
        }

        return Variavel().Replace(Corpo, m => valores[m.Groups[1].Value].Trim());
    }

    public static IReadOnlyList<string> VariaveisDo(string corpo) =>
        Variavel().Matches(corpo ?? string.Empty).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();

    private void Definir(string nome, string idioma, CategoriaDoModeloDoCrm categoria, FinalidadeDoModeloDoCrm finalidade, string corpo, string? botoes)
    {
        var n = (nome ?? string.Empty).Trim();
        if (n.Length == 0 || n.Length > NomeMaximo || !NomeDaMeta().IsMatch(n))
        {
            throw new RegraVioladaException("O nome é o mesmo da Meta: só letras minúsculas, algarismos e \"_\" (ex.: confirmacao_de_consulta).", "nome");
        }

        var i = (idioma ?? string.Empty).Trim();
        if (!IdiomaDaMeta().IsMatch(i))
        {
            throw new RegraVioladaException("Informe o idioma como na Meta (ex.: pt_BR).", "idioma");
        }

        if (!Enum.IsDefined(categoria))
        {
            throw new RegraVioladaException("Escolha a categoria: utilidade ou marketing.", "categoria");
        }

        if (!Enum.IsDefined(finalidade))
        {
            throw new RegraVioladaException("Escolha para que o modelo serve.", "finalidade");
        }

        var c = (corpo ?? string.Empty).Trim();
        if (c.Length == 0 || c.Length > CorpoMaximo)
        {
            throw new RegraVioladaException($"Escreva o texto do modelo (até {CorpoMaximo} caracteres).", "corpo");
        }

        var aceitas = DoBalcao(finalidade) ? VariaveisPermitidas.Keys.Concat(VariaveisDoBalcao.Keys).ToList() : VariaveisPermitidas.Keys.ToList();
        var desconhecidas = VariaveisDo(c).Where(v => !aceitas.Contains(v)).ToList();
        if (desconhecidas.Count > 0)
        {
            throw new RegraVioladaException($"Variável que o sistema não preenche: {string.Join(", ", desconhecidas)}. Use: {string.Join(", ", aceitas)}.", "corpo");
        }

        var b = string.IsNullOrWhiteSpace(botoes) ? null : string.Join('|', botoes.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        if (b is { Length: > BotoesMaximo })
        {
            throw new RegraVioladaException("Botões demais: até 3 respostas curtas.", "botoes");
        }

        if (b is not null && b.Split('|').Length > 3)
        {
            throw new RegraVioladaException("A Meta aceita até 3 botões de resposta rápida.", "botoes");
        }

        (Nome, Idioma, Categoria, Finalidade, Corpo, Botoes) = (n, i, categoria, finalidade, c, b);
    }

    [GeneratedRegex(@"\{\{\s*([a-z0-9_]+)\s*\}\}")]
    private static partial Regex Variavel();

    [GeneratedRegex("^[a-z0-9_]+$")]
    private static partial Regex NomeDaMeta();

    [GeneratedRegex("^[a-z]{2}(_[A-Z]{2})?$")]
    private static partial Regex IdiomaDaMeta();
}
