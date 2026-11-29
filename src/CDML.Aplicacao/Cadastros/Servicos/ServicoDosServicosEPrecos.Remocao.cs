using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Cadastros.Servicos;

/// <summary>
/// v95.1 (dono, 29/11/2026: "a opção de remover e excluir preços e serviços"). Uma regra só para "já foi usado?":
/// <list type="bullet">
/// <item><b>Serviço</b> (tipo de atendimento): usado se algum agendamento, série, lista de espera, prazo de retorno, regra de retenção,
/// pedido de exame (da clínica ou em parceria), resultado de exame, regra de repasse ou pacote o cita, ou se um preço dele já foi cobrado.
/// Nunca usado: "Excluir" apaga o tipo e os preços dele. Usado: "Remover" desativa (sai das listas e do Agendar; o histórico fica).</item>
/// <item><b>Pacote</b>: usado se algum paciente o comprou.</item>
/// <item><b>Preço</b>: cobrado se um atendimento ou orçamento o cita, ou se há agendamento do mesmo serviço e tabela dentro da vigência
/// dele (o preço que valeu naquele dia). Nunca cobrado: excluído. Cobrado: para de valer ontem, como no "tirar o preço" da célula.</item>
/// </list>
/// A permissão é a de sempre: cadastro do serviço (<c>DoCadastro</c>) para o tipo, a do preço (<c>DoPreco</c>) para preço e pacote.
/// </summary>
public sealed partial class ServicoDosServicosEPrecos
{
    /// <summary>Os tipos de atendimento (dos ids pedidos) que alguma coisa cita. Leituras em sequência, nunca em paralelo.</summary>
    private async Task<HashSet<Guid>> TiposCitadosAsync(List<Guid> ids, CancellationToken ct)
    {
        var usados = new HashSet<Guid>();
        if (ids.Count == 0) return usados;
        async Task Somar(IQueryable<Guid> q) => usados.UnionWith(await Dados.ListarAsync(q.Distinct(), ct).ConfigureAwait(false));

        await Somar(Dados.Ler<Agendamento>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<SerieDeAgendamentos>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<PedidoDeEspera>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<RegraDeRetencao>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<PrazoDeRetorno>().Where(a => ids.Contains(a.TipoDeAtendimentoId)).Select(a => a.TipoDeAtendimentoId)).ConfigureAwait(false);
        await Somar(Dados.Ler<PedidoDeExameEmParceria>().Where(a => ids.Contains(a.TipoDeAtendimentoId)).Select(a => a.TipoDeAtendimentoId)).ConfigureAwait(false);
        await Somar(Dados.Ler<PedidoDeExame>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<ResultadoDeExame>().Where(a => ids.Contains(a.TipoDeExameId)).Select(a => a.TipoDeExameId)).ConfigureAwait(false);
        await Somar(Dados.Ler<RegraDeRepasse>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        await Somar(Dados.Ler<PacoteDoCatalogo>().Where(a => a.TipoDeAtendimentoId != null && ids.Contains(a.TipoDeAtendimentoId.Value)).Select(a => a.TipoDeAtendimentoId!.Value)).ConfigureAwait(false);
        // O preço do tipo citado por um atendimento ou orçamento (o preço já cobrado).
        await Somar(from p in Dados.Ler<PrecoDoParticular>()
                    join x in Dados.Ler<ProcedimentoNoAtendimento>() on p.Id equals x.PrecoDoParticularId
                    where p.TipoDeAtendimentoId != null && ids.Contains(p.TipoDeAtendimentoId.Value)
                    select p.TipoDeAtendimentoId!.Value).ConfigureAwait(false);
        await Somar(from p in Dados.Ler<PrecoDoParticular>()
                    join x in Dados.Ler<ItemDoOrcamento>() on p.Id equals x.PrecoId
                    where p.TipoDeAtendimentoId != null && ids.Contains(p.TipoDeAtendimentoId.Value)
                    select p.TipoDeAtendimentoId!.Value).ConfigureAwait(false);
        return usados;
    }

    private async Task<HashSet<Guid>> PacotesVendidosAsync(List<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : (await Dados.ListarAsync(Dados.Ler<PacoteDoPaciente>().Where(p => ids.Contains(p.CatalogoId)).Select(p => p.CatalogoId).Distinct(), ct).ConfigureAwait(false)).ToHashSet();

    private async Task<List<ServicoNaLista>> MarcarUsoAsync(List<ServicoNaLista> linhas, CancellationToken ct)
    {
        var tipos = await TiposCitadosAsync(linhas.Where(l => NaturezaDe(l.Chave.Tipo) is not null).Select(l => l.Chave.Id).ToList(), ct).ConfigureAwait(false);
        var pacotes = await PacotesVendidosAsync(linhas.Where(l => l.Chave.Tipo == TipoDeServico.Pacote).Select(l => l.Chave.Id).ToList(), ct).ConfigureAwait(false);
        return linhas.Select(l => l with
        {
            Usado = l.Chave.Tipo switch
            {
                TipoDeServico.Geral => true, // a linha geral não se apaga: só o preço sai
                TipoDeServico.Pacote => pacotes.Contains(l.Chave.Id),
                _ => tipos.Contains(l.Chave.Id),
            },
        }).ToList();
    }

    public async Task<UsoDoServico?> UsoAsync(ChaveDoServico chave, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        ExigirLeituraDaTela();
        switch (chave.Tipo)
        {
            case TipoDeServico.Geral:
                return new UsoDoServico(0, 1);
            case TipoDeServico.Pacote:
                if (!await Dados.ExisteAsync(Dados.Ler<PacoteDoCatalogo>().Where(p => p.Id == chave.Id), ct).ConfigureAwait(false)) return null;
                return new UsoDoServico(0, await Dados.ContarAsync(Dados.Ler<PacoteDoPaciente>().Where(p => p.CatalogoId == chave.Id), ct).ConfigureAwait(false));
            default:
                if (!await Dados.ExisteAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == chave.Id), ct).ConfigureAwait(false)) return null;
                var agendamentos = await Dados.ContarAsync(Dados.Ler<Agendamento>().Where(a => a.TipoDeAtendimentoId == chave.Id), ct).ConfigureAwait(false);
                var citado = (await TiposCitadosAsync([chave.Id], ct).ConfigureAwait(false)).Count;
                return new UsoDoServico(agendamentos, agendamentos > 0 ? 0 : citado);
        }
    }

