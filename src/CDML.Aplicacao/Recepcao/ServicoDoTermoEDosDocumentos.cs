using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O termo LGPD e os documentos administrativos do paciente (recepção v8, parte B). Só a recepção e a gerência: é cadastro,
/// não prontuário; o consultório não lê nada daqui.
/// </summary>
public static class PermissoesDoTermoEDosDocumentos
{
    private const PerfilDePartida Balcao = PerfilDePartida.Recepcao | PerfilDePartida.Gerente;

    /// <summary>Registrar o aceite do termo de dados, revogar e imprimir o termo.</summary>
    [Permissao("Pacientes", "termo de dados (LGPD)", PerfisDePartida = Balcao,
        Descricao = "Ver se o paciente aceitou o termo de tratamento de dados, registrar o aceite (com data e quem registrou), revogar e imprimir o termo para assinar.")]
    public const string TermoDeDados = "Recepcao.TermoDeDados";

    /// <summary>Anexar, ver e retirar da ficha os documentos administrativos do paciente.</summary>
    [Permissao("Pacientes", "documentos digitalizados", PerfisDePartida = Balcao,
        Descricao = "Anexar à ficha o documento que o paciente trouxe (identidade, pedido médico de fora, carteirinha), abrir e retirar da ficha. Não é prontuário.")]
    public const string DocumentosDoPaciente = "Recepcao.DocumentosDoPaciente";
}

/// <summary>O termo na ficha: o vigente (nulo: sem termo) e o último revogado, para dizer "revogado em…".</summary>
public sealed record TermoNaFicha(Guid? Id, DateTimeOffset? AceitoEm, string? AceitoPor, DateTimeOffset? RevogadoEm, string? RevogadoPor, string VersaoDoTexto)
{
    public bool Aceito => Id is not null && RevogadoEm is null;
}

public sealed record DocumentoAdministrativoNaFicha(Guid Id, TipoDeDocumentoAdministrativo Tipo, string Rotulo, string? Descricao, string NomeOriginal, string TipoDeConteudo,
    long Tamanho, DateTimeOffset EnviadoEm, string EnviadoPor);

/// <summary>O bloco da ficha: o termo e os documentos na ficha (mais recente primeiro).</summary>
public sealed record TermoEDocumentosNaFicha(Guid PacienteId, TermoNaFicha Termo, IReadOnlyList<DocumentoAdministrativoNaFicha> Documentos, bool PodeTermo, bool PodeDocumentos);

/// <summary>A folha do termo para imprimir: o nome civil e o CPF do paciente, a versão do texto e o aceite registrado (se houver).</summary>
public sealed record TermoParaImprimir(Guid PacienteId, string Nome, string? Cpf, string VersaoDoTexto, DateTimeOffset? AceitoEm, string? AceitoPor);

/// <summary>Um arquivo para abrir na tela (baixar ou ver).</summary>
public sealed record ArquivoParaAbrir(string Nome, string TipoDeConteudo, byte[] Conteudo);

public interface IServicoDoTermoEDosDocumentos
{
    Task<TermoEDocumentosNaFicha> LerAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado> RegistrarAceiteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado> RevogarAceiteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<TermoParaImprimir>> TermoParaImprimirAsync(Guid pacienteId, CancellationToken ct = default);

    Task<Resultado<Guid>> AnexarAsync(Guid pacienteId, TipoDeDocumentoAdministrativo tipo, string? descricao, Stream conteudo, string nomeOriginal, long tamanho,
        CancellationToken ct = default);

    Task<Resultado<ArquivoParaAbrir>> AbrirAsync(Guid documentoId, CancellationToken ct = default);

    Task<Resultado> RetirarDaFichaAsync(Guid documentoId, CancellationToken ct = default);
}

