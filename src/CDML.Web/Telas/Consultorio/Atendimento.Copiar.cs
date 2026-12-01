namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// Teste de uso 01/12 (Médico): "Copiar a última evolução" perguntava "Substituir a evolução de hoje?" e só depois dizia que não
/// havia nada para copiar. Agora confere antes, com a mesma lista das "Evoluções anteriores" (as finalizadas, menos a de hoje):
/// sem nenhuma, avisa direto com a frase do motor e não pergunta nada. Arquivo à parte: a Atendimento.razor não cresce.
/// </summary>
public partial class Atendimento
{
    public const string SemEvolucaoAnterior = "Este paciente ainda não tem evolução finalizada para copiar.";

    private async Task<bool> SemEvolucaoParaCopiarAsync()
    {
        if (_a is not { } a) return false;
        var r = await Evolucoes.DoPacienteAsync(a.PacienteId);
        // Sem conseguir ler a lista, segue o caminho de sempre: o motor confere de novo e diz o que houve.
        if (!r.Resultado.Ok || r.Evolucoes is not { } lista || lista.Itens.Any(e => e.AtendimentoId != Id)) return false;
        Notificacoes.Erro(SemEvolucaoAnterior);
        return true;
    }
}
