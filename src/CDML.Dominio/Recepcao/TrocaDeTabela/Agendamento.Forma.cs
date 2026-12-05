using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca passa a valer a qualquer instante, sem o chegou ou após o chegou"): a FORMA do atendimento
/// (particular, particular pela tabela de um convênio sem ANS, ou convênio com guia) se troca em qualquer situação viva: marcado,
/// confirmado, chegou, em atendimento e atendido. Só não troca o que acabou (cancelado, falta, remarcado) nem o que já tem guia
/// criada (segue o fluxo da guia). A conta é de quem chama.
/// </summary>
public sealed partial class Agendamento
{
    /// <summary>As situações em que a forma, o atendimento e o valor ainda se acertam.</summary>
    public bool Vivo => Aberto || Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento or SituacaoDoAgendamento.Atendido;

    /// <summary>Recusa o que a troca de forma não aceita, sem mudar nada (a prévia da tela chama antes do ato).</summary>
    public void ConferirTrocaDeForma(Guid? convenioId, Guid? tabelaDoConvenioId)
    {
        if (!Vivo)
        {
            throw new RegraVioladaException($"Agendamento {Minusculo(Situacao)}: o convênio não muda mais.", "situacao");
        }

        if (GuiaId is not null || Guia == GuiaDoAtendimento.Enviada)
        {
            throw new RegraVioladaException("A guia deste atendimento já foi criada: cancele a guia no faturamento antes de trocar.", "guia");
        }

        ConferirConvenios(convenioId, tabelaDoConvenioId);
    }

    /// <summary>Troca a forma. No atendido, a guia passa a pendente (convênio) ou deixa de se aplicar (particular).</summary>
    public void TrocarForma(Guid? convenioId, Guid? tabelaDoConvenioId)
    {
        ConferirTrocaDeForma(convenioId, tabelaDoConvenioId);
        ConvenioId = convenioId;
        TabelaDoConvenioId = tabelaDoConvenioId;
        if (Aberto) return; // antes da chegada a guia ainda não existe: fica como está
        var pendente = Situacao == SituacaoDoAgendamento.Atendido && convenioId is not null;
        Guia = pendente ? GuiaDoAtendimento.Pendente : GuiaDoAtendimento.NaoSeAplica;
        MotivoDaGuiaPendente = pendente ? "A guia ainda não foi criada." : null;
    }
}
