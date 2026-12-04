using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Portal.DepoisDaConsulta;

/// <summary>O retorno que ficou combinado na consulta: até quando voltar, com quem e se já tem horário marcado.</summary>
/// <param name="Com">O profissional com quem voltar; nulo quando o retorno é com qualquer profissional da clínica.</param>
/// <param name="ProfissionalId">Para o botão abrir o pedido de horário já com o profissional escolhido.</param>
/// <param name="MarcadoPara">O dia do horário que já cumpre este retorno; nulo enquanto falta marcar.</param>
/// <param name="DiaParaPedir">O dia em que o pedido de horário já abre (nunca antes de hoje).</param>
public sealed record RetornoCombinado(DateOnly Ate, string? Com, Guid? ProfissionalId, DateOnly? MarcadoPara, bool Vencido, DateOnly DiaParaPedir, OrigemDoRetorno Origem);

/// <summary>Um pagamento desta consulta, com o recibo que o portal já deixa abrir.</summary>
public sealed record PagamentoDaConsulta(Guid ReciboId, long Numero, DateOnly Data, decimal Valor);

/// <summary>
/// A pergunta "Como foi a consulta?" nesta página: se ainda dá para responder (no prazo, sem resposta e com o recurso ligado),
/// até quando, e o que o paciente já respondeu.
/// </summary>
public sealed record PerguntaDaConsulta(bool PodeResponder, DateOnly Ate, bool Respondida, int? Nota);

/// <summary>
/// v111, "Depois da consulta": o que ficou combinado numa consulta realizada, montado só de registros administrativos que o
/// portal já mostra (documentos da lista de Documentos, retorno devido, recebimentos e a conta da consulta, a próxima consulta).
/// Nada da evolução, da queixa, do diagnóstico nem da orientação escrita pelo profissional.
/// </summary>
public sealed record ResumoDepoisDaConsulta(Guid AgendamentoId, DateOnly Data, TimeOnly Inicio, string Profissional, string Tipo,
    IReadOnlyList<DocumentoNoPortal> Documentos, RetornoCombinado? Retorno, IReadOnlyList<PagamentoDaConsulta> Pagamentos, decimal FaltaPagar,
    ConsultaNoPortal? Proxima, PerguntaDaConsulta? Pergunta)
{
    /// <summary>Sem documento, retorno, pagamento, conta em aberto nem próxima consulta: "Nada pendente desta consulta."</summary>
    public bool SemItens => Documentos.Count == 0 && Retorno is null && Pagamentos.Count == 0 && FaltaPagar <= 0 && Proxima is null;
}

/// <summary>
/// O "Depois da consulta" do portal. Como todo o portal, cada chamada recebe o paciente DA SESSÃO e só devolve o que é dele: a
/// consulta de outro paciente não abre (nulo, igual a consulta que não existe) e não aceita avaliação.
/// </summary>
public interface IServicoDepoisDaConsulta
{
    /// <summary>O recurso "Depois da consulta" está ligado? (O paciente não é usuário da equipe: vale o ambiente e o padrão.)</summary>
    Task<bool> LigadoAsync(CancellationToken ct = default);

    /// <summary>O resumo da consulta realizada do paciente; nulo se não é dele, não existe ou não foi realizada.</summary>
    Task<ResumoDepoisDaConsulta?> ResumoAsync(Guid pacienteId, Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Grava a resposta à pergunta "Como foi a consulta?": nota de 0 a 10 e comentário opcional; <paramref name="nota"/> nula é
    /// "Agora não". Uma por consulta, até 7 dias depois.
    /// </summary>
    Task<Resultado> ResponderAsync(Guid pacienteId, Guid agendamentoId, int? nota, string? comentario, CancellationToken ct = default);
}
