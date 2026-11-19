using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// A triagem da prévia, em memória e com dados fictícios: quatro pacientes que chegaram hoje, um já triado. A regra da
/// classificação mínima é a do domínio (RegrasDaTriagem), a mesma do sistema real.
/// </summary>
public sealed class TriagemDaPrevia
{
    private sealed record Chegada(Guid AgendamentoId, string Paciente, int Idade, string Profissional, TimeOnly Horario, int MinutosDesdeAChegada, int Nivel, string[] Motivos);

    private static readonly Chegada[] Chegadas =
    [
        new(Guid.Parse("7a1f0000-0000-4000-8000-000000000001"), "Rita Exemplo Campos", 72, "Dra. Lívia Moraes", new TimeOnly(9, 0), 25, 1, ["60+"]),
        new(Guid.Parse("7a1f0000-0000-4000-8000-000000000002"), "Pedro Exemplo Lima", 34, "Dr. Caio Prado", new TimeOnly(9, 30), 12, 0, []),
        new(Guid.Parse("7a1f0000-0000-4000-8000-000000000003"), "Ana Exemplo Rocha", 8, "Dra. Lívia Moraes", new TimeOnly(10, 0), 6, 0, []),
        new(Guid.Parse("7a1f0000-0000-4000-8000-000000000004"), "Sérgio Exemplo Dias", 51, "Dr. Caio Prado", new TimeOnly(10, 30), 40, 0, []),
    ];

    private readonly ConcurrentDictionary<Guid, TriagemNaTela> _triagens = new();

    public TriagemDaPrevia(IRelogio relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        var t = new TriagemInformada("Dor lombar há 3 dias, sem febre", ClassificacaoDeRisco.PoucoUrgente, 130, 85, 82, 16, 36.6m, 98, 78.0m, 172, null, 6);
        _triagens[Chegadas[3].AgendamentoId] = NaTela(Chegadas[3].AgendamentoId, t, relogio.Agora.AddMinutes(-30), 1);
    }

    public ITriagemNaTela Servico(IServiceProvider sp) => new Servicos(this, sp.GetRequiredService<IRelogio>());

    private static TriagemNaTela NaTela(Guid ag, TriagemInformada t, DateTimeOffset em, int versao) =>
        new(Guid.NewGuid(), ag, t.Queixa!.Trim(), t.PressaoSistolica, t.PressaoDiastolica, t.FrequenciaCardiaca, t.FrequenciaRespiratoria, t.Temperatura, t.Saturacao,
            t.Peso, t.Altura, t.Glicemia, t.Dor, t.Classificacao, RegrasDaTriagem.Sugerir(t),
            t.Classificacao > RegrasDaTriagem.Sugerir(t) ? t.JustificativaAbaixoDoSugerido : null, t.Observacao, "Enf. Carla Exemplo", "COREN-SP 000000", em, versao, true);

    private sealed class Servicos(TriagemDaPrevia banco, IRelogio relogio) : ITriagemNaTela
    {
        public Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default)
        {
            var agora = relogio.Agora;
            var linhas = Chegadas.Select(c =>
                {
                    banco._triagens.TryGetValue(c.AgendamentoId, out var t);
                    // Dados fictícios: a primeira paciente já foi pesada antes e tem alergia a dipirona.
                    var primeira = c.AgendamentoId == Chegadas[0].AgendamentoId;
                    return new LinhaDaTriagem(c.AgendamentoId, Guid.Empty, c.Paciente, c.Idade, c.Profissional, c.Horario, agora.AddMinutes(-c.MinutosDesdeAChegada),
                        c.MinutosDesdeAChegada, c.Nivel, c.Motivos, t?.Classificacao, t?.RegistradaEm,
                        primeira ? 61.5m : null, primeira ? 158 : null, primeira ? agora.AddDays(-40) : null, primeira ? ["Dipirona"] : []);
                })
                .OrderBy(l => l.Classificacao is null ? 0 : 1).ThenBy(l => l.Classificacao ?? ClassificacaoDeRisco.NaoUrgente)
                .ThenByDescending(l => l.NivelDePrioridade).ThenBy(l => l.ChegouEm).ToList();
            return Task.FromResult(new FilaDaTriagem(relogio.Hoje, linhas));
        }

        public Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default) =>
            Task.FromResult(banco._triagens.TryGetValue(agendamentoId, out var t) ? t : null);

        public Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(triagem.Queixa))
            {
                return Recusa("Queixa", "Diga a queixa principal, nas palavras do paciente (por exemplo: dor de garganta há 2 dias).");
            }

            var sugerida = RegrasDaTriagem.Sugerir(triagem);
            if (triagem.Classificacao > sugerida && string.IsNullOrWhiteSpace(triagem.JustificativaAbaixoDoSugerido))
            {
                return Recusa("Justificativa",
                    $"Os sinais pedem pelo menos \"{RegrasDaTriagem.Rotulo(sugerida)}\". Para classificar como \"{RegrasDaTriagem.Rotulo(triagem.Classificacao)}\", diga por quê.");
            }

            var versao = banco._triagens.TryGetValue(agendamentoId, out var antes) ? antes.Versao + 1 : 1;
            var t = NaTela(agendamentoId, triagem, relogio.Agora, versao);
            banco._triagens[agendamentoId] = t;
            return Task.FromResult(new TriagemGravada(ResultadoDaAcao.Feito($"Triagem gravada: {RegrasDaTriagem.Rotulo(t.Classificacao)}.", t.Id), t));
        }

        public ClassificacaoDeRisco Sugerir(TriagemInformada triagem) => RegrasDaTriagem.Sugerir(triagem);

        private static Task<TriagemGravada> Recusa(string campo, string frase) =>
            Task.FromResult(new TriagemGravada(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase }), null));
    }
}
