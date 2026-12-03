namespace CDML.Web.Design;

/// <summary>
/// Uma linha da <c>ListaDeEscolha</c> (v108): o valor devolvido, o rótulo lido e, quando ajudam a decidir, a hora à esquerda,
/// o apoio à direita e o grupo em que a linha aparece. Com <see cref="Destaque"/>, a hora fica em lagoa e o apoio vira selo
/// (o paciente "Em atendimento" na lista de hoje).
/// </summary>
/// <param name="Valor">O valor devolvido à tela.</param>
/// <param name="Rotulo">O nome da linha ("Paciente de Exemplo", "Tireoide com Doppler").</param>
/// <param name="Hora">A hora à esquerda ("09:30"), em números de mesma largura.</param>
/// <param name="Apoio">O texto curto à direita ("Aguardando", "qui, 03/12 · Dra. Exemplo").</param>
/// <param name="Grupo">O título do grupo ("Meus modelos"). Linhas sem grupo usam o rótulo da lista.</param>
/// <param name="Destaque">A linha de agora: hora em lagoa e o apoio como selo.</param>
/// <param name="Inteiro">O nome inteiro, quando a linha mostra só o resto do grupo ("Tireoide com Doppler" no grupo
/// "Ultrassonografia"): vai para a dica (title) e para o leitor de tela.</param>
public sealed record ItemDeEscolha(string Valor, string Rotulo, string? Hora = null, string? Apoio = null, string? Grupo = null, bool Destaque = false, string? Inteiro = null);
