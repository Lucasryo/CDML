using CDML.Aplicacao.Financeiro;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>
/// O que é comum às ligações das telas com os serviços do motor financeiro: só tradução de forma
/// (o resultado do motor vira a resposta que a tela desenha). Nenhuma regra de negócio mora aqui.
/// </summary>
internal static class Traducao
{
    /// <summary>
    /// O resultado do motor como a tela o lê. O motor devolve um erro por vez, com o nome do campo do
    /// comando dele; <paramref name="campos"/> traduz esse nome para o nome do campo na tela.
    /// </summary>
    public static ResultadoDaAcao Acao(Resultado r, string feito, IReadOnlyDictionary<string, string>? campos = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        if (r.Sucesso) return ResultadoDaAcao.Feito(feito);
        var mensagem = r.Mensagem ?? "Nada foi gravado.";
        if (r.Campo is null) return ResultadoDaAcao.Recusado(mensagem);
        // O motor nomeia o campo em camelCase ("valor"); a tela, pelo nome da propriedade ("Valor").
        var pascal = char.ToUpperInvariant(r.Campo[0]) + r.Campo[1..];
        var campo = campos is not null && (campos.TryGetValue(r.Campo, out var c) || campos.TryGetValue(pascal, out c)) ? c : pascal;
        // Mês fechado (B59): o resumo já diz qual mês, mesmo que a tela não tenha o campo que o motor marcou.
        var resumo = r.Motivo == MotivoDaFalha.PeriodoFechado && mensagem.IndexOf(':', StringComparison.Ordinal) is > 0 and var fim
            ? $"Nada foi gravado: {mensagem[..fim]}. Veja o campo marcado."
            : "Nada foi gravado. Corrija o campo marcado.";
        return ResultadoDaAcao.Recusado(resumo, new Dictionary<string, string> { [campo] = mensagem });
    }

    /// <summary>
    /// Como <see cref="Acao(Resultado, string, IReadOnlyDictionary{string, string}?)"/>, devolvendo o Id do que foi criado: a tela que
    /// cadastra na hora (sem sair do formulário) volta com o novo cadastro já escolhido.
    /// </summary>
    public static ResultadoDaAcao Criado(Resultado<Guid> r, string feito, IReadOnlyDictionary<string, string>? campos = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Sucesso ? ResultadoDaAcao.Feito(feito, r.Valor) : Acao(r, feito, campos);
    }

    /// <summary>Recusa antes de chamar o motor, quando falta um campo obrigatório do formulário.</summary>
    public static ResultadoDaAcao? Faltando(params (bool Falta, string Campo, string Frase)[] campos)
    {
        var erros = campos.Where(c => c.Falta).ToDictionary(c => c.Campo, c => c.Frase);
        return erros.Count == 0 ? null : ResultadoDaAcao.Recusado($"Nada foi gravado. Corrija {(erros.Count == 1 ? "o campo marcado" : $"os {erros.Count} campos marcados")}.", erros);
    }

    /// <summary>A forma de pagamento escolhida na tela, achada no cadastro de formas da clínica (pelo tipo).</summary>
    /// <summary>O contrário de FormaAsync: a forma cadastrada (id) na forma da tela; nula se a forma não existe mais.</summary>
    public static async Task<FormaDePagamento?> FormaDaTelaAsync(CDML.Aplicacao.Cadastros.IServicoDeCadastrosFinanceiros cadastros, Guid formaId, CancellationToken ct)
    {
        var f = (await cadastros.ListarFormasDePagamentoAsync(true, ct)).FirstOrDefault(x => x.Id == formaId);
        return f?.Tipo switch
        {
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Pix => FormaDePagamento.Pix,
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Dinheiro => FormaDePagamento.Dinheiro,
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeDebito => FormaDePagamento.CartaoDeDebito,
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeCredito => FormaDePagamento.CartaoDeCredito,
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Transferencia => FormaDePagamento.Transferencia,
            CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Boleto => FormaDePagamento.Boleto,
            _ => null
        };
    }

    public static async Task<Guid?> FormaAsync(CDML.Aplicacao.Cadastros.IServicoDeCadastrosFinanceiros cadastros, FormaDePagamento? forma, CancellationToken ct)
    {
        if (forma is null) return null;
        var tipo = forma.Value switch
        {
            FormaDePagamento.Pix => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Pix,
            FormaDePagamento.Dinheiro => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Dinheiro,
            FormaDePagamento.CartaoDeDebito => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeDebito,
            FormaDePagamento.CartaoDeCredito => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.CartaoDeCredito,
            FormaDePagamento.Transferencia => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Transferencia,
            _ => CDML.Dominio.Cadastros.TipoDeFormaDePagamento.Boleto
        };
        return (await cadastros.ListarFormasDePagamentoAsync(false, ct)).FirstOrDefault(f => f.Tipo == tipo)?.Id;
    }

    public static readonly IReadOnlyDictionary<string, string> CamposDaBaixa = new Dictionary<string, string>
    {
        ["FormaDePagamentoId"] = "Forma",
        ["ParcelaId"] = "Valor",
    };
}
