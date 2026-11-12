using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Extrato;

/// <summary>
/// Lê OFX 1.x (SGML, com ou sem fechamento das tags de valor) e 2.x (XML), de conta corrente
/// (BANKMSGSRSV1/STMTRS) e de cartão de crédito (CREDITCARDMSGSRSV1/CCSTMTRS). Nunca lança
/// exceção por arquivo ruim: devolve a prévia com as linhas recusadas e o motivo.
/// <para>Variações toleradas (cada uma com arquivo de exemplo fictício nos testes):</para>
/// <list type="bullet">
/// <item>codificação declarada (USASCII/1252, ISO-8859-1, UTF-8) e declaração errada (diz 1252, manda UTF-8);</item>
/// <item>linhas em branco ou BOM antes do cabeçalho; cabeçalho SGML e corpo com tags fechadas, ou tudo misturado;</item>
/// <item>datas só com dia, com hora, com milissegundos e com fuso entre colchetes ([-3:BRT], [-03:EST], [0:GMT]);
/// o dia vale como o banco escreveu: o fuso é lido mas não muda o dia;</item>
/// <item>valor com ponto (padrão) e, fora do padrão, com vírgula decimal e milhar;</item>
/// <item>o sinal do valor manda, não o TRNTYPE (há banco que usa PAYMENT, OTHER ou CHECK para tudo);</item>
/// <item>STMTTRN sem fechamento (o próximo &lt;STMTTRN&gt; fecha o anterior) e "&lt;" solto dentro de texto;</item>
/// <item>FITID vazio (fica sem identificador) e FITID repetido no mesmo arquivo (ganha "#2", "#3"…, para não sumir com lançamento);</item>
/// <item>linhas de saldo e de valor zero que alguns bancos põem como lançamento (recusadas com o motivo);</item>
/// <item>arquivo cortado no meio (lê o que veio inteiro) e mais de uma conta no arquivo (lê a primeira e avisa).</item>
/// </list>
/// </summary>
internal static partial class LeitorOfx
{
    /// <summary>Agregados do OFX: mesmo sem fechamento (arquivo cortado), abrem um grupo.</summary>
    private static readonly HashSet<string> Agregados = new(StringComparer.Ordinal)
    {
        "OFX", "SIGNONMSGSRSV1", "SONRS", "STATUS", "FI", "BANKMSGSRSV1", "STMTTRNRS", "STMTRS",
        "BANKACCTFROM", "BANKACCTTO", "CCACCTFROM", "CCACCTTO", "BANKTRANLIST", "STMTTRN", "PAYEE",
        "LEDGERBAL", "AVAILBAL", "BALLIST", "BAL", "CURRENCY", "ORIGCURRENCY", "CREDITCARDMSGSRSV1",
        "CCSTMTTRNRS", "CCSTMTRS",
    };

