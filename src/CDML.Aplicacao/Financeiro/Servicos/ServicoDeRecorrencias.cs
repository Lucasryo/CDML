using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Recorrências: gera os títulos até o horizonte, sem duplicar (chave única por competência).
/// Competência em mês fechado não é gerada (o mês travado não ganha conta nova sozinho).
/// </summary>
public sealed class ServicoDeRecorrencias(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeRecorrencias
{
    public Task<Resultado<Guid>> CriarAsync(NovaRecorrencia recorrencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(recorrencia);
            await ValidacaoDeCadastros.ConferirAsync(Dados, recorrencia.Natureza, recorrencia.ContraparteId, recorrencia.CategoriaId, recorrencia.Rateio, ct).ConfigureAwait(false);
            var r = Recorrencia.Criar(recorrencia.Natureza, recorrencia.ContraparteId, recorrencia.Descricao, recorrencia.CategoriaId, recorrencia.Valor, recorrencia.DiaDoVencimento,
                recorrencia.IntervaloEmMeses, recorrencia.PrimeiraCompetencia, recorrencia.UltimaCompetencia, recorrencia.Rateio, Autor, Agora);
            Dados.Adicionar(r);
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var gerados = await GerarAsync(r, Hoje.AddMonths(config.HorizonteDeRecorrenciaEmMeses), [], ct).ConfigureAwait(false);
            Auditar("recorrencia.criada", nameof(Recorrencia), r.Id, $"Recorrência criada: {r.Descricao}, {Moeda(r.Valor)} todo dia {r.DiaDoVencimento} ({Plural.Contagem(gerados, "conta gerada", "contas geradas")})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return r.Id;
        }, ct);

    public Task<Resultado<int>> AlterarAsync(Guid id, AlteracaoDeRecorrencia alteracao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(alteracao);
            var r = await ObterAsync(Dados.Consultar<Recorrencia>().Where(x => x.Id == id), "Recorrência não encontrada.", null, ct).ConfigureAwait(false);
            await ValidacaoDeCadastros.ConferirAsync(Dados, r.Natureza, r.ContraparteId, alteracao.CategoriaId, alteracao.Rateio, ct).ConfigureAwait(false);
            r.Alterar(alteracao.Descricao, alteracao.CategoriaId, alteracao.Valor, alteracao.DiaDoVencimento, alteracao.Rateio, alteracao.APartirDe, Hoje);
            var futuros = await Dados.ListarAsync(Dados.Consultar<Titulo>().Where(t => t.RecorrenciaId == id && t.Competencia >= r.VigenteDesde && t.CanceladoEm == null), ct).ConfigureAwait(false);
            var atualizados = 0;
            foreach (var t in futuros)
            {
                var combinado = r.VencimentoDa(t.Competencia);
                if (t.AplicarAlteracaoDaRecorrencia(r.Descricao, r.CategoriaId, r.Valor, combinado, calendario.ProximoDiaUtil(combinado), alteracao.Rateio))
                {
                    atualizados++;
                }
            }

            Auditar("recorrencia.alterada", nameof(Recorrencia), r.Id,
                $"Recorrência alterada a partir de {r.VigenteDesde:MM/yyyy}: {r.Descricao}, {Moeda(r.Valor)} todo dia {r.DiaDoVencimento} ({Plural.Contagem(atualizados, "conta futura atualizada", "contas futuras atualizadas")})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return atualizados;
        }, ct);

    public Task<Resultado> EncerrarAsync(Guid id, DateOnly ultimaCompetencia, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<Recorrencia>().Where(x => x.Id == id), "Recorrência não encontrada.", null, ct).ConfigureAwait(false);
            r.Encerrar(ultimaCompetencia);
            var depois = Titulo.PrimeiroDia(ultimaCompetencia);
            var sobrando = await Dados.ListarAsync(Dados.Consultar<Titulo>().Where(t => t.RecorrenciaId == id && t.Competencia > depois && t.CanceladoEm == null), ct).ConfigureAwait(false);
            var cancelados = 0;
            foreach (var t in sobrando.Where(t => t.Parcelas.All(p => p.ValorBaixado == 0)))
            {
                t.Cancelar("Recorrência encerrada", Autor, Agora);
                cancelados++;
            }

            Auditar("recorrencia.encerrada", nameof(Recorrencia), r.Id, $"Recorrência encerrada na competência {depois:MM/yyyy}: {r.Descricao} ({Plural.Contagem(cancelados, "conta futura cancelada", "contas futuras canceladas")})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<int>> GerarPendentesAsync(DateOnly? ate = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await GerarTodasAsync(ate, ct).ConfigureAwait(false);
                }
                catch (Exception e) when (e is RegistroRepetidoException or GravacaoConcorrenteException && tentativa < 5)
                {
                    // Outra geração rodou ao mesmo tempo: esquece e refaz lendo o que ela gravou.
                    Dados.Descartar();
                }
            }
        }, ct);

    public Task<Resultado<int>> PausarAsync(Guid id, DateOnly? aPartirDe = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<Recorrencia>().Where(x => x.Id == id), "Recorrência não encontrada.", null, ct).ConfigureAwait(false);
            r.Pausar(aPartirDe ?? Hoje, Hoje);
            var desde = r.PausadaDesde!.Value;
            var futuros = await Dados.ListarAsync(Dados.Consultar<Titulo>().Where(t => t.RecorrenciaId == id && t.Competencia >= desde && t.CanceladoEm == null), ct).ConfigureAwait(false);
            var cancelados = 0;
            foreach (var t in futuros.Where(t => t.Parcelas.All(p => p.ValorBaixado == 0)))
            {
                t.Cancelar("Recorrência pausada", Autor, Agora);
                t.LiberarChaveDeOrigem();
                cancelados++;
            }

            Auditar("recorrencia.pausada", nameof(Recorrencia), r.Id, $"Recorrência pausada a partir de {desde:MM/yyyy}: {r.Descricao} ({Plural.Contagem(cancelados, "conta futura cancelada", "contas futuras canceladas")})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return cancelados;
        }, ct);

    public Task<Resultado<int>> ReativarAsync(Guid id, DateOnly? aPartirDe = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<Recorrencia>().Where(x => x.Id == id), "Recorrência não encontrada.", null, ct).ConfigureAwait(false);
            r.Reativar(aPartirDe ?? Hoje, Hoje);
            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var existentes = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.RecorrenciaId == id).Select(t => t.ChaveDeOrigem!), ct).ConfigureAwait(false)).ToHashSet();
            var gerados = await GerarAsync(r, Hoje.AddMonths(config.HorizonteDeRecorrenciaEmMeses), existentes, ct).ConfigureAwait(false);
            Auditar("recorrencia.reativada", nameof(Recorrencia), r.Id, $"Recorrência reativada a partir de {r.GerarAPartirDe:MM/yyyy}: {r.Descricao} ({Plural.Contagem(gerados, "conta gerada", "contas geradas")})");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return gerados;
        }, ct);

    public async Task<IReadOnlyList<ItemDeRecorrencia>> ListarAsync(NaturezaDoTitulo? natureza = null, CancellationToken ct = default)
    {
        ExigirVer();
        var q = Dados.Ler<Recorrencia>();
        if (natureza is { } n)
        {
            q = q.Where(r => r.Natureza == n);
        }

        var lista = await Dados.ListarAsync(
            q.Join(Dados.Ler<Contraparte>(), r => r.ContraparteId, c => c.Id, (r, c) => new { r, Contraparte = c.Nome })
             .Join(Dados.Ler<Categoria>(), x => x.r.CategoriaId, c => c.Id, (x, c) => new
             {
                 x.r,
                 x.Contraparte,
                 Categoria = c.Nome,
                 Gerados = Dados.Ler<Titulo>().Count(t => t.RecorrenciaId == x.r.Id),
                 Proximo = Dados.Ler<Parcela>().Where(p => p.ValorBaixado < p.Valor && p.Vencimento >= Hoje)
                     .Join(Dados.Ler<Titulo>().Where(t => t.RecorrenciaId == x.r.Id && t.CanceladoEm == null), p => p.TituloId, t => t.Id, (p, t) => (DateOnly?)p.Vencimento).Min(),
             })
             .OrderBy(x => x.r.Descricao), ct).ConfigureAwait(false);
        return lista.Select(x => new ItemDeRecorrencia(x.r.Id, x.r.Natureza, x.Contraparte, x.r.Descricao, x.Categoria, x.r.Valor, x.r.DiaDoVencimento, x.r.IntervaloEmMeses,
            x.r.Inicio, x.r.Fim, x.r.Ativa, x.Proximo, x.Gerados, x.r.PausadaDesde is not null, x.r.PausadaDesde)).ToList();
    }

    private async Task<int> GerarTodasAsync(DateOnly? ate, CancellationToken ct)
    {
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var limite = ate ?? Hoje.AddMonths(config.HorizonteDeRecorrenciaEmMeses);
        var recorrencias = await Dados.ListarAsync(Dados.Ler<Recorrencia>().Where(r => r.Ativa), ct).ConfigureAwait(false);
        var total = 0;
        foreach (var r in recorrencias)
        {
            var existentes = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.RecorrenciaId == r.Id).Select(t => t.ChaveDeOrigem!), ct).ConfigureAwait(false)).ToHashSet();
            total += await GerarAsync(r, limite, existentes, ct).ConfigureAwait(false);
        }

        if (total > 0)
        {
            Auditar("recorrencia.gerada", nameof(Recorrencia), null, $"{Plural.Contagem(total, "conta gerada", "contas geradas")} pelas recorrências até {limite:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }

        return total;
    }

    private async Task<int> GerarAsync(Recorrencia r, DateOnly ate, HashSet<string> existentes, CancellationToken ct)
    {
        var gerados = 0;
        foreach (var competencia in r.CompetenciasAte(ate))
        {
            var chave = r.ChaveDa(competencia);
            if (existentes.Contains(chave))
            {
                continue;
            }

            try
            {
                await ConferirPeriodoAsync(competencia, "competencia", ct).ConfigureAwait(false);
            }
            catch (PeriodoFechadoException)
            {
                continue;
            }

            var combinado = r.VencimentoDa(competencia);
            var titulo = Titulo.Criar(r.Natureza, r.ContraparteId, r.Descricao, null, r.CategoriaId, competencia,
                [new ParcelaPlanejada(r.Valor, combinado, calendario.ProximoDiaUtil(combinado))],
                r.Rateio.Select(x => new ParteDoRateio(x.CentroDeCustoId, x.Percentual)).ToList(), null, OrigemDoTitulo.Recorrencia, Autor.Sistema, Agora, chave, r.Id);
            Dados.Adicionar(titulo);
            existentes.Add(chave);
            gerados++;
        }

        return gerados;
    }
}

