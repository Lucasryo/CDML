using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// O preço e o já pago de cada horário, num lugar só (regra em <see cref="CentralDeRelatorios"/>, Receita prevista). v123 (R3-14 e
/// R3-16): saiu da central para os Repasses lerem o MESMO valor que o RDO mostra em "A receber do período" (o atendido sem pagamento
/// no balcão e o atendimento de convênio que ainda não entrou no repasse).
/// </summary>
internal static class PrevisaoDosHorarios
{
    public static async Task<IReadOnlyList<PrevisaoDoHorario>> DaAgendaAsync(IDadosDoFinanceiro dados, DateOnly hoje, IReadOnlyList<Agendamento> agenda, CancellationToken ct)
    {
        if (agenda.Count == 0) return [];

        // O que se lê uma vez (leituras em sequência, nunca em paralelo no mesmo contexto).
        var tiposIds = agenda.Where(a => a.TipoDeAtendimentoId != null).Select(a => a.TipoDeAtendimentoId!.Value).Distinct().ToList();
        var tiposDeAtendimento = (await dados.ListarAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => tiposIds.Contains(t.Id)).Select(t => new { t.Id, t.Nome }), ct)
            .ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Nome);
        var particulares = agenda.Where(a => a.ConvenioId is null).ToList();
        var assistencias = await NomesDasAssistenciasAsync(dados, particulares.Select(a => a.TabelaDoConvenioId), ct).ConfigureAwait(false);
        string? NomeDaTabela(Agendamento a) => a.TabelaDoConvenioId is { } t ? assistencias.GetValueOrDefault(t, "Assistência") : null;
        var cobertura = (await PacoteQueCobre.DosAtendimentosAsync(dados, particulares, hoje, ct).ConfigureAwait(false)).ToDictionary(x => x.Key, x => x.Value); // sem particular, vem vazio
        // O atendimento já realizado só é sessão de pacote se a sessão foi usada nele (o pacote vendido depois não cobre o que já foi
        // atendido e pago; RDO, 26/11/2026).
        var realizados = particulares.Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.Id).ToList();
        var consumidos = realizados.Count == 0 ? [] : (await dados.ListarAsync(dados.Ler<ConsumoDePacote>()
            .Where(c => c.DevolvidoEm == null && realizados.Contains(c.AgendamentoId)).Select(c => new { c.AgendamentoId, c.PacoteId }), ct).ConfigureAwait(false))
            .GroupBy(c => c.AgendamentoId).ToDictionary(g => g.Key, g => g.First().PacoteId);
        foreach (var id in realizados.Where(id => !consumidos.ContainsKey(id))) cobertura.Remove(id);
        var pacotesIds = cobertura.Values.Select(c => c.PacoteId).Concat(consumidos.Values).Distinct().ToList();
        var precoDosPacotes = (await dados.ListarAsync(dados.Ler<PacoteDoPaciente>().Where(x => pacotesIds.Contains(x.Id)).Select(x => new { x.Id, x.Preco, x.Sessoes }), ct).ConfigureAwait(false))
            .ToDictionary(x => x.Id, x => CDML.Dominio.Financeiro.Dinheiro.Dividir(x.Preco, x.Sessoes)[0]);
        var chaves = particulares.ToDictionary(a => ServicoDoBalcao.ChaveDoAtendimento(a.Id), a => a.Id);
        var chavesLista = chaves.Keys.ToList();
        var contas = (await dados.ListarAsync(dados.Ler<Titulo>().Where(t => t.CanceladoEm == null && t.ChaveDeOrigem != null && chavesLista.Contains(t.ChaveDeOrigem))
                // Pelas parcelas do próprio título (no banco e na prévia em memória, onde a parcela não é um conjunto à parte).
                .Select(t => new { Chave = t.ChaveDeOrigem!, Valor = t.Parcelas.Sum(x => x.Valor), Pago = t.Parcelas.Sum(x => x.ValorBaixado) }), ct).ConfigureAwait(false))
            .ToDictionary(t => chaves[t.Chave], t => (t.Valor, t.Pago));
        var tipos = particulares.Select(a => a.Tipo).Distinct().ToList();
        var precosDoParticular = tipos.Count == 0 ? [] : await dados.ListarAsync(dados.Ler<PrecoDoParticular>().Where(x => tipos.Contains(x.Tipo)), ct).ConfigureAwait(false);

        var convenios = agenda.Where(a => a.ConvenioId is not null).ToList();
        var nomesDosConvenios = new Dictionary<Guid, string>();
        var guias = new Dictionary<Guid, (decimal Valor, decimal Pago)>();
        var precosDosConvenios = new List<PrecoDeProcedimento>();
        var consultaDaAgenda = new Dictionary<Guid, string?>();
        if (convenios.Count > 0)
        {
            nomesDosConvenios = (await dados.ListarAsync(
                from cv in dados.Ler<ConvenioDeFaturamento>()
                join c in dados.Ler<Contraparte>() on cv.ContraparteId equals c.Id
                select new { cv.Id, c.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
            var guiasIds = convenios.Where(a => a.GuiaId is not null).Select(a => a.GuiaId!.Value).ToList();
            guias = (await dados.ListarAsync(dados.Ler<Guia>().Where(g => guiasIds.Contains(g.Id) && g.Situacao != SituacaoDaGuia.Cancelada)
                .Select(g => new { g.Id, g.Valor, g.ValorPago }), ct).ConfigureAwait(false)).ToDictionary(g => g.Id, g => (g.Valor, g.ValorPago ?? 0m));
            var ids = convenios.Select(a => a.ConvenioId!.Value).Distinct().ToList();
            precosDosConvenios = await dados.ListarAsync(dados.Ler<PrecoDeProcedimento>().Where(x => ids.Contains(x.ConvenioId)), ct).ConfigureAwait(false);
            var profsDoConvenio = convenios.Select(a => a.ProfissionalId).Distinct().ToList();
            consultaDaAgenda = (await dados.ListarAsync(dados.Ler<AgendaDoProfissional>().Where(x => profsDoConvenio.Contains(x.Id)).Select(x => new { x.Id, x.ProcedimentoDaConsulta }), ct)
                .ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.ProcedimentoDaConsulta);
        }

        var lista = new List<PrevisaoDoHorario>(agenda.Count);
        foreach (var a in agenda)
        {
            // v95: o nome do tipo de atendimento agrupa; sem tipo (agendamento antigo), o rótulo da natureza.
            var atendimento = a.TipoDeAtendimentoId is { } tid && tiposDeAtendimento.TryGetValue(tid, out var nomeDoTipo) ? nomeDoTipo : Agendamento.Rotulo(a.Tipo);
            if (a.ConvenioId is { } convenio)
            {
                var nome = nomesDosConvenios.GetValueOrDefault(convenio, "Convênio");
                if (a.GuiaId is { } gid && guias.TryGetValue(gid, out var g))
                {
                    lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, nome, g.Valor, Math.Min(g.Pago, g.Valor)));
                    continue;
                }

                var codigo = Procedimento.LimparCodigo(a.CodigoDoProcedimento ?? (Agendamento.EhConsulta(a.Tipo) ? consultaDaAgenda.GetValueOrDefault(a.ProfissionalId) : null));
                var preco = codigo.Length == 0 ? null : precosDosConvenios.Where(x => x.ConvenioId == convenio && x.CodigoTuss == codigo && x.VigenteEm(a.Data))
                    .OrderByDescending(x => x.VigenteDe).FirstOrDefault();
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, nome, preco?.Valor, 0m));
                continue;
            }

            if ((consumidos.TryGetValue(a.Id, out var usado) ? usado : cobertura.TryGetValue(a.Id, out var c) ? c.PacoteId : (Guid?)null) is { } pacoteId
                && precoDosPacotes.TryGetValue(pacoteId, out var porSessao))
            {
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, CentralDeRelatorios.ModalidadePacote, porSessao, porSessao));
                continue;
            }

            if (contas.TryGetValue(a.Id, out var conta))
            {
                lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, CentralDeRelatorios.ModalidadeParticular, conta.Valor, Math.Min(conta.Pago, conta.Valor)) { Assistencia = NomeDaTabela(a) });
                continue;
            }

            // A mesma regra de ContaDoAgendamento.PrecoPeloCatalogoAsync (v95: tipo + tabela + exceção do profissional, sem especialidade).
            var tabela = TabelaDoParticular.PrecoPara(precosDoParticular, a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId, a.Data, null, a.TipoDeAtendimentoId, a.TabelaDoConvenioId);
            lista.Add(new PrevisaoDoHorario(a.Id, a.Data, a.ProfissionalId, atendimento, CentralDeRelatorios.ModalidadeParticular, tabela?.Valor, 0m) { Assistencia = NomeDaTabela(a) });
        }

        return lista;
    }

    /// <summary>O nome de cada convênio que é tabela de um horário particular, pelos ids pedidos.</summary>
    public static async Task<Dictionary<Guid, string>> NomesDasAssistenciasAsync(IDadosDoFinanceiro dados, IEnumerable<Guid?> tabelas, CancellationToken ct)
    {
        var ids = tabelas.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return (await dados.ListarAsync(
            from cv in dados.Ler<ConvenioDeFaturamento>().Where(c => ids.Contains(c.Id))
            join cp in dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            select new { cv.Id, cp.Nome }, ct).ConfigureAwait(false)).ToDictionary(x => x.Id, x => x.Nome);
    }
}
