using CDML.Dominio.Consultorio;

namespace CDML.Web.Telas.Consultorio.Documentos;

/// <summary>
/// v111: o que o painel "Medidas" guarda enquanto o médico vai e volta entre o texto e a prévia do laudo. Fica na tela do fluxo
/// (o painel some e volta a cada passo): os laudos anteriores são lidos uma vez por paciente, e cada laudo comparado entra em
/// "Quem leu o prontuário" uma vez só.
/// </summary>
public sealed class MedidasDoFluxo
{
    /// <summary>As medidas válidas de agora. Na emissão, só fica guardada a que o texto final do laudo traz.</summary>
    public IReadOnlyList<MedidaDoLaudo> Medidas { get; set; } = [];

    /// <summary>De quem são os <see cref="Anteriores"/> (nulo: ainda não lidos).</summary>
    public Guid? PacienteLido { get; private set; }

    public IReadOnlyList<LaudoAnterior> Anteriores { get; private set; } = [];

    /// <summary>Os laudos anteriores cuja leitura já foi pedida ao registro (para não pedir duas vezes).</summary>
    public HashSet<Guid> Pedidos { get; } = [];

    /// <summary>Os laudos anteriores com a leitura registrada: só eles aparecem na comparação.</summary>
    public HashSet<Guid> Registrados { get; } = [];

    public void Esquecer()
    {
        (PacienteLido, Anteriores) = (null, []);
        Pedidos.Clear();
        Registrados.Clear();
    }

    public void Lendo(Guid pacienteId)
    {
        Esquecer();
        PacienteLido = pacienteId;
    }

    public void Lidos(Guid pacienteId, IReadOnlyList<LaudoAnterior> anteriores)
    {
        if (PacienteLido == pacienteId) Anteriores = anteriores;
    }
}
