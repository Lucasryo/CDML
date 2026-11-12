using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca.Portas;

/// <summary>
/// O que a régua precisa do núcleo financeiro. Implementada pelo Motor Financeiro (ligada por quem
/// integra); a régua nunca lê as tabelas do financeiro direto. Nos testes, um falso.
/// </summary>
public interface ILeituraDeTitulosParaCobranca
{
    /// <summary>
    /// Parcelas com saldo em aberto e vencimento até <paramref name="vencendoAte"/> (inclusive),
    /// de particular e de convênio, com o devedor (responsável financeiro), o contato dele e as
    /// autorizações de comunicação (LGPD). Inclui as já vencidas, de qualquer data.
    /// </summary>
    Task<IReadOnlyList<ParcelaParaCobranca>> ParcelasEmAbertoAsync(DateOnly vencendoAte, CancellationToken ct = default);

    /// <summary>
    /// Situação atual das parcelas pedidas (paga, cancelada, renegociada ou em aberto), com o dia
    /// da quitação e o valor recebido. Parcela desconhecida simplesmente não volta. É o "evento"
    /// parcela paga em forma de consulta: a régua confere antes de cada entrega e para sozinha.
    /// </summary>
    Task<IReadOnlyList<SituacaoAtualDaParcela>> SituacaoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default);
}

/// <summary>Dados da clínica que entram na mensagem e no PIX.</summary>
/// <param name="Nome">Como a clínica assina as mensagens ({clinica}). Use um nome neutro: nome que denuncie especialidade expõe o paciente (CFM, art. 73).</param>
/// <param name="RazaoSocial">Obrigatória em todo documento de cobrança (CDC art. 42-A), com CNPJ e endereço. Sem os três, nenhuma mensagem sai ao paciente.</param>
/// <param name="ChavePix">Nula quando a clínica não cadastrou chave: a mensagem diz para falar com a clínica.</param>
/// <param name="NomeDoRecebedorPix">Até 25 caracteres, sem acento (padrão do Banco Central).</param>
/// <param name="CidadePix">Até 15 caracteres, sem acento.</param>
public sealed record DadosDaClinicaParaCobranca(
    string Nome,
    string Telefone,
    string? RazaoSocial,
    string? Cnpj,
    string? Endereco,
    string? ChavePix,
    string? NomeDoRecebedorPix,
    string? CidadePix)
{
    /// <summary>O que falta para identificar a clínica numa cobrança (CDC art. 42-A). Vazio quando está completo.</summary>
    public IReadOnlyList<string> FaltasNaIdentificacao()
    {
        var faltas = new List<string>();
        if (string.IsNullOrWhiteSpace(RazaoSocial))
        {
            faltas.Add("razão social");
        }

        if (string.IsNullOrWhiteSpace(Cnpj))
        {
            faltas.Add("CNPJ");
        }

        if (string.IsNullOrWhiteSpace(Endereco))
        {
            faltas.Add("endereço");
        }

        return faltas;
    }

    /// <summary>A linha de identificação que vai no fim de toda mensagem ao paciente.</summary>
    public string Identificacao => $"{RazaoSocial} · CNPJ {Cnpj} · {Endereco}";
}

/// <summary>Nome, telefone e chave PIX da clínica, do cadastro da clínica. Implementada por quem integra.</summary>
public interface IDadosDaClinicaParaCobranca
{
    Task<DadosDaClinicaParaCobranca> ObterAsync(CancellationToken ct = default);
}

/// <summary>
/// As faixas de atraso que o gestor configurou, as mesmas do financeiro e do painel. Ligada por quem
/// integra à configuração da clínica; sem ela, a régua usa <see cref="FaixasDeAtraso.Padrao"/>.
/// </summary>
public interface IFaixasDeAtrasoDaClinica
{
    Task<FaixasDeAtraso> ObterAsync(CancellationToken ct = default);
}