    public static PreviaDeExtrato Ler(byte[] bytes)
    {
        var texto = Leitura.Decodificar(bytes, CodificacaoDeclarada(bytes));
        var inicio = OfxInicio().Match(texto);
        if (!inicio.Success)
        {
            return Vazia("Este arquivo não é um extrato OFX. No site ou aplicativo do banco, exporte o extrato no formato OFX (às vezes chamado de \"Money\" ou \"Quicken\").");
        }

        var raiz = MontarArvore(texto, inicio.Index);
        var extratos = raiz.Descendentes().Where(n => n.Nome is "STMTRS" or "CCSTMTRS").ToList();
        var recusadas = new List<LinhaRecusada>();

        No extrato;
        if (extratos.Count == 0)
        {
            if (!raiz.Descendentes().Any(n => n.Nome == "STMTTRN"))
            {
                return Vazia("Não encontrei lançamentos neste OFX. Confira se escolheu o período certo ao exportar o extrato.");
            }

            extrato = raiz;
        }
        else
        {
            extrato = extratos[0];
            var outras = extratos.Skip(1).Select(Conta).Where(c => c != Conta(extrato)).Distinct().ToList();
            if (outras.Count > 0)
            {
                recusadas.Add(new LinhaRecusada(extratos[1].Linha, string.Empty,
                    $"O arquivo traz mais de uma conta; só a primeira ({Conta(extrato) ?? "sem número"}) foi lida. Exporte uma conta por arquivo para importar as outras."));
            }
            else
            {
                // A mesma conta repetida em blocos (alguns bancos quebram por mês): junta tudo.
                extrato = new No("JUNCAO", null, extrato.Linha, 0, 0) { Filhos = { extratos[0] } };
                foreach (var outro in extratos.Skip(1))
                {
                    extrato.Filhos.Add(outro);
                }
            }
        }

        var principal = extratos.Count > 0 ? extratos[0] : raiz;
        var transacoes = extrato.Descendentes().Where(n => n.Nome == "STMTTRN").ToList();
        var lidas = new List<LinhaDeExtrato>();
        foreach (var t in transacoes)
        {
            var conteudo = Leitura.Resumir(texto[t.Inicio..Math.Min(texto.Length, Math.Max(t.Fim, t.Inicio))]);
            var (linha, motivo) = LerTransacao(t);
            if (linha is null)
            {
                recusadas.Add(new LinhaRecusada(t.Linha, conteudo, motivo!));
            }
            else
            {
                lidas.Add(linha);
            }
        }

        var linhas = TornarIdentificadoresUnicos(lidas).ToList();

        var lista = principal.Primeiro("BANKTRANLIST");
        var inicioDoPeriodo = Data(lista?.Valor("DTSTART"));
        var fimDoPeriodo = Data(lista?.Valor("DTEND"));
        if (linhas.Count > 0)
        {
            inicioDoPeriodo ??= linhas.Min(l => l.Data);
            fimDoPeriodo ??= linhas.Max(l => l.Data);
        }

        var saldo = principal.Primeiro("LEDGERBAL")?.Valor("BALAMT");
        var contaBancaria = principal.Primeiro("BANKACCTFROM") ?? principal.Primeiro("CCACCTFROM");

        if (linhas.Count == 0 && recusadas.Count == 0)
        {
            recusadas.Add(new LinhaRecusada(0, string.Empty, "O OFX não tem lançamentos no período exportado."));
        }

        return new PreviaDeExtrato(
            Vazio(contaBancaria?.Valor("BANKID")) ?? Vazio(raiz.Primeiro("FI")?.Valor("ORG")),
            Vazio(contaBancaria?.Valor("BRANCHID")),
            Vazio(contaBancaria?.Valor("ACCTID")),
            inicioDoPeriodo,
            fimDoPeriodo,
            Leitura.Valor(saldo, pontoEhDecimal: true),
            linhas,
            recusadas.OrderBy(r => r.NumeroDaLinha).ToList());
    }

    private static (LinhaDeExtrato? Linha, string? Motivo) LerTransacao(No t)
    {
        var textoDaData = t.Valor("DTPOSTED") ?? t.Valor("DTUSER");
        if (string.IsNullOrWhiteSpace(textoDaData))
        {
            return (null, "Lançamento sem data (DTPOSTED).");
        }

        var data = Data(textoDaData);
        if (data is null)
        {
            return (null, $"Data \"{textoDaData.Trim()}\" inválida: o OFX usa AAAAMMDD.");
        }

        var textoDoValor = t.Valor("TRNAMT");
        if (string.IsNullOrWhiteSpace(textoDoValor))
        {
            return (null, "Lançamento sem valor (TRNAMT).");
        }

        var valor = Leitura.Valor(textoDoValor, pontoEhDecimal: true);
        if (valor is null)
        {
            return (null, $"Valor \"{textoDoValor.Trim()}\" não é um número.");
        }

        var nome = Vazio(t.Valor("NAME"));
        var memo = Vazio(t.Valor("MEMO"));
        var descricao = (nome, memo) switch
        {
            (null, null) => "Sem descrição no extrato",
            (null, _) => memo!,
            (_, null) => nome!,
            _ when memo!.Contains(nome!, StringComparison.OrdinalIgnoreCase) => memo,
            _ when nome!.Contains(memo!, StringComparison.OrdinalIgnoreCase) => nome,
            _ => $"{nome} - {memo}",
        };

        if (Leitura.EhLinhaDeSaldo(descricao))
        {
            return (null, "Linha de saldo, não é movimento: ignorada.");
        }

        if (valor == 0)
        {
            return (null, "Valor zero: linha informativa, não é movimento.");
        }

        if (decimal.Round(valor.Value, 2) != valor)
        {
            return (null, $"Valor \"{textoDoValor.Trim()}\" tem mais de duas casas decimais.");
        }

        return (new LinhaDeExtrato(
            data.Value,
            valor.Value,
            descricao,
            Vazio(t.Valor("FITID")),
            Vazio(t.Valor("CHECKNUM")) ?? Vazio(t.Valor("REFNUM")),
            null), null);
    }

