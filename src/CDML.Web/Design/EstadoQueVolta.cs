using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace CDML.Web.Design;

/// <summary>
/// v113 (.NET 10): a porta do GuardaDoDigitado para o estado que o Blazor guarda quando o circuito é pausado ou descartado e
/// devolve quando ele é retomado. Onde o Blazor não oferece esse estado (testes de tela, sem circuito), nada é guardado nem
/// devolvido e a tela funciona igual.
/// </summary>
public sealed class EstadoQueVolta(PersistentComponentState? estado = null)
{
    private readonly PersistentComponentState? _estado = estado; // sem o serviço do Blazor (testes de tela), fica nulo

    /// <summary>Chama <paramref name="guardar"/> na hora em que o circuito guarda o estado. Devolve o que desfaz a inscrição.</summary>
    public IDisposable? AoGuardar(Func<Task> guardar) => _estado?.RegisterOnPersisting(guardar, RenderMode.InteractiveServer);

    /// <summary>Guarda o valor com o nome dado; só vale dentro do <see cref="AoGuardar"/>.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "O CDML não é publicado com corte de código; os valores são registros simples.")]
    public void Guardar<TValor>(string nome, TValor valor) => _estado?.PersistAsJson(nome, valor);

    /// <summary>Tira, uma vez, o valor que voltou com o circuito retomado.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "O CDML não é publicado com corte de código; os valores são registros simples.")]
    public bool Tirar<TValor>(string nome, [NotNullWhen(true)] out TValor? valor)
        where TValor : class
    {
        valor = null;
        return _estado is not null && _estado.TryTakeFromJson(nome, out valor) && valor is not null;
    }
}
