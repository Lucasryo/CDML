using CDML.Aplicacao.Financeiro;

namespace CDML.Aplicacao.Consultorio.Dicom;

public enum SituacaoDaImportacaoDicom
{
    NaFila = 1,
    Lendo = 2,
    GerandoMiniaturas = 3,
    Pronta = 4,
    Falhou = 5,
    Cancelada = 6,
}

/// <summary>O andamento da importação e, pronta, o que foi lido (Shared/CDML/rodada-v84/CONTRATOS.md, seção DICOM).</summary>
public sealed record ImportacaoDicomNaTela(Guid Id, Guid? PacienteId, SituacaoDaImportacaoDicom Situacao, int Percentual, string Etapa, string? Erro,
    int ArquivosLidos, int ArquivosIgnorados, ConferenciaDoPacienteDicom? Conferencia, IReadOnlyList<EstudoDicomNaTela> Estudos);

/// <summary>Bate: nome e nascimento do DICOM iguais aos da ficha (sem acento, em qualquer ordem; ver RegrasDoExameDicom.PacienteBate).</summary>
public sealed record ConferenciaDoPacienteDicom(bool Bate, string? NomeNoExame, DateOnly? NascimentoNoExame, string NomeNaFicha, DateOnly? NascimentoNaFicha,
    string? Aviso);

public sealed record EstudoDicomNaTela(string Id, string Descricao, string Modalidades, DateOnly? Data, IReadOnlyList<SerieDicomNaTela> Series,
    string? NumeroDoExame = null);

/// <summary><paramref name="Rotulo"/>: "Série 2 · Axial T2", o mesmo da folha (para a prévia montar as páginas com RegrasDoExameDicom.PaginasPorSerie).</summary>
public sealed record SerieDicomNaTela(string Id, int? Numero, string Descricao, string Modalidade, bool SoAmostraMarcada, IReadOnlyList<ImagemDicomNaTela> Imagens,
    string Rotulo = "");

public sealed record ImagemDicomNaTela(string Id, string Legenda, bool MarcadaPorPadrao, int Largura, int Altura);

/// <summary>A escolha de quem guarda. <paramref name="ImagensPorFolha"/>: 1, 2, 4, 6 ou 9.</summary>
public sealed record EscolhaDoExameDicom(IReadOnlyList<string> ImagensIds, int ImagensPorFolha, string? Descricao, bool ConfirmouPacienteDiferente,
    bool EnviarAoPortal);

public sealed record ExameDicomGuardado(Guid ExameId, Guid AnexoDoPdfId, int Imagens, int Paginas, bool EnviadoAoPortal);

/// <summary>
/// A sugestão do paciente da clínica para a importação sem paciente (dono, 27/11/2026): nome sem acento e nascimento do DICOM × ficha.
/// <paramref name="SugeridoId"/> só quando há um candidato só; empate ou nenhum, a pessoa escolhe (<paramref name="Candidatos"/> mostra
/// os do empate). <paramref name="Frase"/>: "Este exame é de FULANO (nasc. dd/mm/aaaa). É a paciente X da clínica?".
/// </summary>
public sealed record SugestaoDePacienteDicom(string? NomeNoExame, DateOnly? NascimentoNoExame, string? IdNoExame, Guid? SugeridoId,
    IReadOnlyList<PacienteCandidatoDicom> Candidatos, string Frase);

/// <summary>
/// Um paciente da clínica que bate com o DICOM. <paramref name="CpfMascarado"/> ("***.314.015-**") e <paramref name="UltimoAtendimento"/>
/// separam os homônimos (QA do Design, 27/11): mesmo nome e nascimento, pessoas diferentes.
/// </summary>
public sealed record PacienteCandidatoDicom(Guid PacienteId, string Nome, DateOnly? Nascimento, string? CpfMascarado = null, DateOnly? UltimoAtendimento = null);

/// <summary>Um exame importado recentemente (todos os pacientes), para a tela "Exames de imagem".</summary>
public sealed record ExameDicomRecente(Guid Id, Guid PacienteId, string Paciente, string Descricao, string Modalidade, DateOnly? DataDoExame, int Imagens,
    bool NoPortal, string GuardadoPor, DateTimeOffset GuardadoEm);

/// <param name="PodeCorrigir">v118 (A8): quem vê pode "Mover para outro paciente" e "Remover": quem guardou (com a permissão de anexar) ou quem
/// corrige o exame de outra pessoa (o Master de partida).</param>
public sealed record ExameDicomNaLista(Guid Id, string Descricao, string Modalidade, DateOnly? DataDoExame, int Imagens, int ImagensPorFolha, Guid AnexoDoPdfId,
    bool NoPortal, string GuardadoPor, DateTimeOffset GuardadoEm, bool PodeCorrigir = false);

