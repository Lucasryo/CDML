namespace CDML.Dominio.Recursos;

/// <summary>
/// v111, Copiloto do consultório: dois recursos, sem serviço externo e sem modelo. "Antes de entrar" resume o que já está
/// registrado do paciente; "Ações do que você escreveu" lê a evolução do médico e oferece fichas que ele confirma. Nenhum dos
/// dois sugere conduta, exame, dose ou diagnóstico. Ligados por padrão; a clínica desliga em Configuração › Recursos.
/// </summary>
public sealed class RecursosDoConsultorioCopiloto : IRecursosDaArea
{
    public const string AntesDeEntrar = "antes-de-entrar";
    public const string AcoesDoQueEscreveu = "acoes-do-que-escreveu";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(AntesDeEntrar, "Antes de entrar", "Um resumo curto do paciente ao abrir o atendimento: a última vinda, o que mudou, alergias, exames trazidos e o retorno.",
            "Consultório", "Consultório › Meu dia e Atendimento", NovoDesde: "v111"),
        new(AcoesDoQueEscreveu, "Ações do que você escreveu", "Retorno, pedido de exame, encaminhamento e atestado escritos na evolução viram fichas que o médico confirma.",
            "Consultório", "Consultório › Atendimento › Evolução", NovoDesde: "v111"),
    ];
}
