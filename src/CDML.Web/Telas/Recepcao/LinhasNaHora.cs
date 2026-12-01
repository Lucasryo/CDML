using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// v98-2, item 3 (dono, 30/11/2026): Chegou, Receber e Faltou aparecem na linha NA HORA do clique, sem esperar a gravação e a
/// releitura da fila. A linha mostra o previsto ("Chegou 09:12", "Pago", "Faltou") enquanto o servidor grava; recusada ou sem
/// resposta, ela volta como estava e o aviso diz o que houve. A releitura seguinte (com o dado do banco) solta o previsto.
/// Uma por circuito (a Recepção do dia guarda a sua); sem banco, testável sozinha.
/// </summary>
public sealed class LinhasNaHora
{
    private readonly Dictionary<Guid, AgendamentoNaTela> _previstas = new();
    private readonly HashSet<Guid> _gravando = new();

    /// <summary>A última linha aberta para receber (o pop-out do balcão fecha antes de avisar que recebeu).</summary>
    public AgendamentoNaTela? Ultima { get; private set; }

    public AgendamentoNaTela Lembrar(AgendamentoNaTela a) => Ultima = a;

    /// <summary>A linha como a tela mostra: a prevista, se houver, ou a lida.</summary>
    public AgendamentoNaTela Na(AgendamentoNaTela a) => _previstas.TryGetValue(a.AgendamentoId, out var p) ? p : a;

    public List<AgendamentoNaTela> Aplicar(IEnumerable<AgendamentoNaTela> itens) => itens.Select(Na).ToList();

    public bool TemPrevista(Guid agendamentoId) => _previstas.ContainsKey(agendamentoId);

    public static AgendamentoNaTela Chegou(AgendamentoNaTela a, DateTimeOffset agora, bool pago = false) =>
        a with { Situacao = SituacaoDoAgendamento.Chegou, ChegouEm = agora, Pago = a.Pago || pago };

    public static AgendamentoNaTela Faltou(AgendamentoNaTela a) => a with { Situacao = SituacaoDoAgendamento.Faltou };

    public static AgendamentoNaTela Pago(AgendamentoNaTela a) => a with { Pago = true };

    /// <summary>O que já foi gravado (o recebimento do balcão): aparece até a releitura trazer o dado do banco.</summary>
    public void Mostrar(AgendamentoNaTela prevista) => _previstas[prevista.AgendamentoId] = prevista;

    /// <summary>A fila foi relida: o dado do banco vale; fica só o previsto que ainda está gravando.</summary>
    public void Assentou()
    {
        foreach (var id in _previstas.Keys.Where(id => !_gravando.Contains(id)).ToList()) _previstas.Remove(id);
    }

    /// <summary>
    /// Mostra o previsto, redesenha e grava. Aceita: o previsto fica até a releitura. Recusada: a linha volta e o aviso diz o motivo.
    /// Sem resposta (falha de rede, servidor fora): a linha volta, o aviso pede para conferir, e o retorno é nulo.
    /// </summary>
    /// <param name="oQue">"A chegada", "A falta": o começo do aviso.</param>
    /// <param name="motivo">A frase da recusa que a tela não mostra em campo nenhum (nula: está nos campos).</param>
    public async Task<ResultadoDaAcao?> GravarAsync(AgendamentoNaTela prevista, string oQue, Func<Task<ResultadoDaAcao>> gravar, Action redesenhar,
        Action<string> avisar, Func<ResultadoDaAcao, string?> motivo, Action<Exception>? registrar = null)
    {
        ArgumentNullException.ThrowIfNull(prevista);
        ArgumentNullException.ThrowIfNull(gravar);
        ArgumentNullException.ThrowIfNull(redesenhar);
        ArgumentNullException.ThrowIfNull(avisar);
        ArgumentNullException.ThrowIfNull(motivo);
        var id = prevista.AgendamentoId;
        _previstas[id] = prevista;
        _gravando.Add(id);
        redesenhar();
        try
        {
            var r = await gravar();
            if (!r.Ok)
            {
                _previstas.Remove(id);
                avisar($"{oQue} de {prevista.Paciente} não foi registrada{(motivo(r) is { } m ? $": {m.TrimEnd('.')}" : "")}. A linha voltou como estava.");
            }

            return r;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _previstas.Remove(id);
            registrar?.Invoke(ex);
            avisar($"{oQue} de {prevista.Paciente} ficou sem resposta do sistema. A linha voltou como estava: confira e tente de novo.");
            return null;
        }
        finally
        {
            _gravando.Remove(id);
        }
    }
}
