using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>A sala de procedimentos da prévia, em memória e com dados fictícios: três procedimentos de hoje, um já feito.</summary>
public sealed class SalaDaPrevia
{
    private sealed record Item(Guid Id, string Paciente, int Idade, string Procedimento, int Quantidade, string Profissional, int MinutosAtras, ClassificacaoDeRisco? Risco, string[] Alergias);

    private static readonly Item[] Itens =
    [
        new(Guid.Parse("5a1a0000-0000-4000-8000-000000000001"), "Rita Exemplo Campos", 72, "Medicação intramuscular", 1, "Dra. Lívia Moraes", 20, ClassificacaoDeRisco.Urgente, ["Dipirona"]),
        new(Guid.Parse("5a1a0000-0000-4000-8000-000000000002"), "Pedro Exemplo Lima", 34, "Curativo simples", 1, "Dr. Caio Prado", 35, null, []),
        new(Guid.Parse("5a1a0000-0000-4000-8000-000000000003"), "Sérgio Exemplo Dias", 51, "Nebulização", 2, "Dr. Caio Prado", 70, ClassificacaoDeRisco.PoucoUrgente, []),
    ];

    private readonly ConcurrentDictionary<Guid, (DesfechoNaSala Desfecho, string? Observacao, DateTimeOffset Em)> _registros = new();

    public SalaDaPrevia(IRelogio relogio)
    {
        ArgumentNullException.ThrowIfNull(relogio);
        _registros[Itens[2].Id] = (DesfechoNaSala.Feito, "Nebulização com soro fisiológico, 10 min", relogio.Agora.AddMinutes(-40));
    }

    public ISalaNaTela Servico(IServiceProvider sp) => new Servicos(this, sp.GetRequiredService<IRelogio>());

    private sealed class Servicos(SalaDaPrevia banco, IRelogio relogio) : ISalaNaTela
    {
        public Task<FilaDaSala> FilaAsync(CancellationToken ct = default)
        {
            var agora = relogio.Agora;
            var itens = Itens.Select(i =>
                {
                    var feito = banco._registros.TryGetValue(i.Id, out var r);
                    var marcado = agora.AddMinutes(-i.MinutosAtras);
                    return new ProcedimentoNaSala(i.Id, Guid.Empty, i.Paciente, i.Idade, i.Procedimento, i.Quantidade, i.Profissional, marcado,
                        (int)((feito ? r.Em : agora) - marcado).TotalMinutes, i.Risco, i.Alergias, feito ? r.Desfecho : null, feito ? r.Observacao : null,
                        feito ? "Enf. Carla Exemplo" : null, feito && r.Desfecho == DesfechoNaSala.Feito ? "COREN-SP 000000" : null, feito ? r.Em : null);
                })
                .OrderBy(i => i.Desfecho is null ? 0 : 1).ThenBy(i => i.Risco ?? ClassificacaoDeRisco.NaoUrgente).ThenBy(i => i.MarcadoEm).ToList();
            return Task.FromResult(new FilaDaSala(relogio.Hoje, itens, "Enf. Carla Exemplo · COREN-SP 000000"));
        }

        public Task<ResultadoDaAcao> RegistrarAsync(Guid procedimentoId, DesfechoNaSala desfecho, string? observacao, CancellationToken ct = default)
        {
            if (desfecho == DesfechoNaSala.NaoRealizado && string.IsNullOrWhiteSpace(observacao))
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.",
                    new Dictionary<string, string> { ["Observacao"] = "Diga por que não foi feito (por exemplo: o paciente recusou; faltou o material)." }));
            }

            if (!banco._registros.TryAdd(procedimentoId, (desfecho, string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(), relogio.Agora)))
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Este procedimento já foi registrado na sala."));
            }

            return Task.FromResult(ResultadoDaAcao.Feito($"Registrado: {ExecucaoNaSala.Rotulo(desfecho).ToLowerInvariant()}."));
        }
    }
}
