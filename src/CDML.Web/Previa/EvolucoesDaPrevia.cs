using System.Security.Cryptography;
using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Evolucoes;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// As evoluções anteriores na prévia (dono, 22/11/2026): montadas dos atendimentos finalizados da prévia (o mesmo registro do
/// atendimento e do histórico) e das fichas de evolução da prévia; o recorte da impressão e a escolha da última para copiar são
/// as MESMAS regras do motor (ServicoDasEvolucoes.Recortar e .Escolher). Lê quem lê o prontuário (o histórico diz) e quem tem
/// "Ver e imprimir evoluções". O registro de leituras da prévia é fixo: aqui nada é gravado.
/// </summary>
public sealed class EvolucoesDaPrevia(ConsultorioDaPrevia banco)
{
    public IEvolucoesNaTela Servico(IServiceProvider sp) => new Na(banco, sp.GetRequiredService<IConsultorioNaTela>(), sp.GetRequiredService<IDocumentosNaTela>(),
        sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>());

    /// <summary>Na prévia o atendimento guarda o nome do profissional; o id é derivado do nome (o mesmo nome, o mesmo id).</summary>
    internal static Guid IdDoProfissional(string nome) => new(SHA256.HashData(Encoding.UTF8.GetBytes(nome))[..16]);

    private sealed class Na(ConsultorioDaPrevia banco, IConsultorioNaTela consultorio, IDocumentosNaTela documentos, IUsuarioAtual usuario, IRelogio relogio)
        : IEvolucoesNaTela
    {
        private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

        public async Task<EvolucoesNaTela> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default)
        {
            var (recusa, historico) = await AbrirAsync(pacienteId, ct);
            if (recusa is not null) return new EvolucoesNaTela(recusa, null);
            var itens = await EvolucoesAsync(pacienteId, historico!.Value.Profissional, ct);
            return new EvolucoesNaTela(ResultadoDaAcao.Feito("Evoluções lidas"),
                new EvolucoesDoPaciente(pacienteId, historico!.Value.Paciente, null, itens.OrderByDescending(e => e.Em).ToList()));
        }

        public async Task<ImpressaoNaTela> ImprimirAsync(Guid pacienteId, IReadOnlyCollection<Guid>? escolhidas, DateOnly? de, DateOnly? ate, CancellationToken ct = default)
        {
            var (recusa, historico) = await AbrirAsync(pacienteId, ct);
            if (recusa is not null) return new ImpressaoNaTela(recusa, null);
            if (de is { } d0 && ate is { } d1 && d1 < d0)
            {
                return new ImpressaoNaTela(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { ["Ate"] = "O fim do período vem depois do começo." }), null);
            }