    private static IEnumerable<LinhaDeExtrato> TornarIdentificadoresUnicos(IEnumerable<LinhaDeExtrato> linhas)
    {
        var vistos = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var linha in linhas)
        {
            if (linha.IdentificadorNoBanco is not { } id)
            {
                yield return linha;
                continue;
            }

            vistos[id] = vistos.TryGetValue(id, out var n) ? n + 1 : 1;
            yield return vistos[id] == 1 ? linha : linha with { IdentificadorNoBanco = $"{id}#{vistos[id]}" };
        }
    }

    /// <summary>AAAAMMDD[HHMMSS[.XXX]][[fuso:nome]]. O dia vale como está escrito.</summary>
    public static DateOnly? Data(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        var m = DataOfx().Match(texto.Trim());
        if (!m.Success)
        {
            return null;
        }

        var ano = int.Parse(m.Groups["a"].ValueSpan, CultureInfo.InvariantCulture);
        var mes = int.Parse(m.Groups["m"].ValueSpan, CultureInfo.InvariantCulture);
        var dia = int.Parse(m.Groups["d"].ValueSpan, CultureInfo.InvariantCulture);
        if (ano < 1900 || mes is < 1 or > 12 || dia < 1 || dia > DateTime.DaysInMonth(ano, mes))
        {
            return null;
        }

        return new DateOnly(ano, mes, dia);
    }

    private static Encoding? CodificacaoDeclarada(byte[] bytes)
    {
        var cabecalho = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 600)).ToUpperInvariant();
        if (cabecalho.Contains("ENCODING=\"UTF-8\"", StringComparison.Ordinal) || cabecalho.Contains("ENCODING:UTF-8", StringComparison.Ordinal) || cabecalho.Contains("ENCODING:UTF8", StringComparison.Ordinal))
        {
            return Encoding.UTF8;
        }

        if (cabecalho.Contains("8859-1", StringComparison.Ordinal) || cabecalho.Contains("LATIN1", StringComparison.Ordinal))
        {
            return Encoding.Latin1;
        }

        return Leitura.Windows1252;
    }

    private static PreviaDeExtrato Vazia(string motivo) =>
        new(null, null, null, null, null, null, [], [new LinhaRecusada(0, string.Empty, motivo)]);

    private static string? Conta(No extrato) =>
        (extrato.Primeiro("BANKACCTFROM") ?? extrato.Primeiro("CCACCTFROM"))?.Valor("ACCTID")?.Trim();

    private static string? Vazio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    // ---------------------------------------------------------------- árvore

    /// <summary>
    /// Monta a árvore aceitando SGML e XML ao mesmo tempo: tag seguida de texto é folha (com ou sem
    /// fechamento); tag seguida de outra tag é agregado se for um agregado conhecido do OFX ou se
    /// for fechada mais adiante, e folha vazia se não (ex.: "&lt;FITID&gt;" sem valor no SGML);
    /// fechamento fecha até o agregado de mesmo nome e é ignorado se não houver nenhum aberto.
    /// </summary>
    private static No MontarArvore(string texto, int inicio)
    {
        var tokens = Tokenizar(texto, inicio);
        var ultimoFechamento = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var k = 0; k < tokens.Count; k++)
        {
            if (tokens[k].Tipo == TipoDeToken.Fecha)
            {
                ultimoFechamento[tokens[k].Nome] = k;
            }
        }

        var raiz = new No("#RAIZ", null, 1, inicio, texto.Length);
        var pilha = new Stack<No>();
        pilha.Push(raiz);

        for (var i = 0; i < tokens.Count; i++)
        {
            var tk = tokens[i];
            if (tk.Tipo == TipoDeToken.Fecha)
            {
                if (pilha.Any(n => n.Nome == tk.Nome))
                {
                    while (pilha.Peek().Nome != tk.Nome)
                    {
                        var aberto = pilha.Pop();
                        aberto.Fim = tk.Posicao;
                    }

                    var fechado = pilha.Pop();
                    fechado.Fim = tk.Fim;
                }

                continue;
            }

            if (tk.Tipo != TipoDeToken.Abre)
            {
                continue;
            }

            var proximo = i + 1 < tokens.Count ? tokens[i + 1] : null;
            if (tk.AutoFechada)
            {
                pilha.Peek().Filhos.Add(new No(tk.Nome, string.Empty, tk.Linha, tk.Posicao, tk.Fim));
            }
            else if (proximo is { Tipo: TipoDeToken.Texto })
            {
                var folha = new No(tk.Nome, WebUtility.HtmlDecode(proximo.Texto.Trim()), tk.Linha, tk.Posicao, proximo.Fim);
                pilha.Peek().Filhos.Add(folha);
                i++;
                if (i + 1 < tokens.Count && tokens[i + 1] is { Tipo: TipoDeToken.Fecha } f && f.Nome == tk.Nome)
                {
                    folha.Fim = f.Fim;
                    i++;
                }
            }
            else if (proximo is { Tipo: TipoDeToken.Fecha } fecha && fecha.Nome == tk.Nome)
            {
                pilha.Peek().Filhos.Add(new No(tk.Nome, string.Empty, tk.Linha, tk.Posicao, fecha.Fim));
                i++;
            }
            else if (!Agregados.Contains(tk.Nome) && (!ultimoFechamento.TryGetValue(tk.Nome, out var ultimo) || ultimo < i))
            {
                pilha.Peek().Filhos.Add(new No(tk.Nome, string.Empty, tk.Linha, tk.Posicao, tk.Fim));
            }
            else
            {
                // SGML sem </STMTTRN>: o próximo <STMTTRN> fecha o anterior, em vez de entrar nele.
                if (tk.Nome == "STMTTRN" && pilha.Any(n => n.Nome == "STMTTRN"))
                {
                    No aberto;
                    do
                    {
                        aberto = pilha.Pop();
                        aberto.Fim = tk.Posicao;
                    }
                    while (aberto.Nome != "STMTTRN");
                }

                var agregado = new No(tk.Nome, null, tk.Linha, tk.Posicao, texto.Length);
                pilha.Peek().Filhos.Add(agregado);
                pilha.Push(agregado);
            }
        }

        return raiz;
    }

    private static List<Token> Tokenizar(string texto, int inicio)
    {
        var tokens = new List<Token>();
        var linha = 1 + CountNewLines(texto, 0, inicio);
        var i = inicio;
        while (i < texto.Length)
        {
            // "<" só abre tag se vier seguido de letra, "/", "?" ou "!"; senão é texto ("A<B" num MEMO).
            if (texto[i] == '<' && i + 1 < texto.Length && (char.IsAsciiLetter(texto[i + 1]) || texto[i + 1] is '/' or '?' or '!'))
            {
                if (string.CompareOrdinal(texto, i, "<!--", 0, 4) == 0)
                {
                    var fimComentario = texto.IndexOf("-->", i, StringComparison.Ordinal);
                    var ate = fimComentario < 0 ? texto.Length : fimComentario + 3;
                    linha += CountNewLines(texto, i, ate);
                    i = ate;
                    continue;
                }

                var fim = texto.IndexOf('>', i);
                if (fim < 0)
                {
                    break; // arquivo cortado no meio de uma tag
                }

                var conteudo = texto[(i + 1)..fim].Trim();
                if (conteudo.StartsWith('?') || conteudo.StartsWith('!'))
                {
                    linha += CountNewLines(texto, i, fim);
                    i = fim + 1;
                    continue;
                }

                var fecha = conteudo.StartsWith('/');
                var autoFechada = !fecha && conteudo.EndsWith('/');
                var nome = conteudo.Trim('/').Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToUpperInvariant() ?? string.Empty;
                if (nome.Length > 0)
                {
                    tokens.Add(new Token(fecha ? TipoDeToken.Fecha : TipoDeToken.Abre, nome, string.Empty, linha, i, fim + 1, autoFechada));
                }

                linha += CountNewLines(texto, i, fim);
                i = fim + 1;
            }
            else
            {
                var proxima = ProximaTag(texto, i + 1);
                var ate = proxima < 0 ? texto.Length : proxima;
                var pedaco = texto[i..ate];
                if (!string.IsNullOrWhiteSpace(pedaco))
                {
                    tokens.Add(new Token(TipoDeToken.Texto, string.Empty, pedaco, linha, i, ate, false));
                }

                linha += CountNewLines(texto, i, ate);
                i = ate;
            }
        }

        return tokens;
    }

    private static int ProximaTag(string texto, int de)
    {
        for (var k = de; k < texto.Length - 1; k++)
        {
            if (texto[k] == '<' && (char.IsAsciiLetter(texto[k + 1]) || texto[k + 1] is '/' or '?' or '!'))
            {
                return k;
            }
        }

        return -1;
    }

    private static int CountNewLines(string texto, int de, int ate)
    {
        var n = 0;
        for (var k = de; k < ate && k < texto.Length; k++)
        {
            if (texto[k] == '\n')
            {
                n++;
            }
        }

        return n;
    }

    [GeneratedRegex(@"<\s*OFX\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex OfxInicio();

    [GeneratedRegex(@"^(?<a>\d{4})(?<m>\d{2})(?<d>\d{2})(\d{2}(\d{2}(\d{2}(\.\d{1,6})?)?)?)?\s*(\[\s*[+-]?\d{1,2}(\.\d+)?(:[A-Za-z]{1,8})?\s*\])?$")]
    private static partial Regex DataOfx();

    private enum TipoDeToken
    {
        Abre,
        Fecha,
        Texto
    }

    private sealed record Token(TipoDeToken Tipo, string Nome, string Texto, int Linha, int Posicao, int Fim, bool AutoFechada);

    private sealed class No(string nome, string? valor, int linha, int inicio, int fim)
    {
        public string Nome { get; } = nome;

        public string? ValorProprio { get; } = valor;

        public int Linha { get; } = linha;

        public int Inicio { get; } = inicio;

        public int Fim { get; set; } = fim;

        public List<No> Filhos { get; } = [];

        public IEnumerable<No> Descendentes()
        {
            foreach (var filho in Filhos)
            {
                yield return filho;
                foreach (var neto in filho.Descendentes())
                {
                    yield return neto;
                }
            }
        }

        public No? Primeiro(string nome) => Descendentes().FirstOrDefault(n => n.Nome == nome);

        /// <summary>Valor de um filho direto; se não houver, de um descendente.</summary>
        public string? Valor(string nome) =>
            (Filhos.FirstOrDefault(f => f.Nome == nome && f.ValorProprio is not null) ?? Primeiro(nome))?.ValorProprio;
    }
}
