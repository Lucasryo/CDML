using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v100 (cliente, 01/12/2026): "Trocar atendimento" e "Ajustar valor" no rodapé do detalhe do paciente. Nunca pop-out sobre
/// pop-out: abrir a troca fecha o detalhe; gravada, a fila é relida. Arquivo à parte: a RecepcaoDoDia.razor não cresce.
/// </summary>
public partial class RecepcaoDoDia
{
    private Guid? _trocando;
    private bool _trocandoSoValor;

    private IEnumerable<AcaoDoPainel> AcoesDaTroca(AgendamentoNaTela a)
    {
        if (a.Situacao is SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou) yield break;
        if (Usuario.Pode(P.Agendar)) yield return new("trocar-atendimento", "Trocar atendimento", "texto", Cb(() => AbrirTrocaAsync(a, soValor: false)));
        // v118 (A1): o horário de HOJE lançado com o profissional ou o paciente errado se corrige no lugar (o de outro dia é da correção do gerente).
        if (Usuario.Pode(P.CorrigirProfissionalOuPaciente) && a.Data == Relogio.Hoje)
            yield return new("corrigir-profissional-ou-paciente", "Corrigir profissional ou paciente", "texto", Cb(() => AbrirCorrecaoDoHorarioAsync(a)));
        if (Usuario.Pode(P.Agendar) && TrocaDeFormaNaTela.Cabe(a)) yield return new(TrocaDeFormaNaTela.Chave, TrocaDeFormaNaTela.Acao, "texto", Cb(() => AbrirFormaAsync(a)));
        // v117 (dono, 07/12/2026): quem não pode mudar o valor vê o botão travado, com o porquê, e não um botão que sumiu.
        if (a.Particular) yield return new("ajustar-valor", "Ajustar valor", "texto", Cb(() => AbrirTrocaAsync(a, soValor: true)), Motivo: Usuario.Pode(P.AjustarValorDoAtendimento) ? null : TrocaDoAtendimento.SoOGerenteMudaOValor);
        if (PacoteNaLinha.Cabe(a, Usuario)) yield return new(PacoteNaLinha.Chave(a), PacoteNaLinha.Rotulo(a), "texto", Cb(() => AbrirPacoteAsync(a)));
        if (PodeAcrescentar(a)) yield return new("acrescentar-procedimento", "Acrescentar procedimento", "texto", Cb(() => AbrirAcrescimoAsync(a)));
    }

    // v109 (dono, 03/12/2026: "precisa acrescentar procedimento"): o pop-out AcrescentarProcedimento, também daqui (a .razor não cresce).
    private Guid? _acrescentando;

    /// <summary>v114: qualquer linha que não foi cancelada nem teve falta, com a permissão de receber no balcão.</summary>
    private bool PodeAcrescentar(AgendamentoNaTela a) => Usuario.Pode(P.ReceberNoBalcao) && a.Situacao is not (SituacaoDoAgendamento.Cancelado or SituacaoDoAgendamento.Faltou);

    /// <summary>O extra acrescentado na chegada se recebe sem dar saída (o paciente ainda vai ser atendido).</summary>
    private static bool AntesDoAtendimento(AgendamentoNaTela a) => a.Situacao == SituacaoDoAgendamento.Chegou;

    private async Task ExtraRecebidoAsync()
    {
        await SelecionarAsync(null);
        await CarregarAsync();
    }

    private async Task AbrirAcrescimoAsync(AgendamentoNaTela a)
    {
        await SelecionarAsync(null);
        _acrescentando = a.AgendamentoId;
    }

    private async Task AbrirTrocaAsync(AgendamentoNaTela a, bool soValor)
    {
        await SelecionarAsync(null);
        (_trocando, _trocandoSoValor) = (a.AgendamentoId, soValor);
    }

    private Task TrocaFeitaAsync() => CarregarAsync();

    // v118 (A1): o pop-out CorrecaoDoHorario (profissional ou paciente errado), também daqui.
    private Guid? _corrigindoHorario;

    private async Task AbrirCorrecaoDoHorarioAsync(AgendamentoNaTela a)
    {
        await SelecionarAsync(null);
        _corrigindoHorario = a.AgendamentoId;
    }

    // v117 (Chefe, LQ2): "Não usar o pacote" / "Usar o pacote de novo", ação própria da linha (era de dentro do Ajustar valor).
    private AgendamentoNaTela? _pacoteDoAtendimento;

    private async Task AbrirPacoteAsync(AgendamentoNaTela a)
    {
        await SelecionarAsync(null);
        _pacoteDoAtendimento = a;
    }

    // v114 (dono, 05/12/2026): "Trocar particular ou convênio" em qualquer situação viva (o pop-out TrocarFormaDoAtendimento).
    private AgendamentoNaTela? _trocandoForma;

    private async Task AbrirFormaAsync(AgendamentoNaTela a)
    {
        await SelecionarAsync(null);
        _trocandoForma = a;
    }

    /// <summary>
    /// v104 (dono, 02/12/2026): o importado sem tipo não tem preço nem conta; o selo "A receber · escolher o tipo" é um botão que abre a
    /// troca e, escolhido o tipo, a conta nasce com o preço dele (a regra da troca). O Receber da linha continua (valor informado).
    /// </summary>
    private bool EscolherOTipoNaLinha(AgendamentoNaTela a) => a.SemValor && a.SemTipo && !a.ExtraAReceber && a.SaiuEm is null && Usuario.Pode(P.Agendar)
        && (a.Aberto || a.Situacao is SituacaoDoAgendamento.Chegou or SituacaoDoAgendamento.EmAtendimento);
}
