using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// v121 (dono, 17/12/2026): os valores do repasse numa tabela, no molde de Serviços e preços. A montagem (alcance, regra própria e
/// a que vale no lugar) é de <see cref="MontagemDaTabelaDoRepasse"/>; aqui se lê o que ela precisa e se grava a célula: a regra
/// própria que valia é encerrada ontem e a nova vale de hoje, no MESMO salvamento, com a trilha. Dia já fechado não muda.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    public async Task<TabelaDoRepasse> LerTabelaAsync(Guid? profissionalId, CancellationToken ct = default)
    {
        ExigirVer();
        var hoje = Hoje;
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Ativo).OrderBy(p => p.Nome)
            .Select(p => new OpcaoDeLista(p.Id, p.Nome, null)), ct).ConfigureAwait(false);
        var id = profissionais.Any(p => p.Id == profissionalId) ? profissionalId : profissionais.FirstOrDefault()?.Id;
        var colunas = await ColunasDaTabelaAsync(ct).ConfigureAwait(false);
        var tipos = await TiposDaTabelaAsync(ct).ConfigureAwait(false);
        var pacotes = await Dados.ListarAsync(Dados.Ler<PacoteDoCatalogo>().Where(p => p.EncerradoEm == null)
            .Select(p => new MontagemDaTabelaDoRepasse.PacoteNaTabela(p.Id, p.Nome, p.Tipo, p.CodigoDoProcedimento, p.TipoDeAtendimentoId)), ct).ConfigureAwait(false);
        var regras = id is { } doProfissional
            ? await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == doProfissional), ct).ConfigureAwait(false)
            : [];
        var linhas = id is { } p2 ? MontagemDaTabelaDoRepasse.Montar(p2, regras, colunas, tipos, pacotes, hoje) : [];
        return new TabelaDoRepasse(profissionais, id, colunas, linhas, hoje, Usuario.Pode(PermissoesDoFinanceiro.ConfigurarRepasses));
    }

    public Task<Resultado> DefinirValorAsync(PedidoDeValorDoRepasse pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.ConfigurarRepasses, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            var hoje = MontagemDaTabelaDoRepasse.ValeDesde(pedido.ValeDesde, Hoje);
            var profissional = await ObterAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == pedido.ProfissionalId), "Escolha o profissional.", "profissional", ct)
                .ConfigureAwait(false);
            var coluna = (await ColunasDaTabelaAsync(ct).ConfigureAwait(false)).FirstOrDefault(c => c.ConvenioId == pedido.ConvenioId)
                ?? throw new NaoEncontradoException("Convênio não encontrado: recarregue a tabela.", "convenio");
            MontagemDaTabelaDoRepasse.TipoNaTabela? tipo = null;
            if (pedido.Linha != LinhaDoRepasse.Geral)
            {
                tipo = (await TiposDaTabelaAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => t.Chave == pedido.Linha)
                    ?? throw new NaoEncontradoException("Este atendimento não se muda aqui: recarregue a tabela.", "linha");
            }

            var regras = await Dados.ListarAsync(Dados.Consultar<RegraDeRepasse>().Where(r => r.ProfissionalId == profissional.Id), ct).ConfigureAwait(false);
            var (encerrada, nova) = MontagemDaTabelaDoRepasse.Mudar(regras, profissional.Id, tipo, coluna, pedido.Texto, hoje, Autor, Agora);
            if (encerrada is null && nova is null) return;
            var onde = $"{tipo?.Nome ?? "todos os atendimentos"} no {coluna.Nome.ToLower(PtBr)}";
            if (encerrada is not null)
            {
                Auditar("repasse.regra.encerrada", nameof(RegraDeRepasse), encerrada.Id,
                    $"Regra de repasse de {profissional.Nome} ({encerrada.EmFrase()}, {onde}) encerrada: vale até {encerrada.VigenteAte:dd/MM/yyyy}");
            }

            if (nova is not null)
            {
                Dados.Adicionar(nova);
                Auditar("repasse.regra.incluida", nameof(RegraDeRepasse), nova.Id,
                    $"Regra de repasse de {profissional.Nome}: {nova.EmFrase()}, {onde}, a partir de {hoje:dd/MM/yyyy}");
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    /// <summary>O Particular e os convênios ativos, pelo nome; o da operadora ANS vai por guia (código TUSS).</summary>
    private async Task<List<ColunaDoRepasse>> ColunasDaTabelaAsync(CancellationToken ct)
    {
        var convenios = await Dados.ListarAsync(
            from convenio in Dados.Ler<ConvenioDeFaturamento>()
            join contraparte in Dados.Ler<Contraparte>() on convenio.ContraparteId equals contraparte.Id
            where convenio.Situacao == SituacaoDoConvenio.Ativo
            select new { convenio.Id, contraparte.Nome, convenio.EhOperadoraAns }, ct).ConfigureAwait(false);
        return [new ColunaDoRepasse(null, "Particular", false),
            .. convenios.OrderBy(c => c.Nome, StringComparer.Create(PtBr, ignoreCase: true)).Select(c => new ColunaDoRepasse(c.Id, c.Nome, c.EhOperadoraAns))];
    }

    /// <summary>Os tipos ativos da clínica e as naturezas que o cadastro não tem com o mesmo nome (v122, A12: a lista de Equipe › Nova regra).</summary>
    private async Task<IReadOnlyList<MontagemDaTabelaDoRepasse.TipoNaTabela>> TiposDaTabelaAsync(CancellationToken ct) =>
        MontagemDaTabelaDoRepasse.ComAsNaturezas(await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Ativo && t.Local == LocalDoAtendimento.NaClinica)
            .Select(t => new MontagemDaTabelaDoRepasse.TipoNaTabela(t.Id, t.Nome, t.Natureza, t.CodigoDoProcedimento)), ct).ConfigureAwait(false));
}
