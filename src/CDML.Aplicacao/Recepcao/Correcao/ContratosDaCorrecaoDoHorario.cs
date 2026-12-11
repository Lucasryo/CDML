using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Recepcao;

// v118 (A1 do "errei, e agora?", Chefe 10/12/2026): "Médico ou paciente errado num horário já pago". Antes: cancelar (o dinheiro ia
// para "Devolver"), marcar de novo e cobrar de novo, uns 8 cliques, e o paciente parecia ter pago duas vezes. Agora: "Corrigir
// profissional ou paciente" no detalhe do horário, no mesmo dia, com motivo e trilha; o pagamento fica no mesmo horário. A regra
// clínica (o que acompanha o atendimento) mora em ServicoDaCorrecaoDoHorario; a do dinheiro, no Financeiro, pelo contrato dele.

/// <summary>Um profissional ativo que pode entrar no lugar do atual.</summary>
public sealed record ProfissionalNaCorrecao(Guid Id, string Nome);

/// <summary>O horário como o pop-out da correção precisa: quem é hoje e por que não corrige (nulo: corrige).</summary>
public sealed record CorrecaoNaTela(Guid AgendamentoId, Guid PacienteId, string Paciente, Guid ProfissionalId, string Profissional, DateOnly Data, TimeOnly Inicio,
    bool Convenio, string? Bloqueio, IReadOnlyList<ProfissionalNaCorrecao> Profissionais, string? BloqueioDaConta = null);

/// <summary>
/// O que a correção faz, mostrado antes de confirmar e devolvido depois de gravar.
/// </summary>
/// <param name="Acompanham">O que passa junto para o paciente ou o profissional certo ("evolução", "2 documentos", "1 anexo"…).</param>
/// <param name="JaEmitidos">
/// Documento já emitido (impresso ou assinado) com o nome de antes: passa junto, mas o papel que saiu não muda; a tela avisa e a
/// trilha registra. Cada item: "Receita de 12/11/2026 (assinada por …)".
/// </param>
public sealed record PreviaDaCorrecao(string ProfissionalDe, string ProfissionalPara, string PacienteDe, string PacientePara, EfeitoNaConta Conta,
    IReadOnlyList<string> Acompanham, IReadOnlyList<string> JaEmitidos);

public interface IServicoDaCorrecaoDoHorario
{
    /// <summary>Recepcao.CorrigirProfissionalOuPaciente. O horário, os profissionais e o bloqueio; nulo: não existe.</summary>
    Task<CorrecaoNaTela?> PrepararAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Recepcao.CorrigirProfissionalOuPaciente. A prévia, sem gravar. Nulo em profissional ou paciente: fica o de agora.</summary>
    Task<Resultado<PreviaDaCorrecao>> PreverAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.CorrigirProfissionalOuPaciente. Corrige o horário de hoje no lugar (dia, hora, tipo e pagamento ficam), leva junto o
    /// registro clínico e grava a trilha com o motivo, num salvar só. Campos de erro: "profissional", "paciente", "motivo", "situacao".
    /// </summary>
    Task<Resultado<PreviaDaCorrecao>> CorrigirAsync(Guid agendamentoId, Guid? profissionalId, Guid? pacienteId, string? motivo, CancellationToken ct = default);
}

// O contrato do dinheiro (CorrecaoDoAtendimento, EfeitoNaConta, IContaNaCorrecaoDoAtendimento) é do Financeiro:
// src/CDML.Aplicacao/Financeiro/ContratoDaCorrecaoDoAtendimento.cs.
