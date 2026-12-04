using System.Collections.Concurrent;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Escrita;
using CDML.Web.Telas.Consultorio.Evolucoes;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Web.Previa;

/// <summary>
/// A escrita no consultório na prévia (dados fictícios): os atalhos de texto em memória, com o MESMO domínio (AtalhoDeTexto); a
/// busca no prontuário sobre as evoluções e o histórico da prévia, com as MESMAS regras do motor (o trecho, a página, o limite).
/// A conferência antes de assinar é regra pura (roda igual); aqui a trilha só é contada.
/// </summary>
public sealed class EscritaDaPrevia
{
    private readonly ConcurrentDictionary<Guid, AtalhoDeTexto> _atalhos = new();
    private readonly ConcurrentQueue<ConferenciaFeita> _conferencias = new();
    private readonly object _trava = new();
    private bool _semeado;

    /// <summary>As conferências registradas nesta prévia (o que iria para a trilha).</summary>
    public IReadOnlyList<ConferenciaFeita> Conferencias => [.. _conferencias];

    public IEscritaNaTela Servico(IServiceProvider sp) => new Na(this, sp.GetRequiredService<IUsuarioAtual>(), sp.GetRequiredService<IRelogio>(),
        sp.GetRequiredService<IEvolucoesNaTela>(), sp.GetRequiredService<IConsultorioNaTela>());

    private void Semear(DateTimeOffset agora)
    {
        lock (_trava)
        {
            if (_semeado) return;
            _semeado = true;
            foreach (var (atalho, texto) in new[]
            {
                (";normal", "Exame físico sem alterações: bom estado geral, corado, hidratado, eupneico, afebril."),
                (";orient", "Orientado a manter o tratamento, beber água e voltar se piorar."),
            })
            {
                var a = AtalhoDeTexto.Criar(ConsultorioDaPrevia.ProfissionalDaPrevia, atalho, texto, agora);
                _atalhos[a.Id] = a;
            }
        }
    }

    private sealed class Na(EscritaDaPrevia banco, IUsuarioAtual usuario, IRelogio relogio, IEvolucoesNaTela evolucoes, IConsultorioNaTela consultorio) : IEscritaNaTela
    {
        private static readonly Guid Eu = ConsultorioDaPrevia.ProfissionalDaPrevia;

        private bool Atende => usuario.Pode(PermissoesDoConsultorio.Atender);

        public Task<IReadOnlyList<AtalhoNaTela>> AtalhosAsync(string? busca = null, CancellationToken ct = default)
        {
            if (!Atende) return Task.FromResult<IReadOnlyList<AtalhoNaTela>>([]);
            banco.Semear(relogio.Agora);
            return Task.FromResult(ServicoDaEscrita.Filtrar(banco._atalhos.Values.Where(a => a.ProfissionalId == Eu).Select(a => new AtalhoNaTela(a.Id, a.Atalho, a.Texto)), busca));
        }

        public Task<bool> TemAtalhosAsync(CancellationToken ct = default) => Task.FromResult(Atende);

        public Task<ResultadoDaAcao> SalvarAtalhoAsync(Guid? id, string? atalho, string? texto, CancellationToken ct = default)
        {
            if (!Atende) return Task.FromResult(ResultadoDaAcao.Recusado(BaseDoConsultorio.FraseSemProfissional));
            banco.Semear(relogio.Agora);
            try
            {
                var forma = AtalhoDeTexto.Normalizar(atalho);
                if (banco._atalhos.Values.Any(x => x.ProfissionalId == Eu && x.Atalho == forma && x.Id != id))
                {
                    return Task.FromResult(Recusa("Atalho", $"Você já tem o atalho {forma}. Escolha outro nome ou edite o que existe."));
                }

                if (id is { } existente)
                {
                    if (!banco._atalhos.TryGetValue(existente, out var a)) return Task.FromResult(ResultadoDaAcao.Recusado("Atalho não encontrado: recarregue a tela."));
                    a.Alterar(atalho, texto, relogio.Agora);
                    return Task.FromResult(ResultadoDaAcao.Feito("Atalho salvo", a.Id));
                }

                if (banco._atalhos.Count >= AtalhoDeTexto.MaximoPorProfissional)
                {
                    return Task.FromResult(Recusa("Atalho", $"Você já tem {AtalhoDeTexto.MaximoPorProfissional} atalhos, que é o limite. Apague um para criar outro."));
                }

                var novo = AtalhoDeTexto.Criar(Eu, atalho, texto, relogio.Agora);
                banco._atalhos[novo.Id] = novo;
                return Task.FromResult(ResultadoDaAcao.Feito("Atalho salvo", novo.Id));
            }
            catch (RegrasVioladasException e) when (e.Erros.Count > 0)
            {
                return Task.FromResult(ResultadoDaAcao.Recusado("Nada foi gravado. Corrija os campos marcados.",
                    e.Erros.GroupBy(x => char.ToUpperInvariant(x.Campo[0]) + x.Campo[1..]).ToDictionary(g => g.Key, g => g.First().Frase)));
            }
            catch (RegraVioladaException e)
            {
                return Task.FromResult(Recusa("Atalho", e.Message));
            }
        }

