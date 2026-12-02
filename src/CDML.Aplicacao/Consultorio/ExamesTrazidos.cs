using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio;

/// <summary>Os exames que o paciente trouxe para um horário, como a recepção os vê.</summary>
/// <param name="PodeAnexar">A pessoa anexa (e tira, com motivo) exames deste horário.</param>
/// <param name="PodeAbrir">A pessoa abre os arquivos (lê o prontuário ou vê as evoluções): sem isso, a lista só diz quantos e quem enviou.</param>
public sealed record ExamesDoHorario(bool PodeAnexar, bool PodeAbrir, IReadOnlyList<AnexoNaTela> Itens);

/// <summary>
/// v100 (dono, 01/12/2026): "anexar exames no ato do agendamento ou na Recepção do dia, e o médico conseguir ver no atendimento".
/// O anexo é o de sempre (AnexoDoPaciente, a mesma porta de arquivos e o mesmo visor), ligado ao paciente E ao horário. Anexar é a
/// permissão de anexar; abrir é a do prontuário ou a de ver as evoluções (quem vê a evolução vê o exame trazido, e só ele: Chefe,
/// 02/12). Tirar só com motivo.
/// </summary>
public interface IServicoDosExamesTrazidos
{
    /// <summary>Os exames do horário (os tirados não aparecem). Sem permissão de anexar nem de abrir, a lista vem vazia.</summary>
    Task<ExamesDoHorario> DoAgendamentoAsync(Guid agendamentoId, CancellationToken ct = default);

    /// <summary>Os exames trazidos para o horário deste atendimento; vazio para quem não abre os arquivos.</summary>
    Task<IReadOnlyList<AnexoNaTela>> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default);

    /// <summary>Tira o exame das listas (enviado por engano): só com motivo, com a trilha. O arquivo fica guardado.</summary>
    Task<Resultado> ApagarAsync(Guid anexoId, string? motivo, CancellationToken ct = default);

    /// <summary>A imagem para a miniatura (só imagem; PDF tem ícone); nula para quem não abre os arquivos.</summary>
    Task<ArquivoDoAnexo?> MiniaturaAsync(Guid anexoId, CancellationToken ct = default);
}

public sealed class ServicoDosExamesTrazidos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos arquivos)
    : BaseDoConsultorio(dados, usuario, relogio), IServicoDosExamesTrazidos
{
    /// <summary>A frase da descrição para quem anexa sem abrir: o nome do arquivo pode dizer o exame (dado clínico).</summary>
    public const string SemAbrir = "Exame anexado";

    public async Task<ExamesDoHorario> DoAgendamentoAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var anexa = Usuario.Pode(PermissoesDoConsultorio.Anexar);
        var abre = await LeExamesTrazidosAsync(ct).ConfigureAwait(false);
        if (!anexa && !abre)
        {
            return new ExamesDoHorario(false, false, []);
        }

        var lista = await Dados.ListarAsync(Dados.Ler<AnexoDoPaciente>().Where(a => a.AgendamentoId == agendamentoId && a.ApagadoEm == null)
            .OrderBy(a => a.EnviadoEm), ct).ConfigureAwait(false);
        return new ExamesDoHorario(anexa, abre, lista.Select(a => Tela(a, abre)).ToList());
    }

    public async Task<IReadOnlyList<AnexoNaTela>> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default)
    {
        if (!await LeExamesTrazidosAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var agendamentoId = await Dados.PrimeiroAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.Id == atendimentoId).Select(a => (Guid?)a.AgendamentoId), ct)
            .ConfigureAwait(false);
        if (agendamentoId is not { } ag)
        {
            return [];
        }

        var lista = await Dados.ListarAsync(Dados.Ler<AnexoDoPaciente>().Where(a => a.AgendamentoId == ag && a.ApagadoEm == null).OrderBy(a => a.EnviadoEm), ct)
            .ConfigureAwait(false);
        return lista.Select(a => Tela(a, true)).ToList();
    }

    public Task<Resultado> ApagarAsync(Guid anexoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Anexar, async () =>
        {
            // Só o exame trazido para um horário: o laudo do médico e o PDF do DICOM (sem horário) não saem por aqui.
            var a = await ObterAsync(Dados.Consultar<AnexoDoPaciente>().Where(x => x.Id == anexoId && x.AgendamentoId != null),
                "Exame não encontrado neste horário: recarregue a tela.", "arquivo", ct).ConfigureAwait(false);
            a.Apagar(motivo, Autor, Agora);
            // O motivo vai para a trilha (quem, quando e por quê); o nome do arquivo, não (pode dizer o exame).
            Auditar("consultorio.anexo-apagado", nameof(AnexoDoPaciente), a.Id, "Arquivo tirado da ficha", a.MotivoDaExclusao);
            if (a.AgendamentoId is { } ag)
            {
                Auditar("recepcao.exame-tirado", nameof(Agendamento), ag, "Exame do paciente tirado do horário", a.MotivoDaExclusao);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public async Task<ArquivoDoAnexo?> MiniaturaAsync(Guid anexoId, CancellationToken ct = default)
    {
        if (!await LeExamesTrazidosAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var a = await Dados.PrimeiroAsync(Dados.Ler<AnexoDoPaciente>().Where(x => x.Id == anexoId && x.ApagadoEm == null && x.AgendamentoId != null), ct).ConfigureAwait(false);
        if (a is null || !a.TipoDeConteudo.StartsWith("image/", StringComparison.Ordinal))
        {
            return null;
        }

        // A miniatura é o arquivo inteiro: ver a miniatura é ler o exame, e fica em "Quem leu o prontuário".
        RegistrarLeitura(a.PacienteId, OndeFoiLido.Anexo, a.Id, "Miniatura do anexo");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        var conteudo = await arquivos.AbrirAsync(a.Chave, ct).ConfigureAwait(false);
        return conteudo is null ? null : new ArquivoDoAnexo(conteudo, a.NomeOriginal, a.TipoDeConteudo);
    }

    private static AnexoNaTela Tela(AnexoDoPaciente a, bool abre) =>
        new(a.Id, a.Tipo, abre ? a.Descricao : SemAbrir, a.DataDoDocumento, abre ? a.NomeOriginal : SemAbrir, a.TipoDeConteudo, a.Tamanho, a.EnviadoPorNome,
            a.EnviadoEm, a.AtendimentoId);
}
