namespace CDML.Web.Moldura;

/// <summary>
/// O aviso em tempo real do chat da equipe, dentro do servidor (Blazor Server já fala com cada navegador pelo SignalR do
/// circuito): quem envia publica "mudou a conversa X, para estas pessoas"; cada ícone e painel aberto das pessoas avisadas relê,
/// no próprio circuito (InvokeAsync) e com o próprio escopo por chamada: nada de leitura em paralelo no mesmo DbContext.
/// Um só por servidor (singleton). Em mais de um servidor, este canal passa a ser um backplane; hoje a clínica roda em um.
/// </summary>
public sealed class CanalDoChat
{
    public event Action<Guid, IReadOnlyCollection<Guid>>? Mudou;

    public void Publicar(Guid conversaId, IReadOnlyCollection<Guid> pessoas) => Mudou?.Invoke(conversaId, pessoas);

    /// <summary>"Fulano está digitando…": quem escreve avisa (no máximo a cada 2 s); quem está com a conversa aberta mostra por ~3 s.</summary>
    public event Action<Guid, Guid, string>? Digitando;

    public void Digitar(Guid conversaId, Guid usuarioId, string nome) => Digitando?.Invoke(conversaId, usuarioId, nome);
}