/// <summary>
/// O termo e os documentos: cada ato grava com a trilha no mesmo salvamento (quem assina é quem fez login). A trilha diz o
/// tipo do documento, nunca o conteúdo; o arquivo vai para a porta de arquivos (que nunca apaga).
/// </summary>
public sealed class ServicoDoTermoEDosDocumentos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos arquivos)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoTermoEDosDocumentos
{
    private const string NaoAchado = "Paciente não encontrado: recarregue a lista.";

    public async Task<TermoEDocumentosNaFicha> LerAsync(Guid pacienteId, CancellationToken ct = default)
    {
        var podeTermo = Usuario.Pode(PermissoesDoTermoEDosDocumentos.TermoDeDados);
        var podeDocumentos = Usuario.Pode(PermissoesDoTermoEDosDocumentos.DocumentosDoPaciente);
        if (!podeTermo && !podeDocumentos) ExigirLeitura(PermissoesDoTermoEDosDocumentos.TermoDeDados);
        var termo = podeTermo ? await TermoAsync(pacienteId, ct).ConfigureAwait(false) : SemTermo;
        IReadOnlyList<DocumentoAdministrativoNaFicha> documentos = [];
        if (podeDocumentos)
        {
            documentos = (await Dados.ListarAsync(Dados.Ler<DocumentoAdministrativoDoPaciente>().Where(d => d.PacienteId == pacienteId && d.RetiradoEm == null), ct).ConfigureAwait(false))
                .OrderByDescending(d => d.EnviadoEm)
                .Select(d => new DocumentoAdministrativoNaFicha(d.Id, d.Tipo, DocumentoAdministrativoDoPaciente.Rotulo(d.Tipo), d.Descricao, d.NomeOriginal, d.TipoDeConteudo, d.Tamanho,
                    d.EnviadoEm, d.EnviadoPorNome))
                .ToList();
        }

        return new TermoEDocumentosNaFicha(pacienteId, termo, documentos, podeTermo, podeDocumentos);
    }

    private static readonly TermoNaFicha SemTermo = new(null, null, null, null, null, TermoDeDadosDoPaciente.VersaoAtualDoTexto);

    private async Task<TermoNaFicha> TermoAsync(Guid pacienteId, CancellationToken ct)
    {
        var termos = await Dados.ListarAsync(Dados.Ler<TermoDeDadosDoPaciente>().Where(t => t.PacienteId == pacienteId), ct).ConfigureAwait(false);
        var t = termos.Where(x => x.Vigente).OrderByDescending(x => x.AceitoEm).FirstOrDefault() ?? termos.OrderByDescending(x => x.RevogadoEm).FirstOrDefault();
        return t is null ? SemTermo : new TermoNaFicha(t.Id, t.AceitoEm, t.AceitoPorNome, t.RevogadoEm, t.RevogadoPorNome, t.VersaoDoTexto);
    }

