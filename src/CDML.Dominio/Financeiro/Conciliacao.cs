using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CDML.Dominio.Financeiro;

/// <summary>Um arquivo de extrato importado, guardado como veio (o arquivo original fica no armazenamento).</summary>
public sealed class ExtratoImportado
{
    private ExtratoImportado()
    {
        NomeDoArquivo = string.Empty;
        ChaveDoArquivo = string.Empty;
        ImportadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContaFinanceiraId { get; private set; }

    public string NomeDoArquivo { get; private set; }

    public string ChaveDoArquivo { get; private set; }

    public DateOnly? Inicio { get; private set; }

    public DateOnly? Fim { get; private set; }

    public decimal? SaldoFinal { get; private set; }

    public int LinhasNovas { get; private set; }

    public int LinhasRepetidas { get; private set; }

    public int LinhasRecusadas { get; private set; }

    public DateTimeOffset ImportadoEm { get; private set; }

    public string ImportadoPorNome { get; private set; }

    public static ExtratoImportado Novo(Guid contaId, string nome, string chave, DateOnly? inicio, DateOnly? fim, decimal? saldoFinal, int novas, int repetidas, int recusadas, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        return new ExtratoImportado
        {
            Id = Guid.NewGuid(),
            ContaFinanceiraId = contaId,
            NomeDoArquivo = nome,
            ChaveDoArquivo = chave,
            Inicio = inicio,
            Fim = fim,
            SaldoFinal = saldoFinal,
            LinhasNovas = novas,
            LinhasRepetidas = repetidas,
            LinhasRecusadas = recusadas,
            ImportadoEm = agora,
            ImportadoPorNome = autor.Nome,
        };
    }
}

public enum SituacaoDaLinhaDoExtrato
{
    SemPar = 1,
    Conciliada = 2,

    /// <summary>Não pede lançamento (saldo anterior, linha informativa): com motivo.</summary>
    Ignorada = 3
}

/// <summary>
/// Uma linha do extrato como o banco mandou. A <see cref="ChaveDeDuplicidade"/> (única por conta)
/// impede importar a mesma linha duas vezes: é o identificador do banco (FITID) quando existe, ou
/// uma impressão de data, valor, descrição e documento com a ordem da repetição no arquivo.
/// </summary>
public sealed class LinhaDoExtrato
{
    private LinhaDoExtrato()
    {
        Descricao = string.Empty;
        ChaveDeDuplicidade = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContaFinanceiraId { get; private set; }

    public Guid ExtratoImportadoId { get; private set; }

    public DateOnly Data { get; private set; }

    public decimal Valor { get; private set; }

    public string Descricao { get; private set; }

    public string? IdentificadorNoBanco { get; private set; }

    public string? Documento { get; private set; }

    public decimal? SaldoApos { get; private set; }

    public string ChaveDeDuplicidade { get; private set; }

    public SituacaoDaLinhaDoExtrato Situacao { get; private set; }

    public DateTimeOffset? ResolvidaEm { get; private set; }

    public string? ResolvidaPorNome { get; private set; }

    public string? MotivoIgnorada { get; private set; }

    public static LinhaDoExtrato Nova(Guid contaId, Guid extratoId, DateOnly data, decimal valor, string descricao, string? identificador, string? documento, decimal? saldoApos, string chave) =>
        new()
        {
            Id = Guid.NewGuid(),
            ContaFinanceiraId = contaId,
            ExtratoImportadoId = extratoId,
            Data = data,
            Valor = valor,
            Descricao = descricao.Trim(),
            IdentificadorNoBanco = string.IsNullOrWhiteSpace(identificador) ? null : identificador.Trim(),
            Documento = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim(),
            SaldoApos = saldoApos,
            ChaveDeDuplicidade = chave,
            Situacao = SituacaoDaLinhaDoExtrato.SemPar,
        };

    /// <summary>
    /// Chaves de duplicidade das linhas de um arquivo, na ordem. Com identificador do banco: "id:" + ele.
    /// Sem: impressão do conteúdo + a ordem da repetição (duas linhas iguais no mesmo arquivo são duas
    /// linhas; reimportar o mesmo arquivo gera as mesmas chaves).
    /// </summary>
    public static IReadOnlyList<string> ChavesDe(IReadOnlyList<(DateOnly Data, decimal Valor, string Descricao, string? Identificador, string? Documento)> linhas)
    {
        ArgumentNullException.ThrowIfNull(linhas);
        var vistas = new Dictionary<string, int>();
        var chaves = new List<string>(linhas.Count);
        foreach (var l in linhas)
        {
            if (!string.IsNullOrWhiteSpace(l.Identificador))
            {
                chaves.Add("id:" + l.Identificador.Trim());
                continue;
            }

            var texto = string.Join('|', l.Data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), l.Valor.ToString("0.00", CultureInfo.InvariantCulture), TextoDeExtrato.Normalizar(l.Descricao), l.Documento?.Trim() ?? string.Empty);
            var impressao = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)))[..32];
            var n = vistas.GetValueOrDefault(impressao) + 1;
            vistas[impressao] = n;
            chaves.Add($"h:{impressao}:{n}");
        }

        return chaves;
    }

    public void MarcarConciliada(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        Situacao = SituacaoDaLinhaDoExtrato.Conciliada;
        ResolvidaEm = agora;
        ResolvidaPorNome = autor.Nome;
        MotivoIgnorada = null;
    }

    public void Ignorar(string motivo, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(motivo))
        {
            throw new RegraVioladaException("Diga por que esta linha não pede lançamento (ex.: \"saldo anterior\").", "motivo");
        }

        if (Situacao == SituacaoDaLinhaDoExtrato.Conciliada)
        {
            throw new RegraVioladaException("Esta linha já foi conferida: desfaça a conferência antes.", "linha");
        }

        Situacao = SituacaoDaLinhaDoExtrato.Ignorada;
        ResolvidaEm = agora;
        ResolvidaPorNome = autor.Nome;
        MotivoIgnorada = motivo.Trim();
    }

    public void Reabrir()
    {
        Situacao = SituacaoDaLinhaDoExtrato.SemPar;
        ResolvidaEm = null;
        ResolvidaPorNome = null;
        MotivoIgnorada = null;
    }
}

