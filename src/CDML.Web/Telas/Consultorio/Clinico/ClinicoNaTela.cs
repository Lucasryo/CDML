using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;

namespace CDML.Web.Contratos;

// O núcleo clínico na tela: alergias e problemas, a busca de medicamento, a central de documentos e quem leu o prontuário.
// As formas são as do motor (CDML.Aplicacao.Consultorio, ContratosDoClinico); a tela só traduz o resultado (recusado = nada
// gravado, com a frase junto do campo). LGPD: quem não lê o prontuário recebe lista vazia; a conferência pelo código não leva
// dado clínico; o registro de leituras é só da gestão.

/// <summary>A 2ª via pronta para a tela, ou a recusa.</summary>
public sealed record SegundaViaNaTela(ResultadoDaAcao Resultado, SegundaVia? Via);

/// <summary>A cópia do prontuário pronta para imprimir, ou a recusa (sem permissão, sem profissional ligado).</summary>
public sealed record CopiaNaTela(ResultadoDaAcao Resultado, CopiaDoProntuario? Copia);

public interface IClinicoNaTela
{
    Task<IReadOnlyList<AlergiaOuProblemaNaTela>> ProblemasAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Campos: Descricao, Gravidade.</summary>
    Task<ResultadoDaAcao> AdicionarProblemaAsync(Guid pacienteId, AlergiaOuProblemaInformado informado, CancellationToken ct = default);

    Task<ResultadoDaAcao> ResolverProblemaAsync(Guid problemaId, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> MarcarEnganoAsync(Guid problemaId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<AlertaDeAlergia>> AlertasDeAlergiaAsync(Guid pacienteId, IReadOnlyList<string> itens, CancellationToken ct = default);

    Task<IReadOnlyList<MedicamentoNaBusca>> BuscarMedicamentosAsync(string? termo, int limite = 8, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentoNaCentral>> DocumentosAsync(Guid pacienteId, CancellationToken ct = default);

    Task<SegundaViaNaTela> SegundaViaAsync(Guid documentoId, CancellationToken ct = default);

    /// <summary>A cópia do prontuário para o paciente (LGPD, art. 18): a leitura e a trilha gravam ao gerar.</summary>
    Task<CopiaNaTela> CopiaDoProntuarioAsync(Guid pacienteId, CancellationToken ct = default);

    /// <summary>Campo: Motivo.</summary>
    Task<ResultadoDaAcao> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default);

    Task<ConferenciaDoDocumento?> ConferirAsync(string? codigo, CancellationToken ct = default);

    Task<IReadOnlyList<LeituraDoProntuarioNaTela>> LeiturasAsync(FiltroDeLeituras filtro, CancellationToken ct = default);
}

/// <summary>Os rótulos do núcleo clínico, num lugar só.</summary>
public static class RotulosDoClinico
{
    public static string Rotulo(TipoDeProblema t) => t == TipoDeProblema.Alergia ? "Alergia" : "Problema";

    public static string Rotulo(GravidadeDaAlergia g) => g switch { GravidadeDaAlergia.Leve => "leve", GravidadeDaAlergia.Moderada => "moderada", _ => "grave" };

    public static string Rotulo(SituacaoDoProblema s) => s switch
    {
        SituacaoDoProblema.Ativo => "Ativo",
        SituacaoDoProblema.Resolvido => "Resolvido",
        _ => "Registrado por engano",
    };

    public static string Rotulo(TipoNaCentral t) => t switch
    {
        TipoNaCentral.Receita => "Receita",
        TipoNaCentral.Atestado => "Atestado",
        TipoNaCentral.PedidoDeExame => "Pedido de exame",
        TipoNaCentral.DeclaracaoDeComparecimento => "Declaração de comparecimento",
        TipoNaCentral.Laudo => "Laudo",
        TipoNaCentral.Encaminhamento => "Encaminhamento",
        TipoNaCentral.TermoDeConsentimento => "Termo de consentimento",
        _ => "Receita de controle especial",
    };

    public static string Rotulo(OndeFoiLido o) => o switch
    {
        OndeFoiLido.Atendimento => "Atendimento",
        OndeFoiLido.Historico => "Histórico",
        OndeFoiLido.Documento => "Documento",
        OndeFoiLido.Anexo => "Anexo",
        OndeFoiLido.CopiaDoProntuario => "Cópia do prontuário",
        OndeFoiLido.Evolucoes => "Evoluções",
        OndeFoiLido.ImpressaoDeEvolucoes => "Impressão das evoluções",
        OndeFoiLido.EvolucaoCopiada => "Evolução copiada",
        _ => "Alergias e problemas",
    };

    /// <summary>"Dipirona · grave" para o selo e o alerta.</summary>
    public static string Curto(string descricao, GravidadeDaAlergia? g) => g is { } x ? $"{descricao} · {Rotulo(x)}" : descricao;
}
