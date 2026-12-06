using System.Globalization;
using CDML.Aplicacao.Recepcao.ComandoDaAgenda;
using Microsoft.AspNetCore.Components;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// A ação pedida pelo endereço (?acao=agendar, encaixe, remarcar, cancelar…), de outra tela, do sino ou do Ctrl K (agenda por comando
/// escrito, docs/decisoes/agenda-por-comando.md): abre o pop-out de sempre, com o que a origem sabe, e sai do endereço (B28).
/// Arquivo à parte: a Agenda.razor não cresce (conferir-tamanho).
/// </summary>
public partial class Agenda
{
    // Agenda por comando escrito: "comando=1" diz que o Ctrl K guardou o que é para conferir (ComandoDaAgendaPendente); no remarcar, o novo dia e hora.
    [SupplyParameterFromQuery(Name = "comando")] public int? ComandoPedido { get; set; }
    [SupplyParameterFromQuery(Name = "novodia")] public string? NovoDiaNaUrl { get; set; }
    [SupplyParameterFromQuery(Name = "novahora")] public string? NovaHoraNaUrl { get; set; }

    private bool _limparAcao;

    /// <summary>O endereço cuja ação já foi tratada: a mesma ação não abre duas vezes.</summary>
    private string? _enderecoTratado;

    /// <summary>
    /// A ação que chega com a Agenda já aberta (o Ctrl K leva a ?acao=agendar sem trocar de tela): o componente não nasce de novo, então
    /// a ação se trata aqui, uma vez por endereço. Só a do comando (comando=1): as outras origens trocam de tela e chegam pelo OnInitialized.
    /// O dia pedido vem antes, para o remarcar e o cancelar acharem o horário na grade.
    /// </summary>
    protected override async Task OnParametersSetAsync()
    {
        if (_enderecoTratado is null || Acao is null || ComandoPedido != 1 || Nav.Uri == _enderecoTratado) return;
        _enderecoTratado = Nav.Uri;
        if (DateOnly.TryParseExact(DiaPedido, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && (d != _dia || _visao != "dia"))
        {
            (_dia, _visao) = (d, "dia");
            await CarregarAsync();
        }

        await TratarAcaoAsync();
        _limparAcao = true;
    }

    /// <summary>A ação pedida pelo endereço (de outra tela, do sino, do Ctrl K): abre o pop-out de sempre, com o que a origem sabe.</summary>
    private async Task TratarAcaoAsync()
    {
        // Agenda por comando escrito: o que veio da frase, para conferir no pop-out (só o do mesmo ato e do mesmo horário).
        var doComando = ComandoPedido == 1 ? PendenteDoComando.Tomar(p => p.AgendamentoId is { } ag ? ag == AgendamentoPedido : p.PacienteId == PacientePedido) : null;
        _remarcarPara = null;
        _cancelarDoComando = null;
        switch (Acao)
        {
            // Da Minha agenda (dono, 24/11/2026): o horário livre clicado chega com o dia e a hora; sem grade, como encaixe.
            case "agendar" when Usuario.Pode(P.Agendar):
                await AbrirAgendar(null, DiaPedido is null ? null : _dia, HoraPedida, HoraPedida is not null && SemGradePedido == 1); break;
            // Agenda por comando escrito: o encaixe chega com o dia e a hora da frase (sem eles, abre como o botão Encaixar).
            case "encaixe" when Usuario.Pode(P.Agendar): await AbrirAgendar(null, DiaPedido is null ? null : _dia, HoraPedida, true); break;
            case "fluxo-agendar" when Usuario.Pode(P.Agendar): await AbrirAgendar(null, null, null, false); break;
            // v91: o endereço antigo da grade (?acao=grade) abria o horário da clínica; v93: ele mora em A clínica › Horário e feriados
            // (o redirecionamento sai no OnAfterRender, nunca na pré-renderização: lição 30).
            case "grade" or "horario-da-clinica" when Usuario.Pode(P.ConfigurarAgenda): _irParaOHorario = true; break;
            // v93: A clínica › Horário e feriados › "Bloquear horário" abre o guia de bloqueio daqui.
            case "bloquear" when Usuario.Pode(P.ConfigurarAgenda): AbrirBloqueio(); break;
            case "remarcar" when AgendamentoPedido is { } id && Usuario.Pode(P.Agendar):
                if (_gradeDoDia.Dado?.Colunas.SelectMany(c => c.Blocos).FirstOrDefault(b => b.Agendamento.AgendamentoId == id) is { } b)
                {
                    await AbrirRemarcarAsync(b.Agendamento);
                    if (ComandoPedido == 1) _remarcarPara = new(DataDaUrl(NovoDiaNaUrl), HoraDaUrl(NovaHoraNaUrl), doComando?.Conferir);
                }
                else if (ComandoPedido == 1) Notificacoes.Erro("Não achei esse horário na agenda do dia. Ele pode ter sido remarcado ou cancelado agora.");
                break;
            // Pacotes (dono, 25/11/2026): logo depois de vender o pacote no check-in, "Marcar as próximas sessões" chega aqui com o
            // horário de hoje e abre a série já preenchida (o mesmo do Agendar coberto por pacote), até as sessões sem horário.
            case "proximas" when AgendamentoPedido is { } idp && Usuario.Pode(P.Agendar):
                if (_gradeDoDia.Dado?.Colunas.SelectMany(c => c.Blocos).FirstOrDefault(b => b.Agendamento.AgendamentoId == idp) is { } bp
                    && await CobrancaAoMarcarAsync(idp) is { SessoesSemHorario: { } saldo } && saldo >= 1)
                {
                    // v89: a série das próximas sessões abre no guia, com o "Repetir" ligado e a quantidade do saldo (a semana seguinte, mesmo horário).
                    var ap = bp.Agendamento;
                    _guia = new PreenchimentoDoGuia(ap.PacienteId, ap.ProfissionalId, ap.Data.AddDays(7), ap.Inicio, bp.TipoDeAtendimentoId, false, saldo);
                    _fluxoAgendar = true;
                }
                else
                {
                    // Sem o saldo do pacote (o horário não está na grade de hoje ou o pacote não cobre mais), o atalho não fica mudo.
                    Notificacoes.Erro("Não achei sessões do pacote sem horário para este paciente. Marque pelo Agendar.");
                }
                break;
            case "cancelar" when AgendamentoPedido is { } id && Usuario.Pode(P.Agendar):
                // O endereço com o horário (ex.: do sino) chega aqui: abre a confirmação do cancelamento, com o motivo.
                if (_gradeDoDia.Dado?.Colunas.SelectMany(c => c.Blocos).FirstOrDefault(b => b.Agendamento.AgendamentoId == id) is { } bc)
                {
                    AbrirCancelar(bc.Agendamento, bc.SerieId);
                    _cancelarDoComando = doComando?.Conferir;
                }
                else if (ComandoPedido == 1) Notificacoes.Erro("Não achei esse horário na agenda do dia. Ele pode ter sido remarcado ou cancelado agora.");
                break;
        }


        if (_guia is { } g && Acao is "agendar" or "encaixe" && doComando is not null) _guia = g with { DoComando = doComando };
    }

    private static DateOnly? DataDaUrl(string? v) => DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static TimeOnly? HoraDaUrl(string? v) => TimeOnly.TryParseExact(v, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var h) ? h : null;

    /// <summary>Remarcar pelo comando: o novo dia e hora da frase e o que conferir.</summary>
    private sealed record RemarcarPara(DateOnly? Dia, TimeOnly? Hora, IReadOnlyList<ConferenciaDoComando>? Conferir);

    private RemarcarPara? _remarcarPara;
    private IReadOnlyList<ConferenciaDoComando>? _cancelarDoComando;

    /// <summary>
    /// B28: aberto o pop-out, a ação sai do endereço (sem nova entrada no histórico): recarregar ou voltar não reabre o Agendar já
    /// preenchido e não marca outro horário sem querer. Só se a pessoa ainda está na Agenda: quem já trocou de tela durante a leitura
    /// não volta para cá (v80, anel do trilho).
    /// Rodada v89 (Qualidade, robôs no relógio): NUNCA na pré-renderização. Lá, o NavigateTo vira um redirecionamento para o endereço
    /// limpo e a tela interativa nasce sem a ação: o "Marcar as próximas sessões" do guia (que chega com forceLoad) não abria nada,
    /// nem o aviso. O OnAfterRender só roda na tela interativa, que já abriu o pop-out.
    /// </summary>
    private void LimparAcaoDoEndereco()
    {
        if (!_limparAcao) return;
        _limparAcao = false;
        if (Nav.ToBaseRelativePath(Nav.Uri).StartsWith("recepcao/agenda", StringComparison.Ordinal) && Nav.Uri.Contains("acao=", StringComparison.Ordinal))
        {
            var limpo = Nav.GetUriWithQueryParameters(new Dictionary<string, object?> { ["acao"] = null, ["paciente"] = null, ["retorno"] = null, ["ag"] = null,
                ["comando"] = null, ["novodia"] = null, ["novahora"] = null });
            if (limpo != Nav.Uri) Nav.NavigateTo(limpo, replace: true);
        }
    }
}
