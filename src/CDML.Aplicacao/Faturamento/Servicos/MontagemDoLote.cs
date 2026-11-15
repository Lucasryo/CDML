using System.Globalization;
using System.Text.RegularExpressions;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>O que o cabeçalho TISS pede da clínica, como está no cadastro dela (Integrações › Dados da clínica).</summary>
/// <param name="Nome">Razão social (ou, sem ela, o nome de exibição): vai como nome do contratado.</param>
/// <param name="Cnpj">CNPJ da clínica; usado quando o convênio não tem o código da clínica na operadora.</param>
public sealed record ClinicaParaTiss(string? Nome, string? Cnpj, string? Cnes);

/// <summary>
/// A tradução da guia do CDML para o lote TISS, num lugar só (o serviço e a prévia usam a mesma): quem pode gerar, como
/// as guias se agrupam e se partem, e o que cada campo da guia vira no arquivo. Sem banco e sem relógio.
/// </summary>
public static partial class MontagemDoLote
{
    public const string FraseSemCnes = "Falta o CNES da clínica: sem ele, o padrão TISS não aceita o lote. Cadastre em Integrações › Dados da clínica.";

    public const string FraseSemNome = "Falta a razão social da clínica: ela vai no lote como nome do contratado. Cadastre em Integrações › Dados da clínica.";