    public async Task<Resultado> ExcluirAsync(ChaveDoServico chave, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(chave);
        switch (chave.Tipo)
        {
            case TipoDeServico.Geral:
                return Resultado.Falha("Esta linha não se exclui: para a recepção deixar de usar este preço, remova o preço.", "nome", MotivoDaFalha.Regra);
            case TipoDeServico.Pacote:
                return await ExecutarAsync(DoPreco, async () =>
                {
                    var p = await Dados.PrimeiroAsync(Dados.Consultar<PacoteDoCatalogo>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                        ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
                    if (await Dados.ExisteAsync(Dados.Ler<PacoteDoPaciente>().Where(x => x.CatalogoId == p.Id), ct).ConfigureAwait(false))
                        throw new RegraVioladaException($"{p.Nome} já foi vendido: não se exclui. Use Remover (sai do catálogo; quem comprou continua usando).", "nome");
                    Dados.Remover(p);
                    Auditar("pacote.catalogo.excluido", nameof(PacoteDoCatalogo), p.Id, $"Pacote {p.Nome} ({p.Sessoes} sessões por {Moeda(p.Preco)}) excluído: nunca vendido");
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
            default:
                return await ExecutarAsync(DoCadastro, async () =>
                {
                    var t = await Dados.PrimeiroAsync(Dados.Consultar<TipoDeAtendimentoDaAgenda>().Where(x => x.Id == chave.Id), ct).ConfigureAwait(false)
                        ?? throw new NaoEncontradoException("Serviço não encontrado: recarregue a tela.");
                    var uso = await UsoAsync(chave, ct).ConfigureAwait(false);
                    if (uso is { Usado: true })
                    {
                        throw new RegraVioladaException(uso.Agendamentos > 0
                            ? $"{t.Nome} tem {uso.Agendamentos} agendamento(s): não se exclui. Use Remover (sai do Agendar; o histórico fica)."
                            : $"{t.Nome} já foi usado: não se exclui. Use Remover (sai do Agendar; o histórico fica).", "nome");
                    }

                    var precos = await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.TipoDeAtendimentoId == t.Id), ct).ConfigureAwait(false);
                    foreach (var p in precos) Dados.Remover(p);
                    Dados.Remover(t);
                    var comPrecos = precos.Count == 0 ? string.Empty : " (com " + precos.Count + " preço(s): " + string.Join(", ", precos.Select(p => Moeda(p.Valor))) + ")";
                    Auditar("agenda.tipo-excluido", nameof(TipoDeAtendimentoDaAgenda), t.Id, $"Serviço {t.Nome} excluído, nunca usado{comPrecos}");
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                }, ct).ConfigureAwait(false);
        }
    }

    public Task<Resultado<bool>> RemoverPrecoAsync(Guid precoId, CancellationToken ct = default) =>
        ExecutarAsync(DoPreco, async () =>
        {
            var p = await Dados.PrimeiroAsync(Dados.Consultar<PrecoDoParticular>().Where(x => x.Id == precoId), ct).ConfigureAwait(false)
                ?? throw new NaoEncontradoException("Preço não encontrado: recarregue a tela.");
            var tabela = p.ConvenioId is null ? "do particular" : "do convênio";
            var hoje = Hoje;
            // O que já parou de valer está no histórico: não se remove de novo (nem se apaga o histórico).
            if (p.VigenteAte is { } ate && ate < hoje) throw new RegraVioladaException("Este preço já não vale: está no histórico.", "preco");
            if (!await PrecoCobradoAsync(p, ct).ConfigureAwait(false))
            {
                Dados.Remover(p);
                Auditar("particular.preco-excluido", nameof(PrecoDoParticular), p.Id,
                    $"Preço {tabela} {p.Descricao} ({Moeda(p.Valor)}, desde {p.VigenteDe:dd/MM/yyyy}) excluído: nunca cobrado");
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                return true;
            }

            // Já cobrado: a mesma regra do "tirar o preço" da célula (DefinirPrecoAsync com valor nulo): vale até ontem.
            if (p.VigenteDe >= hoje) p.CorrigirNoMesmoDia(Autor, Agora);
            else p.Encerrar(hoje.AddDays(-1), Autor, Agora);
            Auditar("particular.preco-encerrado", nameof(PrecoDoParticular), p.Id,
                $"Preço {tabela} {p.Descricao} ({Moeda(p.Valor)}) removido: já foi cobrado, vale até {hoje.AddDays(-1):dd/MM/yyyy} e fica no histórico");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return false;
        }, ct);

    /// <summary>O preço já cobrado: citado por um atendimento ou orçamento, ou com agendamento do mesmo serviço e tabela na vigência dele.</summary>
    private async Task<bool> PrecoCobradoAsync(PrecoDoParticular p, CancellationToken ct)
    {
        if (await Dados.ExisteAsync(Dados.Ler<ProcedimentoNoAtendimento>().Where(x => x.PrecoDoParticularId == p.Id), ct).ConfigureAwait(false)) return true;
        if (await Dados.ExisteAsync(Dados.Ler<ItemDoOrcamento>().Where(x => x.PrecoId == p.Id), ct).ConfigureAwait(false)) return true;
        var (de, ate, tipo, tipoId, convenio, profissional) = (p.VigenteDe, p.VigenteAte, p.Tipo, p.TipoDeAtendimentoId, p.ConvenioId, p.ProfissionalId);
        var q = Dados.Ler<Agendamento>().Where(a => a.Data >= de && (ate == null || a.Data <= ate));
        q = tipoId is { } t ? q.Where(a => a.TipoDeAtendimentoId == t) : q.Where(a => a.Tipo == tipo && a.TipoDeAtendimentoId == null);
        if (convenio is { } cv) q = q.Where(a => a.ConvenioId == cv || a.TabelaDoConvenioId == cv);
        if (profissional is { } pr) q = q.Where(a => a.ProfissionalId == pr);
        return await Dados.ExisteAsync(q, ct).ConfigureAwait(false);
    }
}
