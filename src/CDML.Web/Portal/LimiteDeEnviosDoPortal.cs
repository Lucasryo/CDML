using System.Collections.Concurrent;
using CDML.Aplicacao.Portas;

namespace CDML.Web.Portal;

/// <summary>
/// v112: limite de tentativas nos envios do portal do paciente (cheguei, confirmar, vou me atrasar, pré-consulta, nota), por paciente
/// e por endereço de origem, na memória do próprio servidor (sem serviço externo; uma instalação, um processo). Janela corrida de um
/// minuto: quem usa de verdade nunca chega perto; a rajada recebe "tente de novo em instantes" e nada é gravado. O endereço tem teto
/// maior, porque a sala de espera inteira sai pelo mesmo Wi-Fi. Não guarda nada além da hora dos envios do último minuto.
/// </summary>
public sealed class LimiteDeEnviosDoPortal(IRelogio relogio)
{
    public const int PorPaciente = 30;
    public const int PorEndereco = 120;
    public const string Frase = "Muitas tentativas em pouco tempo. Tente de novo em instantes.";
    private const int ChavesAntesDaLimpeza = 5000;
    private static readonly TimeSpan Janela = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _envios = new(StringComparer.Ordinal);

    /// <summary>Conta este envio e diz se ele passa. Recusado pelo paciente, não gasta a cota do endereço.</summary>
    public bool Permite(Guid pacienteId, string? endereco)
    {
        var agora = relogio.Agora;
        if (_envios.Count > ChavesAntesDaLimpeza) Limpar(agora);
        return Conta($"p:{pacienteId:N}", PorPaciente, agora) && (string.IsNullOrWhiteSpace(endereco) || Conta($"e:{endereco}", PorEndereco, agora));
    }

    private bool Conta(string chave, int teto, DateTimeOffset agora)
    {
        var fila = _envios.GetOrAdd(chave, _ => new Queue<DateTimeOffset>());
        lock (fila)
        {
            while (fila.Count > 0 && agora - fila.Peek() >= Janela) fila.Dequeue();
            if (fila.Count >= teto) return false;
            fila.Enqueue(agora);
            return true;
        }
    }

    private void Limpar(DateTimeOffset agora)
    {
        foreach (var (chave, fila) in _envios)
        {
            lock (fila)
            {
                while (fila.Count > 0 && agora - fila.Peek() >= Janela) fila.Dequeue();
                if (fila.Count == 0) _envios.TryRemove(chave, out _);
            }
        }
    }
}