            var (itens, recorte) = ServicoDasEvolucoes.Recortar(await EvolucoesAsync(pacienteId, historico!.Value.Profissional, ct), escolhidas, de, ate);
            if (itens.Count == 0)
            {
                return new ImpressaoNaTela(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["De"] = "Nenhuma evolução neste recorte: escolha outro período ou outras evoluções." }), null);
            }

            return new ImpressaoNaTela(ResultadoDaAcao.Feito("Evoluções prontas para imprimir"),
                new ImpressaoDeEvolucoes(pacienteId, historico!.Value.Paciente, null, itens.OrderBy(e => e.Em).ToList(), recorte, usuario.Nome ?? "Prévia", relogio.Agora));
        }

        public async Task<UltimaNaTela> CopiarUltimaAsync(Guid atendimentoId, CancellationToken ct = default)
        {
            if (!banco.Atendimentos.TryGetValue(atendimentoId, out var hoje)) return new UltimaNaTela(ResultadoDaAcao.Recusado("Atendimento não encontrado: recarregue a tela."), null);
            if (hoje.Situacao == SituacaoDoAtendimentoClinico.Finalizado)
            {
                return new UltimaNaTela(ResultadoDaAcao.Recusado("Este atendimento já foi finalizado: a correção entra como adendo."), null);
            }

            var anteriores = (await EvolucoesAsync(hoje.PacienteId, hoje.Profissional, ct)).Where(e => e.AtendimentoId != atendimentoId);
            var (ultima, doMesmo) = ServicoDasEvolucoes.Escolher(anteriores, IdDoProfissional(hoje.Profissional));
            if (ultima is null) return new UltimaNaTela(ResultadoDaAcao.Recusado("Este paciente ainda não tem evolução finalizada para copiar."), null);
            var dia = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ultima.Em, Fuso).DateTime);
            var aviso = doMesmo
                ? $"Copiada a sua evolução de {dia:dd/MM/yyyy}. Confira e ajuste antes de salvar."
                : $"Você ainda não tem evolução com este paciente: copiada a de {ultima.Profissional}, de {dia:dd/MM/yyyy}. Confira e ajuste.";
            return new UltimaNaTela(ResultadoDaAcao.Feito(aviso), new UltimaEvolucao(ultima, doMesmo, aviso));
        }

        public Task<IReadOnlyList<ModeloDaEvolucaoNaTela>> ModelosAsync(CancellationToken ct = default)
        {
            IReadOnlyList<ModeloDaEvolucaoNaTela> r = banco.Textos.Values
                .Where(t => t.Ativo && t.Tipo == TipoDeModeloDeTexto.ModeloDaEvolucao && (t.ProfissionalId == ConsultorioDaPrevia.ProfissionalDaPrevia || t.Compartilhado))
                .Select(t => new ModeloDaEvolucaoNaTela(t.Id, t.Nome, t.Texto, t.ProfissionalId == ConsultorioDaPrevia.ProfissionalDaPrevia,
                    t.ProfissionalId == ConsultorioDaPrevia.ProfissionalDaPrevia ? "Dra. Lívia Moraes" : ConsultorioDaPrevia.NomeDoColegaDaPrevia))
                .OrderByDescending(m => m.Meu).ThenBy(m => m.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
            return Task.FromResult(r);
        }

        /// <summary>Quem lê: o prontuário (o histórico da prévia diz) ou "Ver e imprimir evoluções". O histórico semeia o paciente.</summary>
        private async Task<(ResultadoDaAcao? Recusa, (string Paciente, string? Profissional)? Historico)> AbrirAsync(Guid pacienteId, CancellationToken ct)
        {
            var h = await consultorio.HistoricoAsync(pacienteId, ct);
            if (h is null) return (ResultadoDaAcao.Recusado("Paciente não encontrado: recarregue a tela."), null);
            if (!h.Prontuario && !usuario.Pode(PermissoesDoConsultorio.VerEImprimirEvolucoes)) return (ResultadoDaAcao.Recusado(ServicoDasEvolucoes.FraseSemAcesso), null);
            var nome = banco.Atendimentos.Values.FirstOrDefault(r => r.PacienteId == pacienteId)?.Paciente ?? "Paciente";
            var eu = banco.Atendimentos.Values.FirstOrDefault(r => r.PacienteId == pacienteId && r.Situacao != SituacaoDoAtendimentoClinico.Finalizado)?.Profissional ?? "Dra. Lívia Moraes";
            return (null, (nome, eu));
        }

        private async Task<List<EvolucaoAnterior>> EvolucoesAsync(Guid pacienteId, string? eu, CancellationToken ct)
        {
            var lista = new List<EvolucaoAnterior>();
            foreach (var r in banco.Atendimentos.Values.Where(r => r.PacienteId == pacienteId && !r.SemAtendimento && r.Situacao == SituacaoDoAtendimentoClinico.Finalizado))
            {
                FichaPreenchidaNaTela? ficha = null;
                try { ficha = (await documentos.ExtrasAsync(r.Id, ct))?.Fichas.FirstOrDefault(f => f.Uso == UsoDoModeloDeFicha.Evolucao); }
                catch (UnauthorizedAccessException) { /* a recepção não lê a ficha estruturada na prévia: vai só o texto */ }
                var campos = ficha?.Respostas.Where(x => !string.IsNullOrWhiteSpace(x.Valor)).Select(x => new CampoDaEvolucao(x.Rotulo, x.Valor!, x.Unidade)).ToList() ?? [];
                var em = r.FinalizadoEm ?? r.IniciadoEm ?? new DateTimeOffset(r.Data.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
                var s = r.Evolucao.Sinais;
                var sinais = s is null ? null : string.Join(" · ", new[]
                {
                    s.PressaoSistolica is { } ps && s.PressaoDiastolica is { } pd ? $"PA {ps}/{pd} mmHg" : null, s.FrequenciaCardiaca is { } fc ? $"FC {fc} bpm" : null,
                    s.Saturacao is { } sat ? $"Sat {sat}%" : null,
                }.Where(x => x is not null));
                lista.Add(new EvolucaoAnterior(r.Id, em, IdDoProfissional(r.Profissional), r.Profissional, r.Tipo, ficha?.ModeloId, ficha?.Modelo, r.Evolucao.Queixa,
                    string.IsNullOrEmpty(sinais) ? null : sinais, r.Evolucao.Texto, campos,
                    r.Adendos.Select(a => new AdendoNaCopia(a.Em, a.Autor, a.Texto)).ToList(), r.Profissional == eu, null,
                    ConsultorioDaPrevia.ConselhoDaPrevia));
            }

            return lista;
        }
    }
}