    public Task<Resultado> RegistrarAceiteAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var vigente = await Dados.PrimeiroAsync(Dados.Ler<TermoDeDadosDoPaciente>().Where(t => t.PacienteId == pacienteId && t.RevogadoEm == null), ct).ConfigureAwait(false);
            if (vigente is not null) throw new RegraVioladaException("O termo deste paciente já está aceito. Recarregue a ficha.", "termo");
            var t = TermoDeDadosDoPaciente.Aceitar(pacienteId, Autor, Agora);
            Dados.Adicionar(t);
            Auditar("recepcao.termo-de-dados", nameof(TermoDeDadosDoPaciente), t.Id, $"Aceite do termo de dados registrado (texto {t.VersaoDoTexto})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RevogarAceiteAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            var t = await ObterAsync(Dados.Consultar<TermoDeDadosDoPaciente>().Where(x => x.PacienteId == pacienteId && x.RevogadoEm == null),
                "Este paciente não tem termo aceito. Recarregue a ficha.", "termo", ct).ConfigureAwait(false);
            t.Revogar(Autor, Agora);
            Auditar("recepcao.termo-de-dados", nameof(TermoDeDadosDoPaciente), t.Id, "Aceite do termo de dados revogado");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<TermoParaImprimir>> TermoParaImprimirAsync(Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            var p = await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            var termo = await TermoAsync(pacienteId, ct).ConfigureAwait(false);
            return new TermoParaImprimir(p.Id, p.Nome, p.DocumentoFormatado, TermoDeDadosDoPaciente.VersaoAtualDoTexto,
                termo.Aceito ? termo.AceitoEm : null, termo.Aceito ? termo.AceitoPor : null);
        }, ct);

    public Task<Resultado<Guid>> AnexarAsync(Guid pacienteId, TipoDeDocumentoAdministrativo tipo, string? descricao, Stream conteudo, string nomeOriginal, long tamanho,
        CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.DocumentosDoPaciente, async () =>
        {
            ArgumentNullException.ThrowIfNull(conteudo);
            await PacienteAsync(pacienteId, ct).ConfigureAwait(false);
            if (DocumentoAdministrativoDoPaciente.Recusa(nomeOriginal, tamanho) is { } recusa) throw new RegraVioladaException(recusa, "arquivo");
            var tipoDeConteudo = DocumentoAdministrativoDoPaciente.TiposAceitos[Path.GetExtension(nomeOriginal)];
            var guardado = await arquivos.GuardarAsync(conteudo, nomeOriginal, tipoDeConteudo, ct).ConfigureAwait(false);
            var d = DocumentoAdministrativoDoPaciente.Anexar(pacienteId, tipo, descricao, guardado.Chave, nomeOriginal, tipoDeConteudo, guardado.Tamanho, guardado.Sha256, Autor, Agora);
            Dados.Adicionar(d);
            Auditar("recepcao.documento-do-paciente", nameof(DocumentoAdministrativoDoPaciente), d.Id, $"{DocumentoAdministrativoDoPaciente.Rotulo(d.Tipo)} anexado à ficha");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return d.Id;
        }, ct);

    public Task<Resultado<ArquivoParaAbrir>> AbrirAsync(Guid documentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.DocumentosDoPaciente, async () =>
        {
            var d = await ObterAsync(Dados.Ler<DocumentoAdministrativoDoPaciente>().Where(x => x.Id == documentoId && x.RetiradoEm == null),
                "Documento não encontrado: recarregue a ficha.", "documento", ct).ConfigureAwait(false);
            await using var s = await arquivos.AbrirAsync(d.ChaveDoArquivo, ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("O arquivo deste documento não foi achado no servidor. Anexe de novo.", "documento");
            using var memoria = new MemoryStream();
            await s.CopyToAsync(memoria, ct).ConfigureAwait(false);
            // Abrir o documento de um paciente fica na trilha (quem viu e quando), como pede a LGPD para dado pessoal.
            Auditar("recepcao.documento-do-paciente", nameof(DocumentoAdministrativoDoPaciente), d.Id, $"{DocumentoAdministrativoDoPaciente.Rotulo(d.Tipo)} aberto");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ArquivoParaAbrir(d.NomeOriginal, d.TipoDeConteudo, memoria.ToArray());
        }, ct);

    public Task<Resultado> RetirarDaFichaAsync(Guid documentoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoTermoEDosDocumentos.DocumentosDoPaciente, async () =>
        {
            var d = await ObterAsync(Dados.Consultar<DocumentoAdministrativoDoPaciente>().Where(x => x.Id == documentoId),
                "Documento não encontrado: recarregue a ficha.", "documento", ct).ConfigureAwait(false);
            d.RetirarDaFicha(Autor, Agora);
            Auditar("recepcao.documento-do-paciente", nameof(DocumentoAdministrativoDoPaciente), d.Id, $"{DocumentoAdministrativoDoPaciente.Rotulo(d.Tipo)} retirado da ficha");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private Task<Contraparte> PacienteAsync(Guid pacienteId, CancellationToken ct) =>
        ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), NaoAchado, "paciente", ct);
}
