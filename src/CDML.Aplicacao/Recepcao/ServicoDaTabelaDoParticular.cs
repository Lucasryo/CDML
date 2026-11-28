using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A tabela de preços do particular, com vigência (como a do convênio), e as contas do balcão: cadastro de quem tem a permissão
/// financeira (<see cref="PermissoesDoParticular.ConfigurarTabelaDoParticular"/>). Preço novo fecha o vigente da mesma chave no
/// dia anterior; nada se apaga. O preço que vale para um atendimento sai de <see cref="TabelaDoParticular.PrecoPara"/>.
/// </summary>
public sealed class ServicoDaTabelaDoParticular(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDaTabelaDoParticular
{
    private const string Permissao = PermissoesDoParticular.ConfigurarTabelaDoParticular;

    public Task<TabelaDoParticularNaTela> LerAsync(CancellationToken ct = default) => LerAsync(null, ct);

    public async Task<TabelaDoParticularNaTela> LerAsync(Guid? convenioId, CancellationToken ct = default)
    {
        ExigirLeitura(Permissao);
        if (convenioId == Guid.Empty) convenioId = null;
        var profissionais = await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().OrderBy(p => p.Nome).Select(p => new { p.Id, p.Nome, p.Ativo }), ct).ConfigureAwait(false);
        var nomes = profissionais.ToDictionary(p => p.Id, p => p.Nome);
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.ConvenioId == convenioId), ct).ConfigureAwait(false);
        var convenios = await Dados.ListarAsync(
            from cv in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Situacao != SituacaoDoConvenio.Encerrado)
            join cp in Dados.Ler<Contraparte>() on cv.ContraparteId equals cp.Id
            orderby cp.Nome
            select new OpcaoDeLista(cv.Id, cp.Nome, null), ct).ConfigureAwait(false);
        var tipos = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().OrderBy(t => t.Nome).Select(t => new { t.Id, t.Nome, t.Ativo, t.Natureza, t.Local }), ct).ConfigureAwait(false);
        var nomesDosTipos = tipos.ToDictionary(t => t.Id, t => t.Nome);
        var especialidades = await Dados.ListarAsync(Dados.Ler<EspecialidadeDaClinica>().Where(e => e.Ativa).OrderBy(e => e.Nome).Select(e => e.Nome), ct).ConfigureAwait(false);
        var contas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Ativa).OrderBy(c => c.Nome).Select(c => new { c.Id, c.Nome, c.Tipo }), ct).ConfigureAwait(false);
        var categorias = await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => c.Ativa && c.AceitaLancamento && c.Natureza == NaturezaDaCategoria.Receita)
            .OrderBy(c => c.Codigo).Select(c => new OpcaoDeLista(c.Id, c.Codigo + " " + c.Nome, null)), ct).ConfigureAwait(false);
        var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        var pix = (await ConfiguracaoAsync(ct).ConfigureAwait(false)).PixConfigurado;

        var linhas = precos
            .OrderBy(p => p.Tipo).ThenBy(p => p.Especialidade ?? string.Empty).ThenBy(p => p.TipoDeAtendimentoId is { } t ? nomesDosTipos.GetValueOrDefault(t) : string.Empty)
            .ThenBy(p => p.ProfissionalId is null ? string.Empty : nomes.GetValueOrDefault(p.ProfissionalId.Value)).ThenBy(p => p.CodigoDoProcedimento)
            .ThenByDescending(p => p.VigenteDe)
            .Select(p => new PrecoNaTabela(p.Id, p.Tipo, p.CodigoDoProcedimento, p.ProfissionalId, p.ProfissionalId is { } id ? nomes.GetValueOrDefault(id) : null,
                p.Descricao, p.Valor, p.VigenteDe, p.VigenteAte, p.VigenteEm(Hoje), p.CriadoPorNome, p.Especialidade, p.TipoDeAtendimentoId,
                p.TipoDeAtendimentoId is { } t ? nomesDosTipos.GetValueOrDefault(t) : null))
            .ToList();
        return new TabelaDoParticularNaTela(linhas,
            profissionais.Where(p => p.Ativo).Select(p => new OpcaoDeLista(p.Id, p.Nome)).ToList(),
            new ContasDoBalcao(config?.ContaDoPixId, config?.ContaDosCartoesId, config?.CategoriaDaReceitaId,
                contas.Where(c => c.Tipo == TipoDeContaFinanceira.Banco).Select(c => new OpcaoDeLista(c.Id, c.Nome)).ToList(),
                categorias,
                contas.Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico).Select(c => new OpcaoDeLista(c.Id, c.Nome)).ToList(),
                pix, config?.AlteradaPorNome, config?.AlteradaEm, config?.AvisoDoPacoteComSessoes))
        {
            Especialidades = especialidades,
            TiposDeAtendimento = tipos.Where(t => t.Ativo).Select(t => new OpcaoDeLista(t.Id, t.Nome)).ToList(),
            Exames = tipos.Where(t => t.Ativo && t.Natureza == TipoDeAgendamento.Exame && t.Local != LocalDoAtendimento.EmParceria)
                .Select(t => new OpcaoDeLista(t.Id, t.Nome)).ToList(),
            Sessoes = tipos.Where(t => t.Ativo && t.Natureza == TipoDeAgendamento.Sessao && t.Local != LocalDoAtendimento.EmParceria)
                .Select(t => new OpcaoDeLista(t.Id, t.Nome)).ToList(),
            Convenios = convenios,
            ConvenioId = convenioId,
        };
    }

    public Task<Resultado<Guid>> IncluirPrecoAsync(NovoPrecoDoParticular preco, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            ArgumentNullException.ThrowIfNull(preco);
            if (preco.ProfissionalId is { } prof && prof != Guid.Empty
                && !await Dados.ExisteAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == prof), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Profissional não encontrado: escolha de novo.", "profissional");
            }

            if (preco.TipoDeAtendimentoId is { } tipoDaAgenda && tipoDaAgenda != Guid.Empty)
            {
                var natureza = await Dados.ListarAsync(Dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipoDaAgenda).Select(t => t.Natureza), ct).ConfigureAwait(false);
                if (natureza.Count == 0) throw new RegraVioladaException("Tipo de atendimento não encontrado: escolha de novo.", "tipoDeAtendimento");
                // v90 (dono): exame é preço de exame. Um exame do cadastro não entra em preço de consulta ou retorno, e o preço de exame
                // só se liga a um exame (o antigo preço com um tipo de consulta da agenda continua valendo; só o novo é conferido).
                if (preco.Tipo == TipoDeAgendamento.Exame && natureza[0] != TipoDeAgendamento.Exame)
                    throw new RegraVioladaException("Escolha um exame do cadastro de exames.", "tipoDeAtendimento");
                if (preco.Tipo != TipoDeAgendamento.Exame && natureza[0] == TipoDeAgendamento.Exame)
                    throw new RegraVioladaException("Exame tem preço no tipo Exame: troque o tipo para Exame.", "tipoDeAtendimento");
                // v91 (dono): o mesmo para a sessão — o preço de sessão vai pelo cadastro "Procedimentos e sessões".
                if (preco.Tipo == TipoDeAgendamento.Sessao && natureza[0] != TipoDeAgendamento.Sessao)
                    throw new RegraVioladaException("Escolha um procedimento ou sessão do cadastro.", "tipoDeAtendimento");
                if (preco.Tipo != TipoDeAgendamento.Sessao && natureza[0] == TipoDeAgendamento.Sessao)
                    throw new RegraVioladaException("Procedimento ou sessão tem preço no tipo Sessão: troque o tipo para Sessão.", "tipoDeAtendimento");
            }

            if (preco.Tipo == TipoDeAgendamento.Exame && !string.IsNullOrWhiteSpace(preco.Especialidade))
                throw new RegraVioladaException("O preço de exame vai pelo exame, não pela especialidade: escolha o exame.", "especialidade");
            if (preco.Tipo == TipoDeAgendamento.Sessao && !string.IsNullOrWhiteSpace(preco.Especialidade))
                throw new RegraVioladaException("O preço de sessão vai pelo procedimento ou sessão, não pela especialidade: escolha o procedimento.", "especialidade");

            var convenioId = preco.ConvenioId == Guid.Empty ? null : preco.ConvenioId;
            if (convenioId is { } cv && !await Dados.ExisteAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == cv && c.Situacao != SituacaoDoConvenio.Encerrado), ct).ConfigureAwait(false))
                throw new RegraVioladaException("Convênio não encontrado ou encerrado: escolha de novo.", "convenio");

            var novo = PrecoDoParticular.Criar(preco.Tipo, preco.CodigoDoProcedimento, preco.ProfissionalId, preco.Descricao, preco.Valor, preco.VigenteDe, Autor, Agora,
                preco.Especialidade, preco.TipoDeAtendimentoId, convenioId);
            var (tipo, codigo, profissional, tipoDeAtendimento) = (novo.Tipo, novo.CodigoDoProcedimento, novo.ProfissionalId, novo.TipoDeAtendimentoId);
            // A mesma chave (agora também especialidade e tipo de atendimento): o preço novo fecha o anterior; os de outra chave seguem.
            var abertos = (await Dados.ListarAsync(Dados.Consultar<PrecoDoParticular>().Where(p => p.Tipo == tipo && p.CodigoDoProcedimento == codigo
                && p.ProfissionalId == profissional && p.TipoDeAtendimentoId == tipoDeAtendimento && p.ConvenioId == convenioId && (p.VigenteAte == null || p.VigenteAte >= novo.VigenteDe)), ct).ConfigureAwait(false))
                .Where(p => p.MesmaChave(novo.Tipo, novo.CodigoDoProcedimento, novo.ProfissionalId, novo.Especialidade, novo.TipoDeAtendimentoId, convenioId)).ToList();
            foreach (var aberto in abertos)
            {
                aberto.EncerrarAntesDe(novo.VigenteDe, Autor, Agora);
            }

            Dados.Adicionar(novo);
            Auditar("particular.preco-incluido", nameof(PrecoDoParticular), novo.Id,
                $"Preço {(convenioId is null ? "do particular" : "do convênio")}: {novo.Descricao}, {Moeda(novo.Valor)} a partir de {novo.VigenteDe:dd/MM/yyyy}"
                + (abertos.Count > 0 ? $" (o anterior, de {Moeda(abertos[0].Valor)}, vale até {novo.VigenteDe.AddDays(-1):dd/MM/yyyy})" : string.Empty));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return novo.Id;
        }, ct);

    public Task<Resultado> EncerrarPrecoAsync(Guid precoId, DateOnly ultimoDia, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            var p = await ObterAsync(Dados.Consultar<PrecoDoParticular>().Where(x => x.Id == precoId), "Preço não encontrado: recarregue a tabela.", null, ct).ConfigureAwait(false);
            p.Encerrar(ultimoDia, Autor, Agora);
            Auditar("particular.preco-encerrado", nameof(PrecoDoParticular), p.Id, $"Preço do particular {p.Descricao} ({Moeda(p.Valor)}) vale até {ultimoDia:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirContasAsync(Guid? contaDoPix, Guid? contaDosCartoes, Guid? categoriaDaReceita, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            foreach (var (id, campo, nome) in new[] { (contaDoPix, "contaDoPix", "do PIX"), (contaDosCartoes, "contaDosCartoes", "dos cartões") })
            {
                if (id is { } c && !await Dados.ExisteAsync(Dados.Ler<ContaFinanceira>().Where(x => x.Id == c && x.Ativa && x.Tipo == TipoDeContaFinanceira.Banco), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException($"A conta {nome} precisa ser uma conta de banco ativa.", campo);
                }
            }

            if (categoriaDaReceita is { } cat && !await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(x => x.Id == cat && x.Ativa && x.AceitaLancamento && x.Natureza == NaturezaDaCategoria.Receita), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Escolha uma categoria de receita que aceite lançamento.", "categoria");
            }

            var config = await Dados.PrimeiroAsync(Dados.Consultar<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
            if (config is null)
            {
                config = ConfiguracaoDoBalcao.Padrao();
                Dados.Adicionar(config);
            }

            config.Definir(contaDoPix, contaDosCartoes, categoriaDaReceita, Autor, Agora);
            Auditar("particular.contas-do-balcao", nameof(ConfiguracaoDoBalcao), config.Id, "Contas do balcão (PIX, cartões) e categoria da receita do particular definidas");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DefinirAvisoDoPacoteAsync(int? sessoes, CancellationToken ct = default) =>
        ExecutarAsync(Permissao, async () =>
        {
            var config = await Dados.PrimeiroAsync(Dados.Consultar<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
            if (config is null)
            {
                config = ConfiguracaoDoBalcao.Padrao();
                Dados.Adicionar(config);
            }

            config.DefinirAvisoDoPacote(sessoes, Autor, Agora);
            Auditar("particular.aviso-do-pacote", nameof(ConfiguracaoDoBalcao), config.Id,
                sessoes is { } n ? $"Aviso de pacote acabando com {n} sessões restantes" : "Aviso de pacote acabando de volta ao padrão (2 sessões)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}
