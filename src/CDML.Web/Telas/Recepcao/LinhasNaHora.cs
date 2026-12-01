using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// A MUDANÇA que uma ação faz na linha (só o que ela muda): a situação, a hora da chegada e o pago. Aplicada sobre a linha LIDA, nunca
/// sobre uma foto velha da linha (revisão da Qualidade do bc72a752).
/// </summary>
public sealed record MudancaNaLinha(SituacaoDoAgendamento? Situacao = null, DateTimeOffset? ChegouEm = null, bool? Pago = null)
{
    public AgendamentoNaTela Aplicar(AgendamentoNaTela a) => a with
    {
        Situacao = Situacao ?? a.Situacao,
        ChegouEm = ChegouEm ?? a.ChegouEm,
        Pago = Pago ?? a.Pago,
    };
}

/// <summary>
/// v98-2, item 3 (dono, 30/11/2026): Chegou, Receber e Faltou aparecem na linha NA HORA do clique, sem esperar a gravação e a
/// releitura da fila. Cada ação guarda só a sua mudança; a linha mostrada é a lida com as mudanças por cima. Recusada ou sem resposta,
/// sai só a mudança daquela ação (a de outra ação, já gravada, fica) e o aviso diz o que houve. A releitura seguinte solta as
/// mudanças já gravadas; a que ainda grava fica. A trava é POR LINHA: outra linha grava junto. Uma por circuito; sem banco,
/// testável sozinha.
/// </summary>
public sealed class LinhasNaHora
{
    private sealed class Previsto(MudancaNaLinha mudanca, bool gravando)
    {
        public MudancaNaLinha Mudanca { get; } = mudanca;

        public bool Gravando { get; set; } = gravando;
    }

    private readonly Dictionary<Guid, List<Previsto>> _previstos = new();

    /// <summary>A última linha aberta para receber (o pop-out do balcão fecha antes de avisar que recebeu).</summary>
    public AgendamentoNaTela? Ultima { get; private set; }

    public AgendamentoNaTela Lembrar(AgendamentoNaTela a) => Ultima = a;

    public static MudancaNaLinha Chegou(DateTimeOffset agora, bool pago = false) => new(SituacaoDoAgendamento.Chegou, agora, pago ? true : null);

    public static MudancaNaLinha Faltou() => new(SituacaoDoAgendamento.Faltou);

    public static MudancaNaLinha Pago() => new(Pago: true);

    /// <summary>A linha como a tela mostra: a lida, com as mudanças previstas por cima, na ordem em que foram feitas.</summary>
    public AgendamentoNaTela Na(AgendamentoNaTela a) =>
        _previstos.TryGetValue(a.AgendamentoId, out var lista) ? lista.Aggregate(a, (linha, p) => p.Mudanca.Aplicar(linha)) : a;

    public List<AgendamentoNaTela> Aplicar(IEnumerable<AgendamentoNaTela> itens) => itens.Select(Na).ToList();

    /// <summary>A linha <paramref name="id"/> da fila lida, com as mudanças por cima (nula se não está na fila).</summary>
    public AgendamentoNaTela? Da(IEnumerable<AgendamentoNaTela>? itens, Guid id) => itens?.FirstOrDefault(x => x.AgendamentoId == id) is { } a ? Na(a) : null;

    /// <summary>A linha tem uma ação gravando agora (a trava é por linha).</summary>
    public bool Grava(Guid agendamentoId) => _previstos.TryGetValue(agendamentoId, out var lista) && lista.Exists(p => p.Gravando);

    public bool TemPrevista(Guid agendamentoId) => _previstos.ContainsKey(agendamentoId);

    /// <summary>O que já foi gravado (o recebimento do balcão): aparece até a releitura trazer o dado do banco.</summary>
    public void Mostrar(Guid agendamentoId, MudancaNaLinha mudanca) => Acrescentar(agendamentoId, new Previsto(mudanca, gravando: false));

    /// <summary>A fila foi relida: o dado do banco vale; fica só a mudança que ainda está gravando.</summary>
    public void Assentou()
    {
        foreach (var (id, lista) in _previstos.ToList())
        {
            lista.RemoveAll(p => !p.Gravando);
            if (lista.Count == 0) _previstos.Remove(id);
        }
    }

    /// <summary>
    /// Mostra a mudança, redesenha e grava. Aceita: a mudança fica até a releitura. Recusada: sai SÓ esta mudança e o aviso diz o
    /// motivo. Sem resposta (falha de rede, servidor fora): sai esta mudança, o aviso pede para conferir, e o retorno é nulo.
    /// </summary>
    /// <param name="oQue">"A chegada", "A falta": o começo do aviso.</param>
    /// <param name="motivo">A frase da recusa que a tela não mostra em campo nenhum (nula: está nos campos).</param>
    public async Task<ResultadoDaAcao?> GravarAsync(AgendamentoNaTela a, MudancaNaLinha mudanca, string oQue, Func<Task<ResultadoDaAcao>> gravar, Action redesenhar,
        Action<string> avisar, Func<ResultadoDaAcao, string?> motivo, Action<Exception>? registrar = null)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(gravar);
        ArgumentNullException.ThrowIfNull(redesenhar);
        ArgumentNullException.ThrowIfNull(avisar);
        ArgumentNullException.ThrowIfNull(motivo);
        var previsto = new Previsto(mudanca, gravando: true);
        Acrescentar(a.AgendamentoId, previsto);
        redesenhar();
        try
        {
            var r = await gravar();
            if (!r.Ok)
            {
                Tirar(a.AgendamentoId, previsto);
                avisar($"{oQue} de {a.Paciente} não foi registrada{(motivo(r) is { } m ? $": {m.TrimEnd('.')}" : "")}. A linha voltou como estava.");
            }

            return r;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            Tirar(a.AgendamentoId, previsto);
            registrar?.Invoke(ex);
            avisar($"{oQue} de {a.Paciente} ficou sem resposta do sistema. A linha voltou como estava: confira e tente de novo.");
            return null;
        }
        finally
        {
            previsto.Gravando = false;
        }
    }

    private void Acrescentar(Guid id, Previsto previsto)
    {
        if (!_previstos.TryGetValue(id, out var lista)) _previstos[id] = lista = [];
        lista.Add(previsto);
    }

    private void Tirar(Guid id, Previsto previsto)
    {
        if (!_previstos.TryGetValue(id, out var lista)) return;
        lista.Remove(previsto);
        if (lista.Count == 0) _previstos.Remove(id);
    }
}
