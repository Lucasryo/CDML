using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// A triagem da prévia: a fila vem da Recepção do dia da prévia (quem chegou e ainda não entrou, de todos os profissionais), e
/// não de uma lista fixa (B15). Os sinais passam pelas MESMAS faixas do domínio do sistema real (B16) e a triagem fica assinada
/// por quem está logado (B17). Só as triagens gravadas ficam em memória.
/// </summary>
public sealed class TriagemDaPrevia
{
    private readonly ConcurrentDictionary<Guid, TriagemNaTela> _triagens = new();

    /// <summary>A classificação gravada pela enfermagem para o horário (nulo: não foi triado). O Meu dia da prévia lê daqui.</summary>
    internal ClassificacaoDeRisco? ClassificacaoDe(Guid agendamentoId) => _triagens.TryGetValue(agendamentoId, out var t) ? t.Classificacao : null;

    public ITriagemNaTela Servico(IServiceProvider sp) =>
        new Servicos(this, sp.GetRequiredService<RecepcaoDaPrevia>().AgendaParaATriagem(sp), sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>());

    /// <summary>O registro no conselho da prévia: fictício, e dito como tal (o sistema real usa o do cadastro do profissional).</summary>
    private const string RegistroDaPrevia = "COREN fictício da prévia";

    private static TriagemNaTela NaTela(Guid ag, TriagemInformada t, string quem, DateTimeOffset em, int versao) =>
        new(Guid.NewGuid(), ag, t.Queixa!.Trim(), t.PressaoSistolica, t.PressaoDiastolica, t.FrequenciaCardiaca, t.FrequenciaRespiratoria, t.Temperatura, t.Saturacao,
            t.Peso, t.Altura, t.Glicemia, t.Dor, t.Classificacao, RegrasDaTriagem.Sugerir(t),
            t.Classificacao > RegrasDaTriagem.Sugerir(t) ? t.JustificativaAbaixoDoSugerido : null, t.Observacao, quem, RegistroDaPrevia, em, versao, true);

    private sealed class Servicos(TriagemDaPrevia banco, IAgendaNaTela agenda, IUsuarioAtual usuario, IRelogio relogio) : ITriagemNaTela
    {
        public async Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default)
        {
            var agora = relogio.Agora;
            // A fila vem da Recepção do dia da prévia (RecepcaoDaPrevia.AgendaParaATriagem), com a permissão de triar, como no real.
            if (!usuario.Pode(PermissoesDaTriagem.Triar)) throw new UnauthorizedAccessException("Você não tem permissão para esta ação. Peça ao gestor para liberar.");
            var dia = await agenda.FilaAsync(relogio.Hoje, ct);
            var linhas = dia.Itens.Where(a => a.Situacao == SituacaoDoAgendamento.Chegou && a.ChegouEm is not null)
                .Select(a =>
                {
                    banco._triagens.TryGetValue(a.AgendamentoId, out var t);
                    var espera = Math.Max(0, (int)(agora - a.ChegouEm!.Value).TotalMinutes);
                    return new LinhaDaTriagem(a.AgendamentoId, a.PacienteId, a.Paciente, null, a.Profissional, a.Inicio, a.ChegouEm.Value, espera,
                        (int)a.Prioridade, a.MotivosDaPrioridade ?? [], t?.Classificacao, t?.RegistradaEm);
                })
                .OrderBy(l => l.Classificacao is null ? 0 : 1).ThenBy(l => l.Classificacao ?? ClassificacaoDeRisco.NaoUrgente)
                .ThenByDescending(l => l.NivelDePrioridade).ThenBy(l => l.ChegouEm).ToList();
            return new FilaDaTriagem(relogio.Hoje, linhas);
        }

        public Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default) =>
            Task.FromResult(banco._triagens.TryGetValue(agendamentoId, out var t) ? t : null);

        public Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(triagem.Queixa))
            {
                return Recusa("Queixa", "Diga a queixa principal, nas palavras do paciente (por exemplo: dor de garganta há 2 dias).");
            }

            // As mesmas faixas do sistema real (B16): saturação 50–100 %, temperatura 30–45 °C, dor 0–10 e o resto.
            try
            {
                RegrasDoConsultorio.ConferirSinais(new SinaisInformados(triagem.PressaoSistolica, triagem.PressaoDiastolica, triagem.FrequenciaCardiaca,
                    triagem.Temperatura, triagem.Saturacao, triagem.Peso, triagem.Altura));
                RegrasDaTriagem.ConferirExtras(triagem.FrequenciaRespiratoria, triagem.Glicemia, triagem.Dor);
            }
            catch (CDML.Dominio.Financeiro.RegraVioladaException e)
            {
                var campo = e.Campo is { Length: > 0 } c ? char.ToUpperInvariant(c[0]) + c[1..] : "Queixa";
                return Recusa(campo, e.Message);
            }

            var sugerida = RegrasDaTriagem.Sugerir(triagem);
            if (triagem.Classificacao > sugerida && string.IsNullOrWhiteSpace(triagem.JustificativaAbaixoDoSugerido))
            {
                return Recusa("Justificativa",
                    $"Os sinais pedem pelo menos \"{RegrasDaTriagem.Rotulo(sugerida)}\". Para classificar como \"{RegrasDaTriagem.Rotulo(triagem.Classificacao)}\", diga por quê.");
            }

            var versao = banco._triagens.TryGetValue(agendamentoId, out var antes) ? antes.Versao + 1 : 1;
            var t = NaTela(agendamentoId, triagem, string.IsNullOrWhiteSpace(usuario.Nome) ? "Quem está na prévia" : usuario.Nome, relogio.Agora, versao);
            banco._triagens[agendamentoId] = t;
            return Task.FromResult(new TriagemGravada(ResultadoDaAcao.Feito($"Triagem gravada: {RegrasDaTriagem.Rotulo(t.Classificacao)}.", t.Id), t));
        }

        public ClassificacaoDeRisco Sugerir(TriagemInformada triagem) => RegrasDaTriagem.Sugerir(triagem);

        private static Task<TriagemGravada> Recusa(string campo, string frase) =>
            Task.FromResult(new TriagemGravada(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase }), null));
    }
}
