namespace CDML.Dominio.Recursos;

/// <summary>
/// v115, Assistente da consulta (IA): organizar o rascunho da evolução em SOAP e listar pontos de atenção para o médico conferir.
/// É o único recurso que manda texto clínico (pseudonimizado) a um serviço de fora, por isso nasce DESLIGADO e só liga com a
/// decisão registrada da direção (CLAUDE.md, CX 5) e a chave configurada na instalação (docs/decisoes/assistente-da-consulta-ia.md).
/// </summary>
public sealed class RecursosDoAssistente : IRecursosDaArea
{
    public const string AssistenteDaConsulta = "assistente-da-consulta";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(AssistenteDaConsulta, "Assistente da consulta (IA)",
            "Organiza o rascunho da evolução em SOAP e lista pontos para o médico conferir. O texto sai sem nome, CPF nem contato do paciente; nada entra no prontuário sem o clique do médico.",
            "Consultório", "Consultório › Atendimento › Evolução", LigadoPorPadrao: false, NovoDesde: "v115"),
    ];
}