/// <summary>Aprovação por alçada: o gestor aprova ou recusa contas a pagar acima do limite.</summary>
public sealed class ServicoDeAprovacoes(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeAprovacoes
{
    public async Task<IReadOnlyList<LinhaDeAprovacao>> ListarAsync(bool incluirRecusadas = false, CancellationToken ct = default)
    {
        ExigirVer();
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        if (config.LimiteDeAprovacao is not { } limite && !incluirRecusadas)
        {
            return [];
        }

        var teto = config.LimiteDeAprovacao ?? decimal.MaxValue;
        var q = Dados.Ler<Parcela>().Where(p => p.ValorBaixado == 0 && ((p.Valor > teto && p.AprovadaEm == null && p.RecusadaEm == null) || (incluirRecusadas && p.RecusadaEm != null)))
            .Join(Dados.Ler<Titulo>().Where(t => t.Natureza == NaturezaDoTitulo.Pagar && t.CanceladoEm == null), p => p.TituloId, t => t.Id, (p, t) => new { p, t })
            .Join(Dados.Ler<Contraparte>(), x => x.t.ContraparteId, c => c.Id, (x, c) => new { x.p, x.t, Credor = c.Nome })
            .Join(Dados.Ler<Categoria>(), x => x.t.CategoriaId, c => c.Id, (x, c) => new
            {
                x.p,
                x.t.Id,
                x.t.Descricao,
                x.t.CriadoPorNome,
                x.t.CriadoEm,
                x.Credor,
                Categoria = c.Nome,
                Total = Dados.Ler<Parcela>().Count(o => o.TituloId == x.t.Id),
            })
            .OrderBy(x => x.p.Vencimento);
        var lista = await Dados.ListarAsync(q, ct).ConfigureAwait(false);
        return lista.Select(x => new LinhaDeAprovacao(x.p.Id, x.Id, x.Credor, x.Descricao, x.Categoria, x.p.Numero, x.Total, x.p.Vencimento, x.p.Valor,
            x.p.RecusadaEm is not null ? SituacaoDaAprovacao.Recusada : SituacaoDaAprovacao.Aguardando, x.CriadoPorNome, x.CriadoEm, x.p.MotivoDaRecusa)).ToList();
    }

    public Task<Resultado> AprovarAsync(Guid parcelaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Aprovar, async () =>
        {
            var t = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Parcelas.Any(p => p.Id == parcelaId)), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            var p = t.ObterParcela(parcelaId);
            p.Aprovar(Autor, Agora);
            Auditar("parcela.aprovada", nameof(Titulo), t.Id, $"Pagamento aprovado: parcela {p.Numero} de {t.Parcelas.Count}, {Moeda(p.Valor)} · {t.Descricao}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RecusarAsync(Guid parcelaId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Aprovar, async () =>
        {
            var t = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Parcelas.Any(p => p.Id == parcelaId)), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            var p = t.ObterParcela(parcelaId);
            p.Recusar(motivo, Autor, Agora);
            Auditar("parcela.recusada", nameof(Titulo), t.Id, $"Pagamento recusado: parcela {p.Numero} de {t.Parcelas.Count}, {Moeda(p.Valor)} · {t.Descricao}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}

public sealed class ServicoDeConfiguracaoDoFinanceiro(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeConfiguracaoDoFinanceiro
{
    public async Task<ConfiguracaoDoFinanceiroVista> ObterAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var c = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        return new ConfiguracaoDoFinanceiroVista(c.LimiteDeAprovacao, c.ChavePix, c.NomeDoRecebedor, c.CidadeDoRecebedor, c.DocumentoDoRecebedor, c.EnderecoNoRecibo,
            c.ToleranciaDeDiasNaConciliacao, c.HorizonteDeRecorrenciaEmMeses, c.PixConfigurado, c.AlteradaEm, c.AlteradaPorNome, c.LimitesDasFaixasDeAtraso,
            c.NomeDaClinica, c.RazaoSocial, c.TelefoneDaClinica, c.Cnes, c.CidadeDaClinica, c.UfDaClinica);
    }

    public Task<Resultado> SalvarAsync(DadosDaConfiguracaoDoFinanceiro dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Configurar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var c = await ConfiguracaoAsync(ct, paraAlterar: true).ConfigureAwait(false);
            var limiteAntes = c.LimiteDeAprovacao;
            c.DefinirLimiteDeAprovacao(dados.LimiteDeAprovacao);
            c.DefinirRecebedor(dados.ChavePix, dados.NomeDoRecebedor, dados.CidadeDoRecebedor, dados.DocumentoDoRecebedor, dados.EnderecoNoRecibo);
            c.DefinirConciliacaoERecorrencia(dados.ToleranciaDeDiasNaConciliacao, dados.HorizonteDeRecorrenciaEmMeses);
            c.DefinirClinica(dados.NomeDaClinica, dados.RazaoSocial, dados.TelefoneDaClinica);
            c.DefinirCnes(dados.Cnes);
            c.DefinirLocalDaClinica(dados.CidadeDaClinica, dados.UfDaClinica);
            if (dados.LimitesDasFaixasDeAtraso is { } limites)
            {
                c.DefinirFaixasDeAtraso(limites);
            }

            c.MarcarAlteracao(Autor, Agora);
            var limite = limiteAntes == c.LimiteDeAprovacao ? string.Empty : $"; limite de aprovação: {(c.LimiteDeAprovacao is { } l ? Moeda(l) : "sem limite")}";
            Auditar("configuracao.alterada", nameof(ConfiguracaoDoFinanceiro), c.Id, $"Configuração do financeiro alterada{limite}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);
}

/// <summary>Comprovantes ligados a título, movimento ou extrato. Nunca apaga.</summary>
public sealed class ServicoDeAnexos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos armazenamento)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeAnexos
{
    public const long TamanhoMaximo = 20 * 1024 * 1024;

    public Task<Resultado<Guid>> AnexarAsync(DonoDoAnexo dono, Guid donoId, Stream conteudo, string nomeOriginal, string tipoDeConteudo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(conteudo);
            var existe = dono switch
            {
                DonoDoAnexo.Titulo => await Dados.ExisteAsync(Dados.Ler<Titulo>().Where(t => t.Id == donoId), ct).ConfigureAwait(false),
                DonoDoAnexo.Movimento => await Dados.ExisteAsync(Dados.Ler<Movimento>().Where(t => t.Id == donoId), ct).ConfigureAwait(false),
                DonoDoAnexo.ExtratoImportado => await Dados.ExisteAsync(Dados.Ler<ExtratoImportado>().Where(t => t.Id == donoId), ct).ConfigureAwait(false),
                _ => false,
            };
            if (!existe)
            {
                throw new NaoEncontradoException("Lançamento não encontrado para anexar.", "dono");
            }

            if (string.IsNullOrWhiteSpace(nomeOriginal))
            {
                throw new RegraVioladaException("O arquivo precisa de nome.", "arquivo");
            }

            var guardado = await armazenamento.GuardarAsync(conteudo, nomeOriginal, string.IsNullOrWhiteSpace(tipoDeConteudo) ? "application/octet-stream" : tipoDeConteudo, ct).ConfigureAwait(false);
            if (guardado.Tamanho == 0)
            {
                throw new RegraVioladaException("O arquivo está vazio.", "arquivo");
            }

            if (guardado.Tamanho > TamanhoMaximo)
            {
                throw new RegraVioladaException("O arquivo passa de 20 MB: reduza (foto em menor resolução ou PDF comprimido).", "arquivo");
            }

            var repetido = await Dados.PrimeiroAsync(Dados.Ler<Anexo>().Where(a => a.Dono == dono && a.DonoId == donoId && a.Sha256 == guardado.Sha256).Select(a => (Guid?)a.Id), ct).ConfigureAwait(false);
            if (repetido is { } id)
            {
                return id;
            }

            var anexo = Anexo.Novo(dono, donoId, guardado.Chave, guardado.NomeOriginal, guardado.TipoDeConteudo, guardado.Tamanho, guardado.Sha256, Autor, Agora);
            Dados.Adicionar(anexo);
            Auditar("anexo.incluido", dono.ToString(), donoId, $"Anexo {anexo.NomeOriginal} ({anexo.Tamanho / 1024} KB)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return anexo.Id;
        }, ct);

    public async Task<IReadOnlyList<ItemDeAnexo>> ListarAsync(DonoDoAnexo dono, Guid donoId, CancellationToken ct = default)
    {
        ExigirVer();
        return await Dados.ListarAsync(Dados.Ler<Anexo>().Where(a => a.Dono == dono && a.DonoId == donoId).OrderBy(a => a.AnexadoEm)
            .Select(a => new ItemDeAnexo(a.Id, a.NomeOriginal, a.TipoDeConteudo, a.Tamanho, a.AnexadoEm, a.AnexadoPorNome)), ct).ConfigureAwait(false);
    }

    public async Task<ConteudoDeAnexo?> AbrirAsync(Guid anexoId, CancellationToken ct = default)
    {
        ExigirVer();
        var a = await Dados.PrimeiroAsync(Dados.Ler<Anexo>().Where(x => x.Id == anexoId), ct).ConfigureAwait(false);
        if (a is null)
        {
            return null;
        }

        var stream = await armazenamento.AbrirAsync(a.Chave, ct).ConfigureAwait(false);
        return stream is null ? null : new ConteudoDeAnexo(a.NomeOriginal, a.TipoDeConteudo, stream);
    }
}
