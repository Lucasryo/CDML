using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;
using P = CDML.Aplicacao.Recepcao.PermissoesDaRecepcao;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// U5 (teste de uso 01/12): na lista do dia, só o "Chegou" da linha de agora (ou da próxima) é botão cheio; os outros ficam em
/// contorno. Uma ação principal por vista. A escolha mora em RotulosDaRecepcao.ChegadaEmDestaque (testada); aqui só se liga.
/// Arquivo à parte: a RecepcaoDoDia.razor é grande e não cresce (conferir-tamanho).
/// </summary>
public partial class RecepcaoDoDia
{
    private bool PodeChegar(AgendamentoNaTela a) => a.Aberto && a.Data == Relogio.Hoje && Usuario.Pode(P.RegistrarChegada);

    // ───── v109: "Como vai pagar hoje?" (a regra em PerguntaDoPagamento; o desenho em ConvenioNaChegada) ─────

    /// <summary>A resposta vale só para o horário em que foi dada: abrir outro paciente começa sem resposta.</summary>
    private (Guid Agendamento, PagamentoNaChegada Forma)? _pagaHoje;
    private Guid? _faltaEscolherDe;

    private Guid? ConvenioDaPergunta(AgendamentoNaTela a) => PerguntaDoPagamento.ConvenioDaPergunta(a, _chegada, _convenios);

    private PagamentoNaChegada? FormaDe(AgendamentoNaTela a) =>
        _pagaHoje is { } p && p.Agendamento == a.AgendamentoId && ConvenioDaPergunta(a) is not null ? p.Forma : null;

    /// <summary>Há pergunta e ela não foi respondida: o registrar fica travado.</summary>
    private bool PerguntaAberta(AgendamentoNaTela a) => ConvenioDaPergunta(a) is not null && FormaDe(a) is null;

    private Task EscolherPagamento(AgendamentoNaTela a, string? valor)
    {
        var forma = PerguntaDoPagamento.De(valor);
        _pagaHoje = (a.AgendamentoId, forma);
        _faltaEscolherDe = null;
        // Convênio: a operadora da pergunta (a carteirinha dela volta preenchida). Particular: a tabela do particular, ou o cartão sem ANS já marcado.
        return TrocarAFormaAsync(a, forma == PagamentoNaChegada.Convenio ? ConvenioDaPergunta(a)?.ToString() : a.TabelaDoConvenioId?.ToString());
    }

    // ───── v114 (dono, 05/12/2026): o valor muda NA HORA em que o "Vai por" muda, antes de gravar; e a forma nova é gravada antes de
    // receber (o recebimento lê a conta gravada: escolhia-se a assistência e recebia-se o preço do particular) ─────

    /// <summary>A prévia da troca para a forma escolhida agora (o serviço não grava nada). Sem a prévia lida: lendo.</summary>
    private (Guid Agendamento, Guid? VaiPor, PreviaDaFormaNaTela? Lida)? _previaDaForma;

    /// <summary>Na conferência aberta (o fluxo ou o detalhe), a forma escolhida difere da do horário.</summary>
    private bool FormaMudou(AgendamentoNaTela a) => a.Aberto && a.AgendamentoId == (_chegando?.AgendamentoId ?? _escolhido) && _convenioEscolhido != a.VaiPor;

    private PreviaDaFormaNaTela? PreviaLida(AgendamentoNaTela a) =>
        FormaMudou(a) && _previaDaForma is { Lida: { } lida } p && p.Agendamento == a.AgendamentoId && p.VaiPor == _convenioEscolhido ? lida : null;

