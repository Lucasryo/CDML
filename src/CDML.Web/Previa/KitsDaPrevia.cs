using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Evolucoes;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// Os kits por diagnóstico na prévia (dados fictícios): o MESMO domínio (KitDeDiagnostico: a conferência, a busca por nome ou CID)
/// guardado em memória. Dois kits da médica da prévia e um do colega, compartilhado com a clínica.
/// </summary>
public sealed class KitsDaPrevia
{
    private readonly ConcurrentDictionary<Guid, KitDeDiagnostico> _kits = new();
    private bool _semeado;
    private readonly object _trava = new();

    public IKitsNaTela Servico(IServiceProvider sp) => new Na(this, sp.GetRequiredService<IRelogio>());

    private void Semear(DateTimeOffset agora)
    {
        lock (_trava)
        {
            if (_semeado) return;
            _semeado = true;
            foreach (var (dono, dados) in new[]
            {
                (ConsultorioDaPrevia.ProfissionalDaPrevia, new DadosDoKit("Hipertensão – controle", ["I10"],
                    "Hipertensão em acompanhamento. Em uso de: ___\nPA hoje: ___ mmHg. Adesão: ___\nConduta: manter o tratamento e a dieta com pouco sal.",
                    ["Losartana 50 mg — 1 comprimido de 12/12 h, uso contínuo"], "Medir a pressão em casa 3 vezes por semana e anotar.",
                    ["Creatinina", "Potássio", "Glicemia de jejum"], 90, false)),
                (ConsultorioDaPrevia.ProfissionalDaPrevia, new DadosDoKit("Check-up adulto", ["Z00.0"], "Check-up de rotina. Sem queixas. Exame físico: ___",
                    [], null, ["Hemograma completo", "Glicemia de jejum", "Colesterol total e frações", "TSH"], 365, false)),
                (ConsultorioDaPrevia.ColegaIdDaPrevia, new DadosDoKit("IVAS", ["J06.9"], "Coriza e dor de garganta há ___ dias. Sem febre alta. Orofaringe: ___",
                    ["Dipirona 500 mg — 1 comprimido de 6/6 h se dor ou febre, por 3 dias"], "Beber bastante água. Voltar se febre por mais de 3 dias.", [], null, true)),
            })
            {
                var k = KitDeDiagnostico.Criar(dono, dados, agora);
                _kits[k.Id] = k;
            }
        }
    }

    private sealed class Na(KitsDaPrevia banco, IRelogio relogio) : IKitsNaTela
    {
        private static readonly Guid Eu = ConsultorioDaPrevia.ProfissionalDaPrevia;

        public Task<IReadOnlyList<KitNaTela>> KitsAsync(string? busca = null, CancellationToken ct = default)
        {
            banco.Semear(relogio.Agora);
            IReadOnlyList<KitNaTela> r = banco._kits.Values.Where(k => k.Ativo && (k.ProfissionalId == Eu || k.Compartilhado) && k.Atende(busca))
                .Select(k => ServicoDosKits.Na(k, k.ProfissionalId == Eu, k.ProfissionalId == Eu ? "Dra. Lívia Moraes" : ConsultorioDaPrevia.NomeDoColegaDaPrevia))
                .OrderByDescending(k => k.Meu).ThenBy(k => k.Nome, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"), true)).ToList();
            return Task.FromResult(r);
        }

        public Task<ResultadoDaAcao> SalvarAsync(Guid? kitId, DadosDoKit dados, CancellationToken ct = default)
        {
            banco.Semear(relogio.Agora);
            try
            {
                if (kitId is { } id)
                {
                    if (!banco._kits.TryGetValue(id, out var k) || k.ProfissionalId != Eu) return Task.FromResult(ResultadoDaAcao.Recusado("Este kit é de outro profissional: só quem criou edita."));
                    k.Alterar(dados, relogio.Agora);
                    return Task.FromResult(ResultadoDaAcao.Feito("Kit salvo", k.Id));
                }

                var novo = KitDeDiagnostico.Criar(Eu, dados, relogio.Agora);
                banco._kits[novo.Id] = novo;
                return Task.FromResult(ResultadoDaAcao.Feito("Kit salvo", novo.Id));
            }
            catch (RegrasVioladasException e)
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.",
                    e.Erros.GroupBy(x => char.ToUpperInvariant(x.Campo[0]) + x.Campo[1..]).ToDictionary(g => g.Key, g => g.First().Frase)));
            }
        }

        public Task<ResultadoDaAcao> ArquivarAsync(Guid kitId, CancellationToken ct = default)
        {
            if (!banco._kits.TryGetValue(kitId, out var k) || k.ProfissionalId != Eu) return Task.FromResult(ResultadoDaAcao.Recusado("Só quem criou arquiva o kit."));
            k.Arquivar(relogio.Agora);
            return Task.FromResult(ResultadoDaAcao.Feito("Kit arquivado"));
        }

        public Task<ResultadoDaAcao> RegistrarAplicacaoAsync(Guid atendimentoId, Guid kitId, PartesDoKit partes, CancellationToken ct = default) =>
            Task.FromResult(partes == PartesDoKit.Nenhuma
                ? ResultadoDaAcao.Recusado("Marque ao menos uma parte do kit para aplicar.")
                : ResultadoDaAcao.Feito("Kit aplicado como rascunho: confira e ajuste"));
    }
}
