using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;

namespace CDML.Web.Contratos;

/// <summary>O que a gestora preencheu no formulário de regra. O que falta fica nulo: a recusa volta junto do campo.</summary>
/// <param name="Valor">O percentual ou o valor em reais por procedimento, conforme o <paramref name="Tipo"/>.</param>
/// <param name="Origem">Particular e convênio, só o particular (balcão e pacotes) ou só o convênio (guias).</param>
/// <param name="TipoDoAtendimento">Só no particular: consulta, retorno ou exame; nulo = todos.</param>
/// <param name="CalculoDoParticular">Só no particular: sobre o que entrou depois do desconto (líquido, padrão) ou antes (bruto).</param>
public sealed record RegraDeRepasseInformada(Guid? ProfissionalId, Guid? ConvenioId, string? CodigoDoProcedimento, TipoDeRepasse Tipo, decimal? Valor, BaseDoRepasse? Base, DateOnly? VigenteDe,
    OrigemDaRegra Origem = OrigemDaRegra.Todas, CDML.Dominio.Recepcao.TipoDeAgendamento? TipoDoAtendimento = null, CalculoDoParticular CalculoDoParticular = CalculoDoParticular.Liquido);

/// <summary>A resposta do lote: a recusa por campo (nada gravado) ou o resultado de cada profissional.</summary>
public sealed record RespostaDoLote(ResultadoDaAcao Acao, ResultadoDoLoteDeRepasse? Lote);

/// <summary>
/// A tela Repasses: a competência (indicadores e profissionais), o detalhe de um profissional com de onde veio cada
/// valor, o fechamento (que gera a conta a pagar) e as regras. O cálculo e as recusas são do serviço de aplicação;
/// aqui os dados já chegam em frase. Ler pede Financeiro.Ver; regras e fechamento são da gestora.
/// </summary>
public interface IRepasses
{
    Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>O repasse do profissional na competência (prévia ou fechamento); nulo se o profissional não existe mais.</summary>
    Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// Conferir antes de fechar (issue #10): o resumo e os bloqueios e avisos, em frase. Nulo: não há conferência (a prévia de
    /// demonstração ou o profissional que saiu) e a tela segue como antes; o fechamento confere de novo no servidor.
    /// </summary>
    Task<ConferenciaDoRepasse?> ConferirAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => Task.FromResult<ConferenciaDoRepasse?>(null);

    /// <summary>Grava o fechamento e a conta a pagar juntos, ou nada. Os erros voltam por campo: Vencimento, Contraparte, Categoria, Mes.</summary>
    Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default);

    /// <summary>A prévia do lote do mês: quem está pronto para fechar e quem fica de fora, com o motivo (docs/decisoes/repasses-em-lote.md).</summary>
    Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default);

    /// <summary>
    /// Fecha em lote os confirmados. A recusa do lote inteiro (nada gravado) volta em <see cref="RespostaDoLote.Acao"/>, por campo
    /// (Vencimento, Mes, Profissionais); com o lote feito, <see cref="RespostaDoLote.Lote"/> diz o desfecho de cada profissional.
    /// </summary>
    [Ligacoes.Grava]   // fecha cada repasse (linhas, conta a pagar e trilha) e devolve o resultado por linha
    Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default);

    /// <summary>
    /// Estorna o fechamento, com motivo: a conta a pagar é cancelada junto e as guias voltam a poder ser fechadas.
    /// Os erros voltam por campo: Motivo (em branco), Titulo (a conta já tem pagamento), Fechamento (já estornado).
    /// </summary>
    Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default);

    /// <summary>Ajuste com motivo (valor negativo abate) na competência ainda não fechada. Erros por campo: Valor, Motivo.</summary>
    Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default);

    /// <summary>Cancela, com motivo, um ajuste que ainda não entrou em fechamento.</summary>
    Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default);

    Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default);

    /// <summary>Os erros voltam por campo: Profissional, Convenio, Procedimento, Tipo, Valor, Base, VigenteDe.</summary>
    Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default);

    /// <summary>Regra não se apaga: encerra-se com o último dia em que vale. O erro volta no campo VigenteAte.</summary>
    Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default);
}
