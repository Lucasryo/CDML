using System.Globalization;
using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Configuracao;

/// <summary>
/// O que a pessoa digita nas regras do convênio. Só converte texto em número e lista; as regras (prazos, formato da versão,
/// procedimentos que exigem autorização) são do serviço, que devolve o erro no campo.
/// </summary>
public sealed class FormularioDeConvenio
{
    public const string Operadora = "operadora";
    public const string SemAns = "sem-ans";

    public string? Cadastro { get; set; }

    /// <summary>v92: <see cref="Operadora"/> (plano de saúde, com registro ANS e guia TISS) ou <see cref="SemAns"/> (cartão ou assistência).</summary>
    public string? Tipo { get; set; } = Operadora;

    public bool EhOperadoraAns => Tipo != SemAns;

    public string? RegistroAns { get; set; }
    public string? PrazoDeEnvio { get; set; } = ConvenioDeFaturamento.PrazoPadraoEmDias.ToString(CultureInfo.InvariantCulture);
    public string? PrazoDePagamento { get; set; } = ConvenioDeFaturamento.PrazoPadraoEmDias.ToString(CultureInfo.InvariantCulture);
    public string? Autorizacao { get; set; } = nameof(ExigenciaDeAutorizacao.Nunca);
    public string? Procedimentos { get; set; }
    public string? VersaoTiss { get; set; } = TabelasTiss.VersaoPadrao;
    public string? PrazoDeRecurso { get; set; }
    public string? CodigoNaOperadora { get; set; }
    public string? Categoria { get; set; }

    public static FormularioDeConvenio De(ItemDeConvenio c)
    {
        ArgumentNullException.ThrowIfNull(c);
        return new()
        {
            Cadastro = c.ContraparteId.ToString(),
            Tipo = c.EhOperadoraAns ? Operadora : SemAns,
            RegistroAns = c.RegistroAns,
            PrazoDeEnvio = c.PrazoDeEnvioEmDias.ToString(CultureInfo.InvariantCulture),
            PrazoDePagamento = c.PrazoDePagamentoEmDias.ToString(CultureInfo.InvariantCulture),
            Autorizacao = c.ExigeAutorizacao.ToString(),
            Procedimentos = string.Join(", ", c.ProcedimentosQueExigemAutorizacao),
            VersaoTiss = c.VersaoTiss,
            PrazoDeRecurso = c.PrazoDeRecursoEmDias?.ToString(CultureInfo.InvariantCulture),
            CodigoNaOperadora = c.CodigoDaClinicaNaOperadora,
            Categoria = c.CategoriaDeReceitaId.ToString(),
        };
    }

    private static int? Inteiro(string? texto) => int.TryParse(texto?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>Nulo quando um número não pôde ser lido (veja <see cref="ErroDeNumero"/>).</summary>
    public DadosDoConvenioDeFaturamento? Dados(Guid contraparteId)
    {
        if (!EhOperadoraAns)
        {
            // Sem guia, os prazos de envio e recurso não valem: ficam no padrão se vierem vazios ou ilegíveis.
            PrazoDeEnvio = Inteiro(PrazoDeEnvio) is >= 1 and <= 365 ? PrazoDeEnvio : ConvenioDeFaturamento.PrazoPadraoEmDias.ToString(CultureInfo.InvariantCulture);
            PrazoDePagamento ??= ConvenioDeFaturamento.PrazoPadraoEmDias.ToString(CultureInfo.InvariantCulture);
        }

        if (Inteiro(PrazoDeEnvio) is not { } envio || Inteiro(PrazoDePagamento) is not { } pagamento) return null;
        if (EhOperadoraAns && Limpo(PrazoDeRecurso) is not null && Inteiro(PrazoDeRecurso) is null) return null;
        var exigencia = Enum.TryParse<ExigenciaDeAutorizacao>(Autorizacao, out var e) ? e : ExigenciaDeAutorizacao.Nunca;
        var procedimentos = exigencia == ExigenciaDeAutorizacao.SoNosProcedimentos
            ? (Procedimentos ?? string.Empty).Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList()
            : [];
        // Sem ANS (v92): não há registro, guia nem autorização; o TISS fica no padrão.
        if (!EhOperadoraAns)
        {
            return new DadosDoConvenioDeFaturamento(contraparteId, string.Empty, Guid.TryParse(Categoria, out var c) ? c : Guid.Empty,
                envio, pagamento, ExigenciaDeAutorizacao.Nunca, [], null, null, null, EhOperadoraAns: false);
        }

        return new DadosDoConvenioDeFaturamento(contraparteId, (RegistroAns ?? string.Empty).Trim(), Guid.TryParse(Categoria, out var cat) ? cat : Guid.Empty,
            envio, pagamento, exigencia, procedimentos, Limpo(VersaoTiss), Inteiro(PrazoDeRecurso), Limpo(CodigoNaOperadora));
    }

    public ResultadoDaAcao ErroDeNumero()
    {
        var erros = new Dictionary<string, string>();
        if (Inteiro(PrazoDeEnvio) is null) erros["PrazoDeEnvioEmDias"] = "Informe o prazo de envio em dias (só números).";
        if (Inteiro(PrazoDePagamento) is null) erros["PrazoDePagamentoEmDias"] = "Informe o prazo de pagamento em dias (só números).";
        if (Limpo(PrazoDeRecurso) is not null && Inteiro(PrazoDeRecurso) is null) erros["PrazoDeRecursoEmDias"] = "O prazo de recurso é em dias (só números), ou deixe em branco.";
        return ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.", erros);
    }
}