/// <summary>
/// Regra aprendida: depois que a pessoa classifica uma linha, linhas parecidas da mesma conta e do
/// mesmo sentido (entrada/saída) recebem a mesma categoria e contraparte como sugestão. Nunca lança
/// sozinha: só preenche, e a pessoa confirma.
/// </summary>
public sealed class RegraDeConciliacao
{
    private RegraDeConciliacao()
    {
        Padrao = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid ContaFinanceiraId { get; private set; }

    /// <summary>Texto normalizado da descrição, sem números (o que muda de uma linha para outra).</summary>
    public string Padrao { get; private set; }

    /// <summary>+1 entrada, −1 saída.</summary>
    public int Sentido { get; private set; }

    public Guid? CategoriaId { get; private set; }

    public Guid? ContraparteId { get; private set; }
    /// <summary>
    /// Só pela mescla de cadastros duplicados de paciente (a MESMA pessoa cadastrada duas vezes, decisão em
    /// docs/decisoes/recepcao.md): o registro passa para o cadastro que fica. Nada mais muda — valor, situação e trilha ficam.
    /// </summary>
    public void TransferirContraparte(Guid contraparteId) => ContraparteId = contraparteId;


    public int VezesUsada { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset UltimoUsoEm { get; private set; }

    public bool Ativa { get; private set; }

    public static RegraDeConciliacao Aprender(Guid contaId, string descricao, decimal valor, Guid? categoriaId, Guid? contraparteId, DateTimeOffset agora)
    {
        var padrao = TextoDeExtrato.Padrao(descricao);
        if (padrao.Length < 3)
        {
            throw new RegraVioladaException("A descrição da linha é curta demais para virar regra.", "descricao");
        }

        return new RegraDeConciliacao
        {
            Id = Guid.NewGuid(),
            ContaFinanceiraId = contaId,
            Padrao = padrao,
            Sentido = valor >= 0 ? 1 : -1,
            CategoriaId = categoriaId,
            ContraparteId = contraparteId,
            VezesUsada = 1,
            CriadaEm = agora,
            UltimoUsoEm = agora,
            Ativa = true,
        };
    }

    public bool Serve(string descricao, decimal valor) =>
        Ativa && (valor >= 0 ? 1 : -1) == Sentido && TextoDeExtrato.Padrao(descricao) == Padrao;

    public void Reforcar(Guid? categoriaId, Guid? contraparteId, DateTimeOffset agora)
    {
        CategoriaId = categoriaId ?? CategoriaId;
        ContraparteId = contraparteId ?? ContraparteId;
        VezesUsada++;
        UltimoUsoEm = agora;
        Ativa = true;
    }

    public void Desativar() => Ativa = false;
}

/// <summary>Normalização de texto de extrato: maiúsculas, sem acento, sem pontuação e espaços repetidos.</summary>
public static class TextoDeExtrato
{
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var semAcento = new StringBuilder();
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                semAcento.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
            }
        }