    private async Task TrocarAFormaAsync(AgendamentoNaTela a, string? valor)
    {
        TrocarConvenio(valor);
        var escolhido = _convenioEscolhido;
        _previaDaForma = null;
        if (escolhido == a.VaiPor) return;
        _previaDaForma = (a.AgendamentoId, escolhido, null);
        try
        {
            var lida = await Servico.PreverTrocaDeFormaAsync(a.AgendamentoId, escolhido);
            if (_previaDaForma is { } p && p.Agendamento == a.AgendamentoId && p.VaiPor == escolhido) _previaDaForma = (a.AgendamentoId, escolhido, lida);
        }
#pragma warning disable CA1031 // sem a prévia, o resumo diz que o valor sai ao gravar; a troca continua valendo
        catch (Exception ex) { PreviaNaoLida(Log, ex); }
#pragma warning restore CA1031
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Recepção do dia: prévia da troca de forma não lida")]
    private static partial void PreviaNaoLida(ILogger log, Exception ex);

    /// <summary>A recusa da troca (o serviço diz por quê), junto do campo "Vai por".</summary>
    private string? RecusaDaForma(AgendamentoNaTela a) => PreviaLida(a)?.Recusa;

    /// <summary>O que a troca faz com o valor, junto do campo: "De R$ 350,00 (Particular) para R$ 300,00 (Assistência)."</summary>
    private string? TextoDaTroca(AgendamentoNaTela a)
    {
        if (PreviaLida(a)?.Previa is not { } p) return null;
        var valores = p is { ValorDe: { } de, ValorPara: { } para } ? $"De {Formato.Dinheiro(de)} para {Formato.Dinheiro(para)}."
            : p.PedeValor ? "A tabela dele não tem preço para este atendimento: o valor se informa no balcão."
            : p.ValorPara is { } so ? $"Passa a {Formato.Dinheiro(so)}." : null;
        return string.Join(" ", new[] { valores, p.ADevolver > 0 ? $"Devolver {Formato.Dinheiro(p.ADevolver)} no caixa." : null, p.Aviso }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } t ? t : null;
    }

    /// <summary>A linha "Pagamento" do resumo da chegada: a da conta gravada ou, com a forma trocada na tela, a da forma nova.</summary>
    private string? PagamentoNoResumo(AgendamentoNaTela a)
    {
        if (!FormaMudou(a)) return RotulosDaRecepcao.Pagamento(a)?.Texto;
        if (!EscolhidoSemAns && _convenioEscolhido is not null) return "Convênio · sem cobrança no balcão";
        if (_previaDaForma is not { Lida: not null }) return "Calculando o valor…";
        if (PreviaLida(a)?.Previa is not { } p) return RotulosDaRecepcao.Pagamento(a)?.Texto;   // recusada: fica a conta de agora; a frase está no campo
        return p.PedeValor ? "A receber · valor no balcão"
            : p.ValorPara is null ? "Sem cobrança no balcão"
            : p.AReceber > 0 ? $"A receber {Formato.Dinheiro(p.AReceber)}"
            : p.ADevolver > 0 ? $"Pago · devolver {Formato.Dinheiro(p.ADevolver)}" : "Pago";
    }

    /// <summary>O rótulo do botão que grava a troca no detalhe, antes de receber.</summary>
    private string RotuloDaTroca(AgendamentoNaTela a) =>
        PreviaLida(a)?.Previa is { AReceber: > 0, PedeValor: false } p ? $"Trocar e receber {Formato.Dinheiro(p.AReceber)}" : "Trocar a forma e seguir";

    private string TextoDoBloco(AgendamentoNaTela a) =>
        $"Vai por {VaiPorNaTela.Nome(_convenioEscolhido, _convenios, a)}. {TextoDaTroca(a) ?? "O valor é o da tabela dele."} A troca é gravada antes de receber.";

    /// <summary>
    /// Grava a forma escolhida ANTES de receber (IAgendaNaTela.TrocarFormaAsync: não registra a chegada) e relê a linha: o recebimento
    /// abre com a conta nova. Falso: recusada (a frase fica na tela) ou a forma nova não se recebe no balcão (a chegada segue sem receber).
    /// </summary>
    private async Task<bool> GravarAFormaAsync(AgendamentoNaTela a)
    {
        _r = null;
        if (!FormaMudou(a)) return true;
        if (_gravando) return false;
        _gravando = true;
        try
        {
            var r = await Servico.TrocarFormaAsync(a.AgendamentoId, _convenioEscolhido, null);
            if (!r.Ok)
            {
                _r = r;
                return false;
            }

            _previaDaForma = null;
            await CarregarAsync();
            if (_naHora.Da(_leitura.Dado?.Itens, a.AgendamentoId) is not { } nova) return false;
            if (_chegando is not null) _chegando = nova;
            return ReceberNaChegada(nova);
        }
        finally { _gravando = false; _ouvinte?.Retomar(); }
    }

    /// <summary>
    /// Qualidade (v109): a pergunta do particular com carteirinha no cadastro depende da leitura da chegada; até ela voltar (ou
    /// falhar), o registrar fica travado, senão um clique rápido registrava sem perguntar.
    /// </summary>
    private Guid? _lidaPara;

    private bool LendoAChegada(AgendamentoNaTela a) => a.Aberto && _lidaPara != a.AgendamentoId;

    /// <summary>O registrar espera a leitura e a resposta da pergunta.</summary>
    private bool ChegadaTravada(AgendamentoNaTela a) => LendoAChegada(a) || PerguntaAberta(a);

    private Task PedirAEscolha(AgendamentoNaTela a)
    {
        if (PerguntaAberta(a)) _faltaEscolherDe = a.AgendamentoId;   // lendo: o clique espera a leitura, sem aviso
        return Task.CompletedTask;
    }

    /// <summary>O horário aberto vai pela operadora escolhida agora (não pelo particular): a chegada não cobra.</summary>
    private bool VaiPorOperadora(AgendamentoNaTela a) =>
        a.ConvenioId is null && a.AgendamentoId == (_chegando?.AgendamentoId ?? _escolhido) && _convenioEscolhido is not null && !EscolhidoSemAns;

    /// <summary>
    /// Depois da chegada do fluxo: saiu do convênio para o particular (ou o cartão), a conta nasceu na chegada; no fim, o valor e o
    /// "Receber" (o balcão), um pop-out por vez.
    /// </summary>
    private async Task DepoisDaChegadaAsync(AgendamentoNaTela antes, AgendamentoNaTela nova, bool pago)
    {
        _chegando = nova;
        if (pago || antes.ConvenioId is null || nova.ConvenioId is not null || !ReceberNaLinha(nova)) return;
        await FecharChegadaAsync();
        _recebendo = _naHora.Lembrar(nova);
    }

    private string TipoDoChegou(AgendamentoNaTela a, DateTimeOffset agora) =>
        _leitura.Dado is { } fila && RotulosDaRecepcao.ChegadaEmDestaque(fila.Itens, TimeOnly.FromDateTime(Formato.NaClinica(agora).DateTime), PodeChegar) == a.AgendamentoId
            ? "principal" : "secundario";

    /// <summary>
    /// O Desfazer do fim (a regra é do motor: Agendamento.DesfazerChegada): aparece enquanto ela pode valer, ou seja, chegada com
    /// horário, sem chamada e no mesmo dia (v118, M2: antes, 5 minutos). Fora disso, o motor recusa com a frase dele.
    /// </summary>
    private bool PodeDesfazerAChegada(AgendamentoNaTela a) => _passoDaChegada == PassoPronto && ChegadaDesfazivel(a);

    /// <summary>v118 (M2): chegada de hoje, com horário, que o médico ainda não chamou (a mesma regra do motor, para a tela não oferecer o que ele recusa).</summary>
    private bool ChegadaDesfazivel(AgendamentoNaTela a) =>
        !a.SemHorario && a.ChamadoEm is null && a.Situacao == SituacaoDoAgendamento.Chegou
        && a.ChegouEm is { } chegou && DateOnly.FromDateTime(chegou.ToOffset(Relogio.Agora.Offset).DateTime) == Relogio.Hoje;

    /// <summary>
    /// v118 (M2): "Desfazer a chegada" no detalhe do horário, até o médico chamar. Pergunta antes (a linha volta a "Agendado"); o
    /// pagamento não volta junto, e a frase diz onde devolver.
    /// </summary>
    private async Task DesfazerChegadaNoDetalheAsync(AgendamentoNaTela a)
    {
        var pago = a.Pago || a.RecebimentoId is not null;
        if (!await Dialogos.ConfirmarAsync($"Desfazer a chegada de {a.Paciente}?",
                pago ? "O horário volta a marcado. O pagamento fica: para devolver, use “Devolver…” em Entradas e saídas." : "O horário volta a marcado, como antes da chegada.",
                "Desfazer a chegada")) return;
        await AgirAsync(a, () => Servico.DesfazerChegadaAsync(a.AgendamentoId), "Chegada desfeita", null);
    }
}