    /// <summary>O que falta na clínica para gerar qualquer lote; nulo quando não falta nada.</summary>
    public static string? ImpedimentoDaClinica(ClinicaParaTiss clinica)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        if (string.IsNullOrWhiteSpace(clinica.Cnes)) return FraseSemCnes;
        if (string.IsNullOrWhiteSpace(clinica.Nome)) return FraseSemNome;
        return null;
    }

    /// <summary>Como a clínica se identifica neste convênio: o código que a operadora deu ou, sem ele, o CNPJ. Nulo quando não há nenhum dos dois.</summary>
    public static IdentificacaoTiss? Identificacao(ClinicaParaTiss clinica, ConvenioDeFaturamento convenio)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        ArgumentNullException.ThrowIfNull(convenio);
        if (!string.IsNullOrWhiteSpace(convenio.CodigoDaClinicaNaOperadora))
        {
            return new IdentificacaoTiss(TipoDeIdentificacaoTiss.CodigoNaOperadora, convenio.CodigoDaClinicaNaOperadora.Trim());
        }

        var cnpj = new string((clinica.Cnpj ?? string.Empty).Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return cnpj.Length == 14 ? new IdentificacaoTiss(TipoDeIdentificacaoTiss.Cnpj, cnpj) : null;
    }

    /// <summary>O que falta para gerar o lote deste convênio (clínica ou convênio); nulo quando dá para gerar.</summary>
    public static string? Impedimento(ClinicaParaTiss clinica, ConvenioDeFaturamento convenio, string nomeDoConvenio) =>
        ImpedimentoDaClinica(clinica) ?? (Identificacao(clinica, convenio) is null
            ? $"Falta como a clínica se identifica para {nomeDoConvenio}: cadastre o código da clínica na operadora (em Convênios) ou o CNPJ da clínica (em Integrações › Dados da clínica)."
            : null);

    /// <summary>As guias de um grupo partidas em lotes de até 100, pela ordem do número da guia.</summary>
    public static IReadOnlyList<IReadOnlyList<Guia>> Partir(IEnumerable<Guia> guias)
    {
        ArgumentNullException.ThrowIfNull(guias);
        return guias.OrderBy(g => g.Numero).Chunk(LoteDeGuias.MaximoDeGuias).Select(c => (IReadOnlyList<Guia>)c).ToList();
    }

    /// <summary>Quantos lotes saem de tantas guias.</summary>
    public static int QuantosLotes(int guias) => guias <= 0 ? 0 : ((guias - 1) / LoteDeGuias.MaximoDeGuias) + 1;

    /// <summary>
    /// O lote no formato da porta TISS, e o que não dá para traduzir (frase com o número da guia do CDML). Com falha, o lote
    /// volta nulo e nada deve ser gerado.
    /// </summary>
    public static (LoteParaTiss? Lote, IReadOnlyList<string> Falhas) ParaTiss(long numero, long sequencial, DateTimeOffset geradoEm, PrestadorTiss prestador, OperadoraTiss operadora,
        TipoDeGuia tipo, IReadOnlyList<Guia> guias)
    {
        ArgumentNullException.ThrowIfNull(prestador);
        ArgumentNullException.ThrowIfNull(operadora);
        ArgumentNullException.ThrowIfNull(guias);
        var falhas = new List<string>();
        var consultas = new List<GuiaConsultaTiss>();
        var sadt = new List<GuiaSpSadtTiss>();
        foreach (var g in guias.OrderBy(g => g.Numero))
        {
            var executante = Profissional(g, falhas);
            if (g.Itens.Any(i => i.ValorUnitario is null))
            {
                falhas.Add($"Guia {g.Numero}: há procedimento sem preço. Guia baixada sempre tem preço; confira a guia antes de gerar o lote.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(g.Carteirinha))
            {
                falhas.Add($"Guia {g.Numero}: está sem o número da carteirinha do paciente.");
                continue;
            }

            if (executante is null) continue;
            var beneficiario = new BeneficiarioTiss(g.Carteirinha.Trim(), g.AtendimentoRecemNato);
            if (tipo == TipoDeGuia.Consulta)
            {
                if (g.Itens.Count != 1 || g.Itens[0].Quantidade != 1)
                {
                    falhas.Add($"Guia {g.Numero}: a guia de consulta leva um procedimento só, com quantidade 1. Lance os demais numa guia de SP/SADT.");
                    continue;
                }

                if (g.TipoDeConsulta is null)
                {
                    falhas.Add($"Guia {g.Numero}: está sem o tipo de consulta (primeira, retorno…).");
                    continue;
                }

                var item = g.Itens[0];
                consultas.Add(new GuiaConsultaTiss(
                    Numero(g.Numero), beneficiario, executante, g.DataDoAtendimento, new ProcedimentoTiss(item.CodigoTabela, item.CodigoTuss, item.Descricao), item.Valor,
                    Codigo((int)g.TipoDeConsulta.Value), Codigo((int)g.IndicacaoDeAcidente), Codigo2((int)g.RegimeDeAtendimento), g.NumeroNoPortal, g.Observacao));
            }
            else
            {
                if (g.TipoDeAtendimento is null)
                {
                    falhas.Add($"Guia {g.Numero}: está sem o tipo de atendimento (exame, terapia…).");
                    continue;
                }

                var itens = g.Itens.Select((i, n) => new ItemSpSadtTiss(n + 1, g.DataDoAtendimento, new ProcedimentoTiss(i.CodigoTabela, i.CodigoTuss, i.Descricao), i.Quantidade,
                    i.ValorUnitario!.Value, i.Valor)).ToList();
                var autorizacao = g.DataDaAutorizacao is { } dataDaAutorizacao
                    ? new AutorizacaoTiss(dataDaAutorizacao, g.NumeroNoPortal, g.SenhaDaAutorizacao, g.ValidadeDaSenha)
                    : null;
                sadt.Add(new GuiaSpSadtTiss(
                    Numero(g.Numero), beneficiario, executante, itens, Codigo2((int)g.TipoDeAtendimento.Value), Codigo((int)g.CaraterDoAtendimento), Codigo((int)g.IndicacaoDeAcidente),
                    Codigo2((int)g.RegimeDeAtendimento), autorizacao, IndicacaoClinica: g.IndicacaoClinica, Observacao: g.Observacao));
            }
        }

        if (falhas.Count > 0) return (null, falhas);
        return (new LoteParaTiss(Numero(numero), Numero(sequencial), geradoEm, prestador, operadora, consultas, sadt), []);
    }

    /// <summary>
    /// As falhas do gerador numa frase por linha, com o número da guia do CDML no lugar da posição no arquivo ("Guia 3 do
    /// arquivo" vira "Guia 152"). <paramref name="guias"/> na ordem do arquivo (a do <see cref="ParaTiss"/>).
    /// </summary>
    public static IReadOnlyList<string> Frases(IReadOnlyList<FalhaTiss> falhas, IReadOnlyList<Guia> guias)
    {
        ArgumentNullException.ThrowIfNull(falhas);
        ArgumentNullException.ThrowIfNull(guias);
        var ordem = guias.OrderBy(g => g.Numero).ToList();
        return falhas.Select(f =>
        {
            var m = PosicaoNoArquivo().Match(f.Frase);
            if (m.Success && int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var posicao) && posicao >= 1 && posicao <= ordem.Count)
            {
                return $"Guia {ordem[posicao - 1].Numero}" + f.Frase[m.Length..];
            }

            // Falha de texto antes de gerar (caractere fora do ISO-8859-1): a frase traz o texto entre aspas; acha a guia dele.
            var dona = ordem.FirstOrDefault(g => Textos(g).Any(t => t.Length > 0 && f.Frase.Contains($"\"{t}\"", StringComparison.Ordinal)));
            return dona is null ? f.Frase : $"Guia {dona.Numero}: {f.Frase}";
        }).Distinct().ToList();
    }

    /// <summary>Os textos livres da guia que vão no arquivo (como o gerador os escreve: aparados).</summary>
    private static IEnumerable<string> Textos(Guia g) =>
        new[] { g.Observacao, g.IndicacaoClinica, g.Carteirinha, g.ProfissionalNome, g.NumeroNoPortal, g.SenhaDaAutorizacao }
            .Concat(g.Itens.Select(i => i.Descricao)).Where(t => t is not null).Select(t => t!.Trim());

    private static ProfissionalTiss? Profissional(Guia g, List<string> falhas)
    {
        if (!TabelasTiss.Conselhos.TryGetValue(g.Conselho, out var conselho))
        {
            falhas.Add($"Guia {g.Numero}: o conselho \"{g.Conselho}\" do profissional não está na tabela do padrão TISS.");
            return null;
        }

        if (!TabelasTiss.Ufs.TryGetValue(g.UfDoConselho, out var uf))
        {
            falhas.Add($"Guia {g.Numero}: a UF \"{g.UfDoConselho}\" do conselho do profissional não está na tabela do padrão TISS.");
            return null;
        }

        return new ProfissionalTiss(string.IsNullOrWhiteSpace(g.ProfissionalNome) ? null : g.ProfissionalNome, conselho, g.NumeroNoConselho, uf, g.Cbo);
    }

    private static string Numero(long n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Codigo(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Codigo2(int n) => n.ToString("00", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^Guia (\d+) do arquivo")]
    private static partial Regex PosicaoNoArquivo();
}