        return string.Join(' ', semAcento.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Normalizado e sem as palavras que só têm números (datas, códigos, valores).</summary>
    public static string Padrao(string? texto) =>
        string.Join(' ', Normalizar(texto).Split(' ').Where(p => !p.All(char.IsDigit)));

    /// <summary>Semelhança de 0 a 1 pelas palavras em comum (palavras de 3 letras ou mais).</summary>
    public static double Semelhanca(string? a, string? b)
    {
        var pa = Palavras(a);
        var pb = Palavras(b);
        if (pa.Count == 0 || pb.Count == 0)
        {
            return 0;
        }

        var comuns = pa.Intersect(pb).Count();
        return (double)comuns / Math.Min(pa.Count, pb.Count);
    }

    private static HashSet<string> Palavras(string? texto) =>
        Padrao(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length >= 3 && !Ruido.Contains(p)).ToHashSet();

    private static readonly HashSet<string> Ruido = ["PIX", "TED", "DOC", "PAG", "PAGTO", "PAGAMENTO", "RECEBIDO", "ENVIADO", "TRANSF", "TRANSFERENCIA", "BOLETO", "CRED", "DEB", "COMPRA", "DOS", "DAS", "LTDA"];
}

/// <summary>Um lançamento do sistema que pode ser o par de uma linha do extrato.</summary>
public sealed record CandidatoAPar(Guid MovimentoId, DateOnly Data, decimal Valor, string Descricao, string? NomeDaContraparte);

/// <summary>Sugestão de par, com a pontuação e o porquê em uma frase ("mesmo valor · lançado 1 dia depois").</summary>
public sealed record SugestaoDePar(Guid MovimentoId, int Pontos, string Motivo);

/// <summary>
/// Sugere pares entre linha do extrato e movimentos ainda não conciliados. Regra: o valor tem de
/// ser igual ao centavo; a data pode variar até a folga configurada; texto parecido (nome da
/// contraparte ou descrição) desempata. Nunca concilia sozinho: a pessoa confirma.
/// </summary>
public static class SugestorDeConciliacao
{
    public static IReadOnlyList<SugestaoDePar> Sugerir(decimal valor, DateOnly data, string descricao, IEnumerable<CandidatoAPar> candidatos, int toleranciaDias)
    {
        ArgumentNullException.ThrowIfNull(candidatos);
        var lista = new List<SugestaoDePar>();
        foreach (var c in candidatos)
        {
            if (c.Valor != valor)
            {
                continue;
            }

            var dias = c.Data.DayNumber - data.DayNumber;
            if (Math.Abs(dias) > toleranciaDias)
            {
                continue;
            }

            var texto = Math.Max(TextoDeExtrato.Semelhanca(descricao, c.NomeDaContraparte), TextoDeExtrato.Semelhanca(descricao, c.Descricao));
            var pontos = 60 + ((toleranciaDias - Math.Abs(dias)) * 20 / Math.Max(1, toleranciaDias)) + (int)Math.Round(texto * 20);
            var partes = new List<string> { "mesmo valor" };
            partes.Add(dias switch
            {
                0 => "mesma data",
                1 => "lançado 1 dia depois",
                -1 => "lançado 1 dia antes",
                > 1 => $"lançado {dias} dias depois",
                _ => $"lançado {-dias} dias antes",
            });
            if (texto >= 0.5)
            {
                partes.Add("nome parecido");
            }

            lista.Add(new SugestaoDePar(c.MovimentoId, Math.Min(100, pontos), string.Join(" · ", partes)));
        }

        return lista.OrderByDescending(s => s.Pontos).ToList();
    }
}
