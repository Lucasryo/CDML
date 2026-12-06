namespace CDML.Dominio.Recursos;

/// <summary>
/// v115: o "A fazer agora" (docs/decisoes/acoes-sugeridas.md), a fila de ações sugeridas da Recepção do dia. Nasce LIGADO (regra
/// da v111: função nova nasce ligada, com a rodada); nada sai sozinho, então ligar não muda o dia de ninguém além de mostrar a aba.
/// Depende da Recepção do dia: desligada a recepção, a aba some junto.
/// </summary>
public sealed class RecursosDoAFazer : IRecursosDaArea
{
    public const string AFazer = "a-fazer-agora";

    /// <summary>A rota da aba, na porta da Recepção do dia.</summary>
    public const string Rota = "recepcao/a-fazer";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(AFazer, "A fazer agora",
            "Uma fila de ações sugeridas pelo sistema, da mais urgente à de mais dinheiro: oferecer horário a quem faltou, oferecer a vaga a quem espera, confirmar amanhã, cobrar conta vencida e agendar retorno. Cada uma se aprova, adia ou dispensa; nada sai sem o clique.",
            "Recepção", "Recepção › Recepção do dia › A fazer", NovoDesde: "v115", DependeDe: CatalogoDeRecursos.RecepcaoDoDia, Rotas: [Rota]),
    ];
}
