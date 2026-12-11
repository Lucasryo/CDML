using System.Globalization;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Conciliação bancária: extrato guardado como veio (linhas próprias, chave do banco contra
/// duplicidade) × movimentos; o sistema sugere, a pessoa confirma; regras aprendidas preenchem a
/// classificação de linhas parecidas; o que sobra dos dois lados explica a diferença.
/// </summary>
public sealed partial class ServicoDeConciliacao(
    IDadosDoFinanceiro dados,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IImportadorDeExtrato importador,
    IArmazenamentoDeArquivos armazenamento,
    ServicoDeMovimentos movimentos)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeConciliacao
{
    /// <summary>Pontuação mínima para "Confirmar as sugeridas" de uma vez.</summary>
    public const int PontosParaConfirmarEmLote = 70;

    public Task<Resultado<PreviaDaImportacao>> LerExtratoAsync(Guid contaFinanceiraId, Stream arquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            ArgumentNullException.ThrowIfNull(arquivo);
            await ContaDoExtratoAsync(contaFinanceiraId, ct).ConfigureAwait(false);
            var guardado = await armazenamento.GuardarAsync(arquivo, nomeDoArquivo, formato == FormatoDeExtrato.Ofx ? "application/x-ofx" : "text/csv", ct).ConfigureAwait(false);
            var previa = await LerGuardadoAsync(guardado.Chave, nomeDoArquivo, formato, mapeamento, ct).ConfigureAwait(false);
            var (chaves, existentes) = await ClassificarAsync(contaFinanceiraId, previa, ct).ConfigureAwait(false);
            var linhas = new List<LinhaDaPrevia>();
            for (var i = 0; i < previa.Linhas.Count; i++)
            {
                var l = previa.Linhas[i];
                var repetida = existentes.Contains(chaves[i]);
                linhas.Add(new LinhaDaPrevia(i + 1, l.Data, l.Descricao, l.Valor, repetida ? DestinoDaLinhaNaPrevia.JaImportada : DestinoDaLinhaNaPrevia.Entra, repetida ? "Já importada" : null));
            }

            linhas.AddRange(previa.Recusadas.Select(r => new LinhaDaPrevia(r.NumeroDaLinha, null, r.Conteudo, 0m, DestinoDaLinhaNaPrevia.Recusada, r.Motivo)));
            var novas = linhas.Count(l => l.Destino == DestinoDaLinhaNaPrevia.Entra);
            return new PreviaDaImportacao(contaFinanceiraId, guardado.Chave, nomeDoArquivo, previa.Inicio, previa.Fim, previa.SaldoFinal, novas,
                linhas.Count(l => l.Destino == DestinoDaLinhaNaPrevia.JaImportada), previa.Recusadas.Count, linhas.OrderBy(l => l.Numero).ToList());
        }, ct);

    public Task<Resultado<ResumoDaImportacao>> ConfirmarImportacaoAsync(Guid contaFinanceiraId, string chaveDoArquivo, string nomeDoArquivo, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            await ContaDoExtratoAsync(contaFinanceiraId, ct).ConfigureAwait(false);
            var previa = await LerGuardadoAsync(chaveDoArquivo, nomeDoArquivo, formato, mapeamento, ct).ConfigureAwait(false);
            var (chaves, existentes) = await ClassificarAsync(contaFinanceiraId, previa, ct).ConfigureAwait(false);
            var novas = Enumerable.Range(0, previa.Linhas.Count).Where(i => !existentes.Contains(chaves[i])).ToList();
            var extrato = ExtratoImportado.Novo(contaFinanceiraId, nomeDoArquivo, chaveDoArquivo, previa.Inicio, previa.Fim, previa.SaldoFinal, novas.Count,
                previa.Linhas.Count - novas.Count, previa.Recusadas.Count, Autor, Agora);
            Dados.Adicionar(extrato);
            var criadas = new List<LinhaDoExtrato>();
            foreach (var i in novas)
            {
                var l = previa.Linhas[i];
                var linha = LinhaDoExtrato.Nova(contaFinanceiraId, extrato.Id, l.Data, Dinheiro.Arredondar(l.Valor), l.Descricao, l.IdentificadorNoBanco, l.Documento, l.SaldoApos, chaves[i]);
                Dados.Adicionar(linha);
                criadas.Add(linha);
            }

            Auditar("extrato.importado", nameof(ExtratoImportado), extrato.Id,
                $"Extrato {nomeDoArquivo} importado: {Plural.Contagem(novas.Count, "linha nova", "linhas novas")}, {Plural.Contagem(previa.Linhas.Count - novas.Count, "já importada", "já importadas")}, {Plural.Contagem(previa.Recusadas.Count, "recusada", "recusadas")}");
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (RegistroRepetidoException)
            {
                Dados.Descartar();
                throw new RegraVioladaException("Outra pessoa importou este extrato agora há pouco: abra Conferir o extrato para ver as linhas.", "arquivo");
            }

            var visao = await MontarAsync(contaFinanceiraId, ct).ConfigureAwait(false);
            var ids = criadas.Select(c => c.Id).ToHashSet();
            var comSugestao = visao.Linhas.Count(l => ids.Contains(l.LinhaId) && (l.MelhorSugestao is not null || l.Classificacao is not null));
            return new ResumoDaImportacao(extrato.Id, novas.Count, previa.Linhas.Count - novas.Count, previa.Recusadas.Count, comSugestao);
        }, ct);

    public async Task<VisaoDaConciliacao?> ObterAsync(Guid contaFinanceiraId, FiltroDaConciliacao filtro = FiltroDaConciliacao.AResolver, string? busca = null, CancellationToken ct = default)
    {
        ExigirVer();
        if (!await Dados.ExisteAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaFinanceiraId), ct).ConfigureAwait(false))
        {
            return null;
        }

        var visao = await MontarAsync(contaFinanceiraId, ct).ConfigureAwait(false);
        IEnumerable<LinhaDaConciliacao> linhas = filtro switch
        {
            FiltroDaConciliacao.AResolver => visao.Linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar),
            FiltroDaConciliacao.Sugeridas => visao.Linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar && l.MelhorSugestao is not null),
            FiltroDaConciliacao.SemPar => visao.Linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar && l.MelhorSugestao is null),
            FiltroDaConciliacao.Conciliadas => visao.Linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.Conciliada),
            _ => visao.Linhas,
        };
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = TextoDeExtrato.Normalizar(busca);
            var valor = decimal.TryParse(busca.Replace("R$", string.Empty, StringComparison.Ordinal).Trim(), NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var v) ? v : (decimal?)null;
            linhas = linhas.Where(l => TextoDeExtrato.Normalizar(l.Descricao).Contains(termo, StringComparison.Ordinal) || (valor is { } x && Math.Abs(l.Valor) == Math.Abs(x)));
        }

        return visao with { Linhas = linhas.ToList() };
    }

    public Task<Resultado> ConfirmarParAsync(Guid linhaId, IReadOnlyList<Guid> movimentoIds, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            ArgumentNullException.ThrowIfNull(movimentoIds);
            var linha = await LinhaSemParAsync(linhaId, ct).ConfigureAwait(false);
            await CasarAsync(linha, movimentoIds, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> ConfirmarParELembrarAsync(Guid linhaId, IReadOnlyList<Guid> movimentoIds, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            ArgumentNullException.ThrowIfNull(movimentoIds);
            var linha = await LinhaSemParAsync(linhaId, ct).ConfigureAwait(false);
            await CasarAsync(linha, movimentoIds, ct).ConfigureAwait(false);

            // Aprende o que os lançamentos casados têm em comum: a categoria (do título, ou da tarifa) e a contraparte.
            var ids = movimentoIds.Distinct().ToList();
            var casados = await Dados.ListarAsync(
                Dados.Ler<Movimento>().Where(m => ids.Contains(m.Id))
                    .Select(m => new { m.ContraparteId, Categoria = m.CategoriaId ?? Dados.Ler<Titulo>().Where(t => t.Id == m.TituloId).Select(t => (Guid?)t.CategoriaId).FirstOrDefault() }),
                ct).ConfigureAwait(false);
            var categorias = casados.Select(c => c.Categoria).Distinct().ToList();
            var contrapartes = casados.Select(c => c.ContraparteId).Distinct().ToList();
            var semIdentificacao = await IdDaContraparteSemIdentificacaoAsync(ct).ConfigureAwait(false);
            var contraparte = contrapartes.Count == 1 && contrapartes[0] != semIdentificacao ? contrapartes[0] : null;
            await AprenderAsync(linha, categorias.Count == 1 ? categorias[0] : null, contraparte, ct).ConfigureAwait(false);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<int>> ConfirmarSugeridasAsync(Guid contaFinanceiraId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            var visao = await MontarAsync(contaFinanceiraId, ct).ConfigureAwait(false);
            var fortes = visao.Linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar && l.MelhorSugestao is { Pontos: >= PontosParaConfirmarEmLote } && l.OutrasSugestoes == 0).ToList();
            foreach (var l in fortes)
            {
                var linha = await LinhaSemParAsync(l.LinhaId, ct).ConfigureAwait(false);
                await CasarAsync(linha, [l.MelhorSugestao!.Lancamento.MovimentoId], ct).ConfigureAwait(false);
            }

            if (fortes.Count > 0)
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }

            return fortes.Count;
        }, ct);

    public Task<Resultado> DesfazerAsync(Guid linhaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            var linha = await ObterAsync(Dados.Consultar<LinhaDoExtrato>().Where(l => l.Id == linhaId), "Linha do extrato não encontrada.", null, ct).ConfigureAwait(false);
            if (linha.Situacao == SituacaoDaLinhaDoExtrato.SemPar)
            {
                throw new RegraVioladaException("Esta linha não foi conferida.", "linha");
            }

            var casados = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => m.LinhaDoExtratoId == linhaId), ct).ConfigureAwait(false);
            foreach (var m in casados)
            {
                m.DesfazerConciliacao();
            }

            linha.Reabrir();
            Auditar("conciliacao.desfeita", nameof(LinhaDoExtrato), linha.Id, $"Conciliação desfeita: {linha.Descricao}, {Moeda(linha.Valor)} em {linha.Data:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> IgnorarAsync(Guid linhaId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            var linha = await LinhaSemParAsync(linhaId, ct).ConfigureAwait(false);
            linha.Ignorar(motivo, Autor, Agora);
            Auditar("conciliacao.ignorada", nameof(LinhaDoExtrato), linha.Id, $"Linha sem lançamento: {linha.Descricao}, {Moeda(linha.Valor)} em {linha.Data:dd/MM/yyyy}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> LancarAPartirDaLinhaAsync(LancamentoDaLinha lancamento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            ArgumentNullException.ThrowIfNull(lancamento);

            // À vista sem contraparte: vai para o cadastro "Sem identificação (extrato)". Resolvido antes
            // de carregar a linha, porque criar o cadastro grava (e um salvamento recomeça o rastreamento).
            Guid? semIdentificacao = null;
            if (lancamento.Como == ComoLancarALinha.AVista && lancamento.ContraparteId is null)
            {
                semIdentificacao = await ContraparteSemIdentificacaoAsync(ct).ConfigureAwait(false);
            }

            var linha = await LinhaSemParAsync(lancamento.LinhaId, ct).ConfigureAwait(false);
            var valor = Math.Abs(linha.Valor);
            var entra = linha.Valor > 0;
            Movimento movimento;
            Guid? categoriaAprendida = lancamento.CategoriaId;
            switch (lancamento.Como)
            {
                case ComoLancarALinha.AVista:
                    var contraparte = lancamento.ContraparteId ?? semIdentificacao!.Value;
                    if (lancamento.CategoriaId is not { } categoria)
                    {
                        throw new RegraVioladaException("Escolha a categoria do plano de contas.", "categoria");
                    }

                    movimento = await movimentos.PrepararAVistaAsync(
                        new LancamentoAVista(entra ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar, contraparte, string.IsNullOrWhiteSpace(lancamento.Descricao) ? linha.Descricao : lancamento.Descricao,
                            categoria, linha.ContaFinanceiraId, linha.Data, valor, lancamento.FormaDePagamentoId, linha.Documento),
                        OrigemDoTitulo.Conciliacao, ct).ConfigureAwait(false);
                    break;

                case ComoLancarALinha.BaixarParcela:
                    if (lancamento.ParcelaId is not { } parcelaId)
                    {
                        throw new RegraVioladaException("Escolha a conta em aberto que esta linha paga.", "parcela");
                    }

                    var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Parcelas.Any(p => p.Id == parcelaId)), "Conta em aberto não encontrada.", "parcela", ct).ConfigureAwait(false);
                    if ((titulo.Natureza == NaturezaDoTitulo.Receber) != entra)
                    {
                        throw new RegraVioladaException(entra ? "Esta linha é uma entrada: escolha uma conta a receber." : "Esta linha é uma saída: escolha uma conta a pagar.", "parcela");
                    }

                    categoriaAprendida ??= titulo.CategoriaId;
                    movimento = await movimentos.PrepararBaixaAsync(titulo, new BaixaInformada(parcelaId, linha.ContaFinanceiraId, linha.Data, valor, FormaDePagamentoId: lancamento.FormaDePagamentoId), ct).ConfigureAwait(false);
                    break;

                case ComoLancarALinha.Tarifa:
                    if (entra)
                    {
                        throw new RegraVioladaException("Tarifa é saída de dinheiro; esta linha é uma entrada.", "como");
                    }

                    Exigir(PermissoesDoFinanceiro.Pagar);
                    movimento = await movimentos.PrepararTarifaAsync(linha.ContaFinanceiraId, linha.Data, valor, lancamento.Descricao ?? linha.Descricao, null, ct).ConfigureAwait(false);
                    categoriaAprendida = movimento.CategoriaId;
                    break;

                case ComoLancarALinha.Transferencia:
                    if (lancamento.OutraContaId is not { } outra)
                    {
                        throw new RegraVioladaException("Escolha a outra conta da transferência.", "outraConta");
                    }

                    Exigir(PermissoesDoFinanceiro.Pagar);
                    var (saida, entrada) = await movimentos.PrepararTransferenciaAsync(entra ? outra : linha.ContaFinanceiraId, entra ? linha.ContaFinanceiraId : outra, linha.Data, valor,
                        lancamento.Descricao ?? linha.Descricao, EspecieDeTransferencia.Comum, null, ct).ConfigureAwait(false);
                    movimento = entra ? entrada : saida;
                    break;

                default:
                    throw new RegraVioladaException("Escolha como lançar esta linha.", "como");
            }

            movimento.Conciliar(linha.Id, Autor, Agora);
            linha.MarcarConciliada(Autor, Agora);
            if (lancamento.Aprender && lancamento.Como != ComoLancarALinha.Transferencia)
            {
                var contraparteAprendida = lancamento.ContraparteId ?? movimento.ContraparteId;
                await AprenderAsync(linha, categoriaAprendida, contraparteAprendida == semIdentificacao ? null : contraparteAprendida, ct).ConfigureAwait(false);
            }

            Auditar("conciliacao.lancada", nameof(LinhaDoExtrato), linha.Id, $"Lançado a partir do extrato e conciliado: {linha.Descricao}, {Moeda(linha.Valor)} em {linha.Data:dd/MM/yyyy}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return movimento.Id;
        }, ct);

    public async Task<IReadOnlyList<LancamentoParaConciliar>> ProcurarAsync(Guid linhaId, string? texto = null, CancellationToken ct = default)
    {
        ExigirVer();
        var linha = await Dados.PrimeiroAsync(Dados.Ler<LinhaDoExtrato>().Where(l => l.Id == linhaId), ct).ConfigureAwait(false);
        if (linha is null)
        {
            return [];
        }

        var de = linha.Data.AddDays(-45);
        var ate = linha.Data.AddDays(45);
        var candidatos = await CandidatosAsync(linha.ContaFinanceiraId, de, ate, ct).ConfigureAwait(false);
        IEnumerable<LancamentoParaConciliar> lista = candidatos;
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var termo = TextoDeExtrato.Normalizar(texto);
            var valor = decimal.TryParse(texto.Replace("R$", string.Empty, StringComparison.Ordinal).Trim(), NumberStyles.Number, CultureInfo.GetCultureInfo("pt-BR"), out var v) ? v : (decimal?)null;
            lista = lista.Where(c => TextoDeExtrato.Normalizar(c.Descricao + " " + c.Contraparte).Contains(termo, StringComparison.Ordinal) || (valor is { } x && Math.Abs(c.Valor) == Math.Abs(x)));
        }
        else
        {
            lista = lista.Where(c => Math.Sign(c.Valor) == Math.Sign(linha.Valor));
        }

        return lista.OrderBy(c => Math.Abs(c.Valor - linha.Valor)).ThenBy(c => Math.Abs(c.Data.DayNumber - linha.Data.DayNumber)).Take(30).ToList();
    }

    public async Task<IReadOnlyList<ItemDeRegraAprendida>> ListarRegrasAsync(Guid contaFinanceiraId, CancellationToken ct = default)
    {
        ExigirVer();
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeConciliacao>().Where(r => r.ContaFinanceiraId == contaFinanceiraId).OrderByDescending(r => r.UltimoUsoEm), ct).ConfigureAwait(false);
        var (categorias, contrapartes) = await NomesAsync(regras.Select(r => r.CategoriaId), regras.Select(r => r.ContraparteId), ct).ConfigureAwait(false);
        return regras.Select(r => new ItemDeRegraAprendida(r.Id, r.Padrao, r.Sentido > 0 ? "Entrada" : "Saída", r.CategoriaId is { } c ? categorias.GetValueOrDefault(c) : null,
            r.ContraparteId is { } p ? contrapartes.GetValueOrDefault(p) : null, r.VezesUsada, r.UltimoUsoEm, r.Ativa)).ToList();
    }

    public Task<Resultado> DesativarRegraAsync(Guid regraId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Conciliar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<RegraDeConciliacao>().Where(x => x.Id == regraId), "Regra não encontrada.", null, ct).ConfigureAwait(false);
            r.Desativar();
            Auditar("conciliacao.regra.desativada", nameof(RegraDeConciliacao), r.Id, $"Regra aprendida desativada: {r.Padrao}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Peças internas ─────────────

    /// <summary>Nome do cadastro que recebe lançamento à vista do extrato sem contraparte informada.</summary>
    public const string NomeDaContraparteSemIdentificacao = "Sem identificação (extrato)";

    private Task<Guid?> IdDaContraparteSemIdentificacaoAsync(CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Outro && c.Nome == NomeDaContraparteSemIdentificacao).Select(c => (Guid?)c.Id), ct);

    /// <summary>O cadastro "Sem identificação (extrato)", criado na primeira vez (sem documento nem contato: não recebe cobrança).</summary>
    private async Task<Guid> ContraparteSemIdentificacaoAsync(CancellationToken ct)
    {
        if (await IdDaContraparteSemIdentificacaoAsync(ct).ConfigureAwait(false) is { } id)
        {
            return id;
        }

        var nova = Contraparte.Criar(TipoDeContraparte.Outro, NomeDaContraparteSemIdentificacao, null, Agora);
        nova.DefinirObservacao("Criado pela conciliação para lançamentos do extrato sem contraparte. Reclassifique quando souber de quem é.");
        Dados.Adicionar(nova);
        Auditar("contraparte.criada", nameof(Contraparte), nova.Id, $"Cadastro {NomeDaContraparteSemIdentificacao} criado pela conciliação");
        try
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return nova.Id;
        }
        catch (RegistroRepetidoException)
        {
            Dados.Descartar();
            return await IdDaContraparteSemIdentificacaoAsync(ct).ConfigureAwait(false) ?? throw new RegraVioladaException("Não consegui criar o cadastro sem identificação: tente de novo.");
        }
    }

    private async Task<ContaFinanceira> ContaDoExtratoAsync(Guid contaId, CancellationToken ct)
    {
        var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaId), "Conta não encontrada.", "conta", ct).ConfigureAwait(false);
        if (conta.Tipo == TipoDeContaFinanceira.CaixaFisico)
        {
            throw new RegraVioladaException("Caixa em espécie não tem extrato de banco: escolha uma conta bancária.", "conta");
        }

        return conta;
    }

    private async Task<PreviaDeExtrato> LerGuardadoAsync(string chave, string nome, FormatoDeExtrato formato, MapeamentoDePlanilha? mapeamento, CancellationToken ct)
    {
        var stream = await armazenamento.AbrirAsync(chave, ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("O arquivo do extrato não foi encontrado: escolha o arquivo de novo.", "arquivo");
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                return importador.Ler(stream, nome, formato, mapeamento);
            }
            catch (Exception e) when (e is FormatException or InvalidDataException or ArgumentException or System.Xml.XmlException or InvalidOperationException)
            {
                throw new RegraVioladaException($"Não consegui ler o arquivo \"{nome}\". Confira se é o extrato em {(formato == FormatoDeExtrato.Ofx ? "OFX" : "planilha")} exportado pelo banco.", "arquivo");
            }
        }
    }

    private async Task<(IReadOnlyList<string> Chaves, HashSet<string> Existentes)> ClassificarAsync(Guid contaId, PreviaDeExtrato previa, CancellationToken ct)
    {
        var chaves = LinhaDoExtrato.ChavesDe(previa.Linhas.Select(l => (l.Data, Dinheiro.Arredondar(l.Valor), l.Descricao, l.IdentificadorNoBanco, l.Documento)).ToList());
        var lista = chaves.Distinct().ToList();
        var existentes = (await Dados.ListarAsync(Dados.Ler<LinhaDoExtrato>().Where(l => l.ContaFinanceiraId == contaId && lista.Contains(l.ChaveDeDuplicidade)).Select(l => l.ChaveDeDuplicidade), ct).ConfigureAwait(false)).ToHashSet();
        return (chaves, existentes);
    }

    private async Task<LinhaDoExtrato> LinhaSemParAsync(Guid linhaId, CancellationToken ct)
    {
        var linha = await ObterAsync(Dados.Consultar<LinhaDoExtrato>().Where(l => l.Id == linhaId), "Linha do extrato não encontrada.", "linha", ct).ConfigureAwait(false);
        if (linha.Situacao != SituacaoDaLinhaDoExtrato.SemPar)
        {
            throw new RegraVioladaException("Esta linha já foi resolvida (conferida ou marcada como sem lançamento).", "linha");
        }

        return linha;
    }

    private async Task CasarAsync(LinhaDoExtrato linha, IReadOnlyList<Guid> movimentoIds, CancellationToken ct)
    {
        if (movimentoIds.Count == 0)
        {
            throw new RegraVioladaException("Escolha ao menos um lançamento.", "lancamentos");
        }

        var ids = movimentoIds.Distinct().ToList();
        var lista = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => ids.Contains(m.Id)), ct).ConfigureAwait(false);
        if (lista.Count != ids.Count || lista.Any(m => m.ContaFinanceiraId != linha.ContaFinanceiraId))
        {
            throw new RegraVioladaException("Algum lançamento escolhido não é desta conta.", "lancamentos");
        }

        var soma = lista.Sum(m => m.Valor);
        if (soma != linha.Valor)
        {
            throw new RegraVioladaException($"A soma dos lançamentos ({Moeda(soma)}) não bate com a linha do extrato ({Moeda(linha.Valor)}).", "lancamentos");
        }

        foreach (var m in lista)
        {
            m.Conciliar(linha.Id, Autor, Agora);
        }

        linha.MarcarConciliada(Autor, Agora);
        Auditar("conciliacao.confirmada", nameof(LinhaDoExtrato), linha.Id, $"Conciliado: {linha.Descricao}, {Moeda(linha.Valor)} em {linha.Data:dd/MM/yyyy} com {Plural.Contagem(lista.Count, "lançamento", "lançamentos")}");
    }

    private async Task AprenderAsync(LinhaDoExtrato linha, Guid? categoriaId, Guid? contraparteId, CancellationToken ct)
    {
        var padrao = TextoDeExtrato.Padrao(linha.Descricao);
        if (padrao.Length < 3 || (categoriaId is null && contraparteId is null))
        {
            return;
        }

        var sentido = linha.Valor >= 0 ? 1 : -1;
        var regra = await Dados.PrimeiroAsync(Dados.Consultar<RegraDeConciliacao>().Where(r => r.ContaFinanceiraId == linha.ContaFinanceiraId && r.Padrao == padrao && r.Sentido == sentido), ct).ConfigureAwait(false);
        if (regra is null)
        {
            Dados.Adicionar(RegraDeConciliacao.Aprender(linha.ContaFinanceiraId, linha.Descricao, linha.Valor, categoriaId, contraparteId, Agora));
        }
        else
        {
            regra.Reforcar(categoriaId, contraparteId, Agora);
        }
    }

    private async Task<List<LancamentoParaConciliar>> CandidatosAsync(Guid contaId, DateOnly de, DateOnly ate, CancellationToken ct)
    {
        var lista = await Dados.ListarAsync(
            Dados.Ler<Movimento>()
                .Where(m => m.ContaFinanceiraId == contaId && m.LinhaDoExtratoId == null && m.EstornadoPorId == null && m.EstornoDeId == null && m.Data >= de && m.Data <= ate)
                .Select(m => new
                {
                    m.Id,
                    m.Data,
                    m.Valor,
                    m.Descricao,
                    Contraparte = Dados.Ler<Contraparte>().Where(c => c.Id == m.ContraparteId).Select(c => c.Nome).FirstOrDefault(),
                }),
            ct).ConfigureAwait(false);
        return lista.Select(m => new LancamentoParaConciliar(m.Id, m.Data, m.Valor, m.Descricao, m.Contraparte)).ToList();
    }

    private async Task<(Dictionary<Guid, string> Categorias, Dictionary<Guid, string> Contrapartes)> NomesAsync(IEnumerable<Guid?> categorias, IEnumerable<Guid?> contrapartes, CancellationToken ct)
    {
        var idsCat = categorias.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var idsCon = contrapartes.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var cats = await Dados.ListarAsync(Dados.Ler<Categoria>().Where(c => idsCat.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var cons = await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => idsCon.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        return (cats.ToDictionary(c => c.Id, c => c.Nome), cons.ToDictionary(c => c.Id, c => c.Nome));
    }

    /// <summary>Monta a visão completa da conta (todas as linhas), com sugestões atribuídas sem repetir lançamento.</summary>
    private async Task<VisaoDaConciliacao> MontarAsync(Guid contaId, CancellationToken ct)
    {
        var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaId), "Conta não encontrada.", null, ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var tolerancia = config.ToleranciaDeDiasNaConciliacao;
        var ultimo = await Dados.PrimeiroAsync(Dados.Ler<ExtratoImportado>().Where(e => e.ContaFinanceiraId == contaId && e.LinhasNovas > 0).OrderByDescending(e => e.Fim).ThenByDescending(e => e.ImportadoEm), ct).ConfigureAwait(false);
        var importadoEm = await Dados.PrimeiroAsync(Dados.Ler<ExtratoImportado>().Where(e => e.ContaFinanceiraId == contaId).OrderByDescending(e => e.ImportadoEm).Select(e => (DateTimeOffset?)e.ImportadoEm), ct).ConfigureAwait(false);
        var linhas = await Dados.ListarAsync(Dados.Ler<LinhaDoExtrato>().Where(l => l.ContaFinanceiraId == contaId).OrderByDescending(l => l.Data).ThenBy(l => l.Descricao), ct).ConfigureAwait(false);
        var fim = ultimo?.Fim ?? (linhas.Count > 0 ? linhas.Max(l => l.Data) : Hoje);
        var primeira = linhas.Count > 0 ? linhas.Min(l => l.Data) : fim;

        var candidatos = await CandidatosAsync(contaId, primeira.AddDays(-tolerancia), Hoje, ct).ConfigureAwait(false);
        var casadosPorLinha = (await Dados.ListarAsync(
                Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == contaId && m.LinhaDoExtratoId != null)
                    .Select(m => new { Linha = m.LinhaDoExtratoId!.Value, m.Id, m.Data, m.Valor, m.Descricao, Contraparte = Dados.Ler<Contraparte>().Where(c => c.Id == m.ContraparteId).Select(c => c.Nome).FirstOrDefault() }),
                ct).ConfigureAwait(false))
            .GroupBy(m => m.Linha).ToDictionary(g => g.Key, g => g.Select(m => new LancamentoParaConciliar(m.Id, m.Data, m.Valor, m.Descricao, m.Contraparte)).ToList());

        // Sugestões: todas as combinações linha × lançamento; atribui da maior pontuação para a menor, sem repetir nenhum dos dois lados.
        var semPar = linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar).ToList();
        var porLinha = semPar.ToDictionary(l => l.Id, l => SugestorDeConciliacao.Sugerir(l.Valor, l.Data, l.Descricao,
            candidatos.Select(c => new CandidatoAPar(c.MovimentoId, c.Data, c.Valor, c.Descricao, c.Contraparte)), tolerancia));
        var atribuida = new Dictionary<Guid, SugestaoDePar>();
        var usados = new HashSet<Guid>();
        foreach (var (linhaId, sugestao) in porLinha.SelectMany(kv => kv.Value.Select(s => (kv.Key, s))).OrderByDescending(x => x.s.Pontos))
        {
            if (!atribuida.ContainsKey(linhaId) && usados.Add(sugestao.MovimentoId))
            {
                atribuida[linhaId] = sugestao;
            }
        }

        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeConciliacao>().Where(r => r.ContaFinanceiraId == contaId && r.Ativa).OrderByDescending(r => r.VezesUsada), ct).ConfigureAwait(false);
        var (nomesCat, nomesCon) = await NomesAsync(regras.Select(r => r.CategoriaId), regras.Select(r => r.ContraparteId), ct).ConfigureAwait(false);
        var porId = candidatos.ToDictionary(c => c.MovimentoId);
        var abertas = await ContasAbertasDasLinhasAsync(semPar.Where(l => !atribuida.ContainsKey(l.Id)).ToList(), tolerancia, ct).ConfigureAwait(false);
        var nascidas = await NascidasDasLinhasAsync(linhas.Where(l => l.Situacao == SituacaoDaLinhaDoExtrato.Conciliada).Select(l => l.Id).ToList(), ct).ConfigureAwait(false);
        var resultado = new List<LinhaDaConciliacao>();
        foreach (var l in linhas)
        {
            SugestaoNaLinha? melhor = null;
            var outras = 0;
            ClassificacaoSugerida? classificacao = null;
            if (l.Situacao == SituacaoDaLinhaDoExtrato.SemPar)
            {
                if (atribuida.TryGetValue(l.Id, out var s))
                {
                    melhor = new SugestaoNaLinha(porId[s.MovimentoId], s.Pontos, s.Motivo);
                    outras = porLinha[l.Id].Count(x => x.MovimentoId != s.MovimentoId && !usados.Contains(x.MovimentoId));
                }
                else if (regras.FirstOrDefault(r => r.Serve(l.Descricao, l.Valor)) is { } regra)
                {
                    classificacao = new ClassificacaoSugerida(regra.Id, regra.CategoriaId, regra.CategoriaId is { } c ? nomesCat.GetValueOrDefault(c) : null,
                        regra.ContraparteId, regra.ContraparteId is { } p ? nomesCon.GetValueOrDefault(p) : null, regra.VezesUsada);
                }
            }

            resultado.Add(new LinhaDaConciliacao(l.Id, l.Data, l.Descricao, l.Valor, l.Documento, l.Situacao, casadosPorLinha.GetValueOrDefault(l.Id) ?? [], melhor, outras, classificacao,
                l.ResolvidaPorNome, l.ResolvidaEm, l.MotivoIgnorada,
                abertas.GetValueOrDefault(l.Id), nascidas.GetValueOrDefault(l.Id)));
        }

        var soNoSistema = candidatos.Where(c => !usados.Contains(c.MovimentoId) && c.Data >= primeira && c.Data <= fim).OrderBy(c => c.Data).ToList();
        var saldoNoExtrato = ultimo?.SaldoFinal ?? linhas.Where(l => l.Data == fim && l.SaldoApos is not null).Select(l => l.SaldoApos).LastOrDefault();
        var saldoSistema = conta.SaldoInicial + await Dados.SomarAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == contaId && m.Data <= fim).Select(m => m.Valor), ct).ConfigureAwait(false);
        return new VisaoDaConciliacao(
            contaId,
            conta.Nome,
            linhas.Count > 0 ? primeira : null,
            linhas.Count > 0 ? fim : null,
            importadoEm,
            linhas.Count,
            linhas.Count(l => l.Situacao == SituacaoDaLinhaDoExtrato.Conciliada),
            resultado.Count(l => l.MelhorSugestao is not null),
            resultado.Count(l => l.Situacao == SituacaoDaLinhaDoExtrato.SemPar && l.MelhorSugestao is null),
            linhas.Count(l => l.Situacao == SituacaoDaLinhaDoExtrato.Ignorada),
            saldoNoExtrato,
            saldoSistema,
            saldoNoExtrato is { } se ? se - saldoSistema : null,
            resultado,
            soNoSistema,
            soNoSistema.Sum(c => c.Valor));
    }
}