        public Task<ResultadoDaAcao> ApagarAtalhoAsync(Guid id, CancellationToken ct = default) =>
            Task.FromResult(Atende && banco._atalhos.TryRemove(id, out _) ? ResultadoDaAcao.Feito("Atalho apagado") : ResultadoDaAcao.Recusado("Atalho não encontrado: recarregue a tela."));

        public Task<ResultadoDaAcao> RegistrarConferenciaAsync(ConferenciaFeita feita, CancellationToken ct = default)
        {
            banco._conferencias.Enqueue(feita);
            return Task.FromResult(ResultadoDaAcao.Feito("Conferência registrada"));
        }

        public async Task<BuscaNaTela> BuscarNoProntuarioAsync(Guid pacienteId, string? termo, int pagina = 1, CancellationToken ct = default)
        {
            // As evoluções da prévia já trazem a regra de quem lê (o prontuário ou "Ver e imprimir evoluções").
            var lidas = await evolucoes.DoPacienteAsync(pacienteId, ct);
            if (!lidas.Resultado.Ok || lidas.Evolucoes is not { } doPaciente) return new BuscaNaTela(ResultadoDaAcao.Recusado(lidas.Resultado.FraseSemCampo), null);
            if (RegrasDaBuscaNoProntuario.Termo(termo) is not { } limpo)
            {
                return new BuscaNaTela(Recusa("Termo", $"Escreva ao menos {RegrasDaBuscaNoProntuario.TermoMinimo} letras para buscar."), null);
            }

            var achados = new List<AchadoNoProntuario>();
            foreach (var e in doPaciente.Itens)
            {
                var (titulo, trecho) = ServicoDaEscrita.PrimeiroTrecho(limpo,
                    [("Evolução", e.Texto), ("Queixa", e.Queixa), .. e.Adendos.Select(a => ("Adendo à evolução", (string?)a.Texto))]);
                if (trecho is { } t) achados.Add(new AchadoNoProntuario(TipoDoAchado.Evolucao, e.AtendimentoId, e.AtendimentoId, null, null, e.Em, e.Profissional, titulo, t.Antes, t.Termo, t.Depois, e.Selo));
            }

            var historico = await consultorio.HistoricoAsync(pacienteId, ct);
            var prontuario = historico is { Prontuario: true };
            foreach (var i in prontuario ? historico!.Itens : Array.Empty<ItemDoHistorico>())
            {
                TipoNaCentral? tipo = i.Tipo switch
                {
                    TipoNoHistorico.Prescricao => TipoNaCentral.Receita,
                    TipoNoHistorico.Atestado => TipoNaCentral.Atestado,
                    TipoNoHistorico.PedidoDeExame => TipoNaCentral.PedidoDeExame,
                    TipoNoHistorico.Documento => TipoNaCentral.Laudo,
                    TipoNoHistorico.DocumentoImportado => TipoNaCentral.Laudo,
                    _ => null,
                };
                if (tipo is null) continue;
                var (_, trecho) = ServicoDaEscrita.PrimeiroTrecho(limpo, [(i.Titulo, i.Detalhe), (i.Titulo, i.Titulo)]);
                if (trecho is not { } t) continue;
                var importado = i.Tipo == TipoNoHistorico.DocumentoImportado;
                achados.Add(new AchadoNoProntuario(importado ? TipoDoAchado.DocumentoImportado : TipoDoAchado.Documento, i.Id, i.AtendimentoId, importado ? null : i.Id,
                    importado ? null : tipo, i.Em, i.Autor, i.Titulo, t.Antes, t.Termo, t.Depois));
            }

            return new BuscaNaTela(ResultadoDaAcao.Feito("Busca feita"), RegrasDaBuscaNoProntuario.Paginar(limpo, achados, achados.Count, pagina, soEvolucoes: !prontuario));
        }

        private static ResultadoDaAcao Recusa(string campo, string frase) =>
            ResultadoDaAcao.Recusado("Nada foi gravado. Corrija o campo marcado.", new Dictionary<string, string> { [campo] = frase });
    }
}
