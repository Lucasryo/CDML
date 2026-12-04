using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// O kit por diagnóstico do médico (dono, 22/11/2026): um nome ("Hipertensão – controle", "IVAS"), os CIDs que o acham e o que
/// ele repete naquele caso: o texto da evolução, os itens da receita com a posologia, as orientações, a lista de exames e o retorno
/// sugerido em dias. No atendimento, aplicar o kit só PREENCHE (rascunhos editáveis); nada é emitido nem assinado sozinho.
/// Do médico que criou; "compartilhar com a clínica" mostra aos colegas. Arquivar tira da lista.
/// </summary>
public sealed class KitDeDiagnostico
{
    public const int NomeMaximo = 80;
    public const int CidsMaximos = 6;
    public const int ItensMaximos = 20;
    public const int ExamesMaximos = 20;
    public const int LinhaMaxima = 300;
    public const int TextoMaximo = 4000;
    public const int OrientacoesMaximas = 1000;
    public const int RetornoMaximoEmDias = 365;

    private KitDeDiagnostico()
    {
        Nome = string.Empty;
        Cids = [];
        ItensDaReceita = [];
        Exames = [];
    }

    public Guid Id { get; private set; }

    public Guid ProfissionalId { get; private set; }

    /// <summary>Só pela junção de profissionais duplicados (v111): o vínculo passa para o cadastro que fica.</summary>
    public void TransferirProfissional(Guid para) => ProfissionalId = para;

    public string Nome { get; private set; }

    /// <summary>Os CIDs que acham o kit na busca do atendimento (maiúsculos, sem espaço: "I10", "J06.9").</summary>
    public string[] Cids { get; private set; }

    public string? TextoDaEvolucao { get; private set; }

    /// <summary>Os itens da receita, um por linha, com a posologia.</summary>
    public string[] ItensDaReceita { get; private set; }

    public string? Orientacoes { get; private set; }

    public string[] Exames { get; private set; }

    public int? RetornoEmDias { get; private set; }

    public bool Compartilhado { get; private set; }

    public bool Ativo { get; private set; }

    public DateTimeOffset AlteradoEm { get; private set; }

    public static KitDeDiagnostico Criar(Guid profissionalId, DadosDoKit dados, DateTimeOffset agora)
    {
        var k = new KitDeDiagnostico { Id = Guid.NewGuid(), ProfissionalId = profissionalId, Ativo = true };
        k.Alterar(dados, agora);
        return k;
    }

    /// <summary>Confere tudo de uma vez (cada erro no seu campo) e grava.</summary>
    public void Alterar(DadosDoKit dados, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var erros = new List<ErroDeCampo>();
        var nome = dados.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) erros.Add(new ErroDeCampo("nome", "Dê um nome ao kit (por exemplo: Hipertensão – controle)."));
        else if (nome.Length > NomeMaximo) erros.Add(new ErroDeCampo("nome", $"O nome tem até {NomeMaximo} caracteres."));

        var cids = Linhas(dados.Cids, pontoEVirgula: true).Select(c => c.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant()).Distinct().ToArray();
        if (cids.Length > CidsMaximos || cids.Any(c => c.Length is < 3 or > 8)) erros.Add(new ErroDeCampo("cids", $"Até {CidsMaximos} CIDs, como I10 ou J06.9."));

        var texto = Vazio(dados.TextoDaEvolucao);
        if (texto is { Length: > TextoMaximo }) erros.Add(new ErroDeCampo("textoDaEvolucao", $"O texto da evolução tem até {TextoMaximo} caracteres."));

        var itens = Linhas(dados.ItensDaReceita, pontoEVirgula: false).ToArray();
        if (itens.Length > ItensMaximos || itens.Any(i => i.Length > LinhaMaxima)) erros.Add(new ErroDeCampo("itensDaReceita", $"Até {ItensMaximos} itens, cada um com até {LinhaMaxima} caracteres."));

        var orientacoes = Vazio(dados.Orientacoes);
        if (orientacoes is { Length: > OrientacoesMaximas }) erros.Add(new ErroDeCampo("orientacoes", $"As orientações têm até {OrientacoesMaximas} caracteres."));

        var exames = Linhas(dados.Exames, pontoEVirgula: true).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (exames.Length > ExamesMaximos || exames.Any(e => e.Length > LinhaMaxima)) erros.Add(new ErroDeCampo("exames", $"Até {ExamesMaximos} exames, cada um com até {LinhaMaxima} caracteres."));

        if (dados.RetornoEmDias is { } r && (r < 1 || r > RetornoMaximoEmDias)) erros.Add(new ErroDeCampo("retornoEmDias", $"O retorno vai de 1 a {RetornoMaximoEmDias} dias."));

        if (erros.Count == 0 && texto is null && itens.Length == 0 && exames.Length == 0 && orientacoes is null && dados.RetornoEmDias is null)
        {
            erros.Add(new ErroDeCampo("textoDaEvolucao", "O kit precisa de alguma coisa: o texto da evolução, a receita, os exames, as orientações ou o retorno."));
        }

        if (erros.Count > 0) throw new RegrasVioladasException(erros);
        Nome = nome!;
        Cids = cids;
        TextoDaEvolucao = texto;
        ItensDaReceita = itens;
        Orientacoes = orientacoes;
        Exames = exames;
        RetornoEmDias = dados.RetornoEmDias;
        Compartilhado = dados.Compartilhado;
        AlteradoEm = agora;
    }

    public void Arquivar(DateTimeOffset agora)
    {
        Ativo = false;
        AlteradoEm = agora;
    }

    /// <summary>A busca do atendimento: pelo nome (trecho, sem diferença de maiúsculas) ou pelo CID (o começo: "J06" acha "J06.9").</summary>
    public bool Atende(string? busca)
    {
        var b = busca?.Trim();
        if (string.IsNullOrEmpty(b)) return true;
        var cid = b.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        return Nome.Contains(b, StringComparison.OrdinalIgnoreCase) || Cids.Any(c => c.StartsWith(cid, StringComparison.Ordinal));
    }

    /// <summary>Uma por linha; nos CIDs e nos exames, o ponto e vírgula também separa (na receita não: a posologia usa).</summary>
    private static IEnumerable<string> Linhas(IEnumerable<string>? linhas, bool pontoEVirgula) =>
        (linhas ?? []).SelectMany(l => (l ?? string.Empty).Split(pontoEVirgula ? ['\n', ';'] : ['\n'], StringSplitOptions.RemoveEmptyEntries))
            .Select(l => l.Trim()).Where(l => l.Length > 0);

    private static string? Vazio(string? s)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) ? null : t;
    }
}

/// <summary>O que o médico escreve no kit (linhas soltas; o domínio limpa e confere).</summary>
public sealed record DadosDoKit(string? Nome, IReadOnlyList<string>? Cids, string? TextoDaEvolucao, IReadOnlyList<string>? ItensDaReceita, string? Orientacoes,
    IReadOnlyList<string>? Exames, int? RetornoEmDias, bool Compartilhado);
