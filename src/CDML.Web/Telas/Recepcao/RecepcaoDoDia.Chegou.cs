using CDML.Aplicacao.Recepcao;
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

    private void EscolherPagamento(AgendamentoNaTela a, string? valor)
    {
        var forma = PerguntaDoPagamento.De(valor);
        _pagaHoje = (a.AgendamentoId, forma);
        _faltaEscolherDe = null;
        // Convênio: a operadora da pergunta (a carteirinha dela volta preenchida). Particular: a tabela do particular, ou o cartão sem ANS já marcado.
        TrocarConvenio(forma == PagamentoNaChegada.Convenio ? ConvenioDaPergunta(a)?.ToString() : a.TabelaDoConvenioId?.ToString());
    }

    private Task PedirAEscolha(AgendamentoNaTela a)
    {
        _faltaEscolherDe = a.AgendamentoId;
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
}
