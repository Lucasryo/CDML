using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v112 (dono, 04/12/2026): desfazer o "atendido" e o "cancelado" marcados por engano. Em arquivo à parte: o Agendamento.cs está
/// no teto do orçamento de tamanho. Quem chama confere o que é de fora (evolução finalizada, horário ocupado, conta) e grava a trilha.
/// </summary>
public sealed partial class Agendamento
{
    /// <summary>
    /// v120 (dono, 15/12/2026): o "Atender" clicado no paciente errado. O agendamento em atendimento volta a "chegou"; a chegada
    /// (hora e quem registrou) fica. A chegada que o próprio "Atender" registrou (por quem devolve, no mesmo instante do início:
    /// o paciente nem tinha chegado) sai, e ele volta a marcado ou confirmado, como no <see cref="DesfazerAtendido"/>. Já em
    /// "chegou", nada muda (o atendimento só tinha sido chamado). Devolve se a chegada saiu, para a trilha dizer.
    /// </summary>
    /// <param name="quemDevolve">O nome de quem devolve (o médico do atendimento), comparado a quem registrou a chegada.</param>
    public bool DevolverAEspera(string? quemDevolve = null)
    {
        if (Situacao == SituacaoDoAgendamento.Chegou)
        {
            return false;
        }

        if (Situacao != SituacaoDoAgendamento.EmAtendimento)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: só volta à espera quem está em atendimento.", "situacao");
        }

        var chegadaDoProprioAtender = ChegouEm is not null && ChegouEm == AtendimentoIniciadoEm && quemDevolve is not null && ChegadaPorNome == quemDevolve;
        AtendimentoIniciadoEm = null;
        if (!chegadaDoProprioAtender)
        {
            Situacao = SituacaoDoAgendamento.Chegou;
            return false;
        }

        ChegouEm = null;
        ChegadaPorNome = null;
        Situacao = ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado;
        return true;
    }

    /// <summary>
    /// O atendido por engano volta a "chegou" (ou a marcado, se nunca chegou). Com a guia já criada não se desfaz (o faturamento já levou o atendimento). A saída,
    /// se registrada, sai junto; a chegada fica.
    /// </summary>
    public void DesfazerAtendido()
    {
        if (Situacao != SituacaoDoAgendamento.Atendido)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: só se desfaz o atendido de quem está como atendido.", "situacao");
        }

        if (Guia == GuiaDoAtendimento.Enviada)
        {
            throw new RegraVioladaException("A guia deste atendimento já foi criada: cancele a guia no faturamento antes de desfazer.", "guia");
        }

        if (AtendimentoIniciadoEm == AtendidoEm)
        {
            AtendimentoIniciadoEm = null; // o início que o próprio "atendido" preencheu
        }

        // Marcado como atendido sem ter chegado (feito fora do sistema): a chegada que o próprio ato criou sai, e ele volta a marcado.
        if (AtendidoForaDoSistema && ChegouEm == AtendidoEm)
        {
            ChegouEm = null;
            ChegadaPorNome = null;
        }

        Situacao = ChegouEm is not null ? SituacaoDoAgendamento.Chegou : ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado;
        AtendidoEm = null;
        AtendidoPorNome = null;
        AtendidoForaDoSistema = false;
        Guia = GuiaDoAtendimento.NaoSeAplica;
        MotivoDaGuiaPendente = null;
        SaiuEm = null;
        SaidaPorNome = null;
    }

    /// <summary>O cancelado por engano volta a marcado (ou confirmado). Só o horário que ainda não passou: o de ontem se marca de novo.</summary>
    public void DesfazerCancelamento(DateOnly hoje)
    {
        if (Situacao != SituacaoDoAgendamento.Cancelado)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: só se desfaz o cancelamento de quem está cancelado.", "situacao");
        }

        if (Data < hoje)
        {
            throw new RegraVioladaException($"Este horário era de {Data:dd/MM/yyyy} e já passou: marque um novo horário.", "data");
        }

        Situacao = ConfirmadoEm is null ? SituacaoDoAgendamento.Agendado : SituacaoDoAgendamento.Confirmado;
        CanceladoEm = null;
        CanceladoPorNome = null;
        MotivoDoCancelamento = null;
    }

    /// <summary>v112: de onde veio a última remarcação (dia, hora, profissional e se era encaixe), para poder desfazê-la. Nulo: nunca remarcado, ou remarcado antes da v112.</summary>
    public DateOnly? RemarcadoDeData { get; private set; }

    public TimeOnly? RemarcadoDeInicio { get; private set; }

    public Guid? RemarcadoDeProfissionalId { get; private set; }

    public bool? RemarcadoDeEncaixe { get; private set; }

    private void GuardarHorarioDaRemarcacao() =>
        (RemarcadoDeData, RemarcadoDeInicio, RemarcadoDeProfissionalId, RemarcadoDeEncaixe) = (Data, Inicio, ProfissionalId, Encaixe);

    /// <summary>
    /// O remarcado por engano volta ao dia, à hora e ao profissional de antes. Só a última remarcação, de quem ainda está marcado, e
    /// só para um horário que não passou. Quem chama confere se o horário anterior continua livre. A confirmação não volta.
    /// </summary>
    public void DesfazerRemarcacao(DateOnly hoje)
    {
        if (!Aberto)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: só se desfaz a remarcação de quem ainda está marcado.", "situacao");
        }

        if (RemarcadoDeData is not { } data || RemarcadoDeInicio is not { } inicio || RemarcadoDeProfissionalId is not { } profissional)
        {
            throw new RegraVioladaException("Este horário não tem remarcação guardada para desfazer: remarque para o horário certo.", "situacao");
        }

        if (data < hoje)
        {
            throw new RegraVioladaException($"O horário anterior era de {data:dd/MM/yyyy} e já passou: remarque para um horário novo.", "data");
        }

        DefinirHorario(data, inicio, DuracaoEmMinutos, RemarcadoDeEncaixe ?? Encaixe);
        ProfissionalId = profissional;
        Situacao = SituacaoDoAgendamento.Agendado;
        ConfirmadoEm = null;
        ConfirmadoPorNome = null;
        Remarcacoes = Math.Max(0, Remarcacoes - 1);
        (RemarcadoDeData, RemarcadoDeInicio, RemarcadoDeProfissionalId, RemarcadoDeEncaixe) = (null, null, null, null);
    }
}
