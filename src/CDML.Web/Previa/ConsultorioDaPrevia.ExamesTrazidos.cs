using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// v100 (dono, 01/12/2026): os exames trazidos na prévia, sobre os anexos em memória do consultório da prévia (o mesmo AnexarAsync, com o
/// horário). As regras de quem anexa e quem abre são as do motor (ServicoDosExamesTrazidos); aqui, a mesma leitura das permissões.
/// </summary>
public sealed partial class ConsultorioDaPrevia
{
    /// <summary>Os anexos tirados na prévia, com o motivo.</summary>
    internal readonly ConcurrentDictionary<Guid, string> Apagados = new();

    public IServicoDosExamesTrazidos ExamesTrazidos(IServiceProvider sp) =>
        new ExamesNaPrevia(this, sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IConsultorioNaTela>());

    private sealed class ExamesNaPrevia(ConsultorioDaPrevia banco, IUsuarioAtual usuario, IConsultorioNaTela consultorio) : IServicoDosExamesTrazidos
    {
        private async Task<bool> AbreAsync(CancellationToken ct) =>
            usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes) || await consultorio.LeProntuarioAsync(ct);

        private IEnumerable<AnexoNaTela> Do(Guid agendamentoId) =>
            banco.Anexos.Values.Where(a => a.AgendamentoId == agendamentoId && !banco.Apagados.ContainsKey(a.Dados.Id)).Select(a => a.Dados).OrderBy(a => a.EnviadoEm);

        public async Task<ExamesDoHorario> DoAgendamentoAsync(Guid agendamentoId, CancellationToken ct = default)
        {
            var anexa = usuario.Pode(PermissoesDoConsultorio.Anexar);
            var abre = await AbreAsync(ct);
            if (!anexa && !abre) return new ExamesDoHorario(false, false, []);
            var itens = Do(agendamentoId).Select(a => abre ? a : a with { Descricao = ServicoDosExamesTrazidos.SemAbrir, NomeOriginal = ServicoDosExamesTrazidos.SemAbrir });
            return new ExamesDoHorario(anexa, abre, itens.ToList());
        }

        public async Task<IReadOnlyList<AnexoNaTela>> DoAtendimentoAsync(Guid atendimentoId, CancellationToken ct = default) =>
            await AbreAsync(ct) && banco.Atendimentos.TryGetValue(atendimentoId, out var r) ? Do(r.AgendamentoId).ToList() : [];

        public Task<Resultado> ApagarAsync(Guid anexoId, string? motivo, CancellationToken ct = default)
        {
            if (!usuario.Pode(PermissoesDoConsultorio.Anexar)) return Task.FromResult(Resultado.Falha("Você não pode tirar arquivos."));
            if (string.IsNullOrWhiteSpace(motivo)) return Task.FromResult(Resultado.Falha("Diga por que o arquivo sai (ex.: exame de outro paciente).", "motivo"));
            if (!banco.Anexos.TryGetValue(anexoId, out var a) || a.AgendamentoId is null) return Task.FromResult(Resultado.Falha("Exame não encontrado neste horário: recarregue a tela.", "arquivo"));
            banco.Apagados[anexoId] = motivo.Trim();
            return Task.FromResult(Resultado.Ok());
        }

        public async Task<ArquivoDoAnexo?> MiniaturaAsync(Guid anexoId, CancellationToken ct = default) =>
            await AbreAsync(ct) && banco.Anexos.TryGetValue(anexoId, out var a) && a.Dados.TipoDeConteudo.StartsWith("image/", StringComparison.Ordinal)
                ? new ArquivoDoAnexo(new MemoryStream(a.Bytes, false), a.Dados.NomeOriginal, a.Dados.TipoDeConteudo)
                : null;
    }
}
