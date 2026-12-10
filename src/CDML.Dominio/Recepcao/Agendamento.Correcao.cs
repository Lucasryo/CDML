using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v118 (A1 do "errei, e agora?"): o horário lançado com o profissional ou o paciente errado se corrige no lugar, sem cancelar e
/// marcar de novo (o pagamento fica no mesmo horário). Em arquivo à parte: o Agendamento.cs está no teto do orçamento de tamanho.
/// Quem chama confere o que é de fora (o dia, a carteirinha, a conta, o registro clínico) e grava a trilha com o motivo.
/// </summary>
public sealed partial class Agendamento
{
    /// <summary>
    /// Troca o profissional e/ou o paciente do horário, mantendo dia, hora, tipo, conta e situação. Cancelado, falta e convênio com a
    /// guia já criada não se corrigem aqui. Trocado o paciente, a confirmação que o outro deu não vale para este.
    /// </summary>
    public void CorrigirProfissionalOuPaciente(Guid profissionalId, Guid pacienteId)
    {
        if (profissionalId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o profissional.", "profissional");
        }

        if (pacienteId == Guid.Empty)
        {
            throw new RegraVioladaException("Escolha o paciente.", "paciente");
        }

        if (Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou)
        {
            throw new RegraVioladaException($"Horário {Minusculo(Situacao)}: não se corrige o profissional nem o paciente.", "situacao");
        }

        if (ConvenioId is not null && GuiaId is not null)
        {
            throw new RegraVioladaException(FraseDaGuiaCriada, "situacao");
        }

        if (profissionalId == ProfissionalId && pacienteId == PacienteId)
        {
            throw new RegraVioladaException("Nada mudou: escolha o profissional ou o paciente certo.", "profissional");
        }

        if (pacienteId != PacienteId && Situacao == SituacaoDoAgendamento.Confirmado)
        {
            Situacao = SituacaoDoAgendamento.Agendado;
            ConfirmadoEm = null;
            ConfirmadoPorNome = null;
        }

        ProfissionalId = profissionalId;
        PacienteId = pacienteId;
    }
}