/// <summary>
/// A folha do exame (28/11/2026, "um PDF por exame", no formato do centro de diagnóstico): uma página por série, grade densa.
/// <paramref name="ImagensPorFolha"/>: 0 = automático. <paramref name="NumeroDoExame"/>: o AccessionNumber, quando a máquina manda.
/// </summary>
public sealed record FolhaDoExameDicom(Guid ExameId, Guid PacienteId, IReadOnlyList<CampoDaFicha> DadosDoPaciente, string Descricao, string Modalidade,
    DateOnly? DataDoExame, int ImagensPorFolha, IReadOnlyList<PaginaDoExameDicom> Paginas, string? NumeroDoExame = null);

/// <summary>Uma página: a série ("Série 2 · Axial T2"), a grade (colunas × linhas) e as imagens.</summary>
public sealed record PaginaDoExameDicom(string Serie, int Colunas, int Linhas, IReadOnlyList<ImagemNaFolhaDicom> Imagens);

/// <summary><paramref name="Legenda"/>: o rótulo curto do canto ("S2 · 14").</summary>
public sealed record ImagemNaFolhaDicom(int Ordem, string Url, string Legenda, int Largura, int Altura);

/// <summary>
/// Imagens DICOM em PDF (dono, 27/11/2026, rodada v84): o zip da máquina vira miniaturas para escolher, a conferência do paciente, e
/// a folha A4 (impressão na tela) e o PDF do servidor (ficha e portal). O zip chega por HTTP (EndpointsDoDicom), não pelo circuito.
/// </summary>
public interface IServicoDeExamesDicom
{
    /// <summary>
    /// Recebe o zip (já do HTTP) e põe na fila do segundo plano. Sem paciente (Exames de imagem › Importar): ele é escolhido depois
    /// (SugerirPacienteAsync e EscolherPacienteAsync). Recusa: sem permissão, paciente inexistente, passa de 500 MB.
    /// </summary>
    Task<Resultado<Guid>> ReceberAsync(Guid? pacienteId, Guid? atendimentoId, Stream zip, string nomeDoArquivo, CancellationToken ct = default);

    Task<ImportacaoDicomNaTela?> ImportacaoAsync(Guid importacaoId, CancellationToken ct = default);

    Task<Stream?> MiniaturaAsync(Guid importacaoId, string imagemId, CancellationToken ct = default);

    Task<Resultado<ExameDicomGuardado>> GuardarAsync(Guid importacaoId, EscolhaDoExameDicom escolha, CancellationToken ct = default);

    Task<Resultado> CancelarAsync(Guid importacaoId, CancellationToken ct = default);

    /// <summary>Importação pronta sem paciente: o paciente da clínica que o DICOM sugere. Nulo: não existe, não é sua, ainda não leu.</summary>
    Task<SugestaoDePacienteDicom?> SugerirPacienteAsync(Guid importacaoId, CancellationToken ct = default);

    /// <summary>Confirma o paciente da importação (o sugerido, o escolhido na busca ou o cadastrado na hora). Depois, igual ao fluxo da ficha.</summary>
    Task<Resultado> EscolherPacienteAsync(Guid importacaoId, Guid pacienteId, CancellationToken ct = default);

    /// <summary>Os exames guardados recentemente, de todos os pacientes (quem lê o prontuário); quem só anexa vê os que ele guardou.</summary>
    Task<IReadOnlyList<ExameDicomRecente>> RecentesAsync(int quantos = 30, CancellationToken ct = default);

    Task<IReadOnlyList<ExameDicomNaLista>> ExamesAsync(Guid pacienteId, CancellationToken ct = default);

    Task<FolhaDoExameDicom?> FolhaAsync(Guid exameId, CancellationToken ct = default);

    Task<Stream?> ImagemAsync(Guid exameId, int ordem, CancellationToken ct = default);

    Task<Stream?> PdfAsync(Guid exameId, CancellationToken ct = default);

    /// <summary>
    /// v118 (A8): o exame guardado no paciente errado vai para o certo, com motivo. O PDF é refeito com o cabeçalho do paciente certo (o
    /// antigo sai da ficha do errado), o exame sai do atendimento e do portal. Quem guardou ou quem tem
    /// <see cref="PermissoesDoConsultorio.CorrigirExamesDeImagem"/>. Trilha "dicom.movido".
    /// </summary>
    Task<Resultado> MoverAsync(Guid exameId, Guid pacienteId, string? motivo, CancellationToken ct = default);

    /// <summary>v118 (A8): tira o exame da ficha e do portal, com motivo (o PDF sai junto). As mesmas pessoas de mover. Trilha "dicom.removido".</summary>
    Task<Resultado> RemoverAsync(Guid exameId, string? motivo, CancellationToken ct = default);
}
