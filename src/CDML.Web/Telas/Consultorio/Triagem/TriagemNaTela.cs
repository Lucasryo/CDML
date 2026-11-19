using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Contratos;

// A triagem na tela: a fila de quem chegou e ainda não entrou no consultório, e a triagem de cada paciente. As formas são as do
// motor (CDML.Aplicacao.Consultorio.Triagem); a tela só traduz (recusado = nada gravado, a frase junto do campo).

/// <summary>A triagem gravada, ou a recusa.</summary>
public sealed record TriagemGravada(ResultadoDaAcao Resultado, TriagemNaTela? Triagem);

public interface ITriagemNaTela
{
    Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default);

    Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>
    /// Campos: Queixa, Classificacao, Justificativa, PressaoSistolica, PressaoDiastolica, FrequenciaCardiaca, FrequenciaRespiratoria,
    /// Temperatura, Saturacao, Peso, Altura, Glicemia, Dor.
    /// </summary>
    Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default);

    /// <summary>A classificação que os sinais pedem (não grava nada).</summary>
    ClassificacaoDeRisco Sugerir(TriagemInformada triagem);
}

/// <summary>Os rótulos e os tons da classificação de risco, num lugar só.</summary>
public static class RotulosDaTriagem
{
    public static string Rotulo(ClassificacaoDeRisco c) => RegrasDaTriagem.Rotulo(c);

    /// <summary>O tom do selo: o texto diz a classificação; a cor reforça.</summary>
    public static string Tom(ClassificacaoDeRisco c) => c switch
    {
        ClassificacaoDeRisco.Emergencia => "erro",
        ClassificacaoDeRisco.Urgente => "atencao",
        ClassificacaoDeRisco.PoucoUrgente => "info",
        _ => "neutro",
    };

    public static readonly IReadOnlyList<ClassificacaoDeRisco> DaMaisGrave =
        [ClassificacaoDeRisco.Emergencia, ClassificacaoDeRisco.Urgente, ClassificacaoDeRisco.PoucoUrgente, ClassificacaoDeRisco.NaoUrgente];
}
