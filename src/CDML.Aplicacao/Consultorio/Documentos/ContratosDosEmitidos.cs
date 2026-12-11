using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Consultorio;

namespace CDML.Aplicacao.Consultorio;

/// <summary>v118: o filtro da aba "Documentos emitidos" (Consultório › Documentos). O período vale pela data da clínica.</summary>
public sealed record FiltroDeEmitidos(
    DateOnly De,
    DateOnly Ate,
    TipoNaCentral? Tipo = null,
    Guid? ProfissionalId = null,
    string? Paciente = null,
    int Pagina = 1,
    int TamanhoDaPagina = 20);

/// <summary>
/// Uma linha da aba: o que a lista mostra, sem conteúdo clínico (só o título que vai no papel). <paramref name="EmitidoPor"/> vem
/// quando alguém emitiu em nome de quem assina. <paramref name="Imprime"/>: válido e, na receita de controle especial, só quem lê o
/// prontuário (a 2ª via de controlada é do médico). <paramref name="Corrige"/> (v119): a pessoa pode corrigir este documento (a regra de
/// <c>BaseDoConsultorio.PodeCorrigir</c>); a tela mostra "Corrigir" só então.
/// </summary>
public sealed record LinhaDeEmitido(
    Guid Id,
    TipoNaCentral Tipo,
    string Titulo,
    string Numero,
    Guid OrigemId,
    Guid PacienteId,
    string Paciente,
    string Profissional,
    string? EmitidoPor,
    DateTimeOffset EmitidoEm,
    SituacaoNaCentral Situacao,
    bool Imprime,
    bool Corrige = false,
    Guid? AtendimentoId = null);

/// <summary>A página da aba, se a pessoa vê todos (aparece o filtro "Profissional") e os profissionais para esse filtro.</summary>
public sealed record EmitidosNaTela(Pagina<LinhaDeEmitido> Pagina, bool VeTodos, IReadOnlyList<OpcaoDeLista> Profissionais);

/// <summary>
/// A folha A4 de um documento emitido, montada do conteúdo congelado na emissão (o que foi ao papel não muda depois) com o
/// carimbo de quem ASSINA. É a mesma folha (<c>FolhaDoDocumento</c>) do "Abrir" e do "Imprimir".
/// </summary>
public sealed record FolhaDoEmitido(
    Guid Id,
    TipoNaCentral Tipo,
    string Titulo,
    string Numero,
    string Codigo,
    string Paciente,
    string Corpo,
    string Profissional,
    Guid? AssinanteId,
    string? Registro,
    string? Especialidade,
    DateOnly Data,
    SituacaoNaCentral Situacao,
    bool Imprime,
    IReadOnlyList<CampoDaFicha>? DadosDoPaciente);

/// <summary>
/// v118: a aba "Documentos emitidos". Quem vê: o profissional, os que ele assina (ou emitiu); quem vê o consultório de todos (Master)
/// e quem vê e imprime documentos (Gerente e Recepção), todos. Só lê: ninguém emite, edita nem cancela por aqui. Abrir e imprimir vão
/// para "Quem leu o prontuário".
/// </summary>
public interface IConsultasDosEmitidos
{
    /// <summary>Mais novos primeiro, paginado no banco. Período de até 92 dias (<see cref="Dominio.Financeiro.RegraVioladaException"/>).</summary>
    Task<EmitidosNaTela> EmitidosAsync(FiltroDeEmitidos filtro, CancellationToken ct = default);

    /// <summary>A folha para o pop-out e para a impressão; nulo se não existe ou a pessoa não o vê. Registra a leitura.</summary>
    Task<FolhaDoEmitido?> FolhaAsync(Guid id, CancellationToken ct = default);

    /// <summary>Registra a impressão em "Quem leu o prontuário"; falso quando a pessoa não imprime este documento (a tela não imprime).</summary>
    Task<bool> RegistrarImpressaoAsync(Guid id, CancellationToken ct = default);
}
