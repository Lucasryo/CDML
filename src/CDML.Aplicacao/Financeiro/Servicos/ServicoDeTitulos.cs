using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

public sealed class ServicoDeTitulos(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeTitulos
{
    /// <summary>Teto de multa por atraso em relação de consumo (paciente): CDC, art. 52, § 1º.</summary>
    public const decimal MultaMaximaDoConsumidor = 2m;

    public Task<Resultado<Guid>> LancarAsync(NovoTitulo titulo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(titulo);
            var chave = titulo.ChaveDeIdempotencia is { } g ? $"tela:{g:N}" : null;
            if (chave is not null && await IdPelaChaveAsync(chave, ct).ConfigureAwait(false) is { } existente)
            {
                return existente;
            }

            if (titulo.Parcelas is null || titulo.Parcelas.Count == 0)
            {
                throw new RegraVioladaException("Informe ao menos uma parcela.", "parcelas");
            }

            await ValidarCadastrosAsync(titulo.Natureza, titulo.ContraparteId, titulo.CategoriaId, titulo.Rateio, ct).ConfigureAwait(false);
            await ConferirPeriodoAsync(titulo.Competencia, "competencia", ct).ConfigureAwait(false);
            if (titulo.Natureza == NaturezaDoTitulo.Receber && titulo.MultaPercentual > MultaMaximaDoConsumidor
                && await Dados.ExisteAsync(Dados.Ler<Contraparte>().Where(c => c.Id == titulo.ContraparteId && c.Tipo == TipoDeContraparte.Paciente), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Multa de atraso cobrada de paciente vai até 2% (Código de Defesa do Consumidor, art. 52).", "multa");
            }

            var planejadas = titulo.Parcelas.Select(p => new ParcelaPlanejada(p.Valor, p.Vencimento, calendario.ProximoDiaUtil(p.Vencimento))).ToList();
            var novo = Titulo.Criar(titulo.Natureza, titulo.ContraparteId, titulo.Descricao, titulo.Documento, titulo.CategoriaId, titulo.Competencia, planejadas, titulo.Rateio,
                new Encargos(titulo.MultaPercentual, titulo.JurosAoMesPercentual), OrigemDoTitulo.Manual, Autor, Agora, chave);
            if (!string.IsNullOrWhiteSpace(titulo.LinhaDigitavel))
            {
                novo.DefinirLinhaDigitavel(LeitorDeBoleto.Ler(titulo.LinhaDigitavel, Hoje).LinhaDigitavel);
            }

            novo.DefinirObservacao(titulo.Observacao);
            Dados.Adicionar(novo);
            Auditar("titulo.lancado", nameof(Titulo), novo.Id,
                $"{(novo.Natureza == NaturezaDoTitulo.Receber ? "Conta a receber" : "Conta a pagar")} lançada: {novo.Descricao}, {Moeda(novo.ValorTotal)} em {Plural.Contagem(novo.Parcelas.Count, "parcela", "parcelas")}");
            try
            {
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
            }
            catch (RegistroRepetidoException) when (chave is not null)
            {
                Dados.Descartar();
                return await IdPelaChaveAsync(chave, ct).ConfigureAwait(false) ?? throw new RegraVioladaException("Não consegui confirmar o lançamento: recarregue a lista e confira.");
            }

            return novo.Id;
        }, ct);

    public SimulacaoDeParcelas SimularParcelas(decimal total, int quantidade, DateOnly primeiroVencimento, int intervaloEmMeses = 1)
    {
        if (quantidade < 1 || quantidade > Titulo.MaximoDeParcelas)
        {
            return new SimulacaoDeParcelas([], 0, 0, $"Escolha de 1 a {Titulo.MaximoDeParcelas} parcelas.");
        }

        if (total <= 0 || !Dinheiro.TemDuasCasas(total))
        {
            return new SimulacaoDeParcelas([], 0, 0, "Informe o valor total (maior que zero, duas casas).");
        }

        var valores = Dinheiro.Dividir(total, quantidade);
        var parcelas = new List<ParcelaSimulada>(quantidade);
        for (var i = 0; i < quantidade; i++)
        {
            var combinado = primeiroVencimento.AddMonths(i * Math.Max(1, intervaloEmMeses));
            var util = calendario.ProximoDiaUtil(combinado);
            parcelas.Add(new ParcelaSimulada(i + 1, combinado, util, valores[i], util != combinado));
        }

        var diferenca = quantidade > 1 ? valores[0] - valores[1] : 0m;
        var avisos = new List<string>();
        if (diferenca != 0)
        {
            avisos.Add($"Diferença de arredondamento ({Moeda(diferenca)}) somada à primeira parcela.");
        }

        if (parcelas.Any(p => p.AjustadaParaDiaUtil))
        {
            avisos.Add("Vencimento em fim de semana ou feriado foi para o próximo dia útil.");
        }

        return new SimulacaoDeParcelas(parcelas, valores.Sum(), diferenca, avisos.Count == 0 ? null : string.Join(' ', avisos));
    }

    public Resultado<LeituraDeBoleto> LerBoleto(string linhaDigitavel)
    {
        try
        {
            var b = LeitorDeBoleto.Ler(linhaDigitavel, Hoje);
            return Resultado.Ok(new LeituraDeBoleto(b.Tipo, b.LinhaDigitavel, b.CodigoDoBanco, b.NomeDoBanco, b.Valor, b.Vencimento, b.Segmento, b.Observacao));
        }
        catch (RegraVioladaException e)
        {
            return Resultado.Falha<LeituraDeBoleto>(e.Message, e.Campo);
        }
    }

    public Task<Resultado> AlterarAsync(Guid tituloId, AlteracaoDeTitulo alteracao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(alteracao);
            var t = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Id == tituloId), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            await ConferirPeriodoAsync(t.Competencia, "competencia", ct).ConfigureAwait(false);
            await ValidarCadastrosAsync(t.Natureza, t.ContraparteId, alteracao.CategoriaId, alteracao.Rateio, ct).ConfigureAwait(false);
            t.DefinirDescricao(alteracao.Descricao, alteracao.Documento);
            t.Reclassificar(alteracao.CategoriaId, alteracao.Rateio);
            t.DefinirObservacao(alteracao.Observacao);
            Auditar("titulo.alterado", nameof(Titulo), t.Id, $"Conta alterada: {t.Descricao}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> AlterarVencimentoAsync(Guid parcelaId, DateOnly novoVencimento, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            if (string.IsNullOrWhiteSpace(motivo))
            {
                throw new RegraVioladaException("Diga o motivo da mudança de vencimento.", "motivo");
            }

            var t = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Parcelas.Any(p => p.Id == parcelaId)), "Parcela não encontrada.", null, ct).ConfigureAwait(false);
            if (t.Cancelado)
            {
                throw new RegraVioladaException("Este título está cancelado.", "titulo");
            }

            var parcela = t.ObterParcela(parcelaId);
            var antes = parcela.Vencimento;
            parcela.AlterarVencimento(novoVencimento, calendario.ProximoDiaUtil(novoVencimento));
            Auditar("parcela.vencimento", nameof(Titulo), t.Id, $"Vencimento da parcela {parcela.Numero} de {antes:dd/MM/yyyy} para {parcela.Vencimento:dd/MM/yyyy} · {t.Descricao}", motivo.Trim());
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid tituloId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.CancelarDocumentos, async () =>
        {
            var t = await ObterAsync(Dados.Consultar<Titulo>().Where(x => x.Id == tituloId), "Conta não encontrada.", null, ct).ConfigureAwait(false);
            if (await ServicoDeRepasses.EhContaDeRepasseVigenteAsync(Dados, t.Id, ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Esta conta nasceu do fechamento de um repasse: reabra o mês em Repasses, e a conta é cancelada junto.", "titulo");
            }

            await ConferirPeriodoAsync(t.Competencia, "competencia", ct).ConfigureAwait(false);
            t.Cancelar(motivo, Autor, Agora);
            Auditar("titulo.cancelado", nameof(Titulo), t.Id, $"Conta cancelada: {t.Descricao}, {Moeda(t.ValorTotal)}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    private Task<Guid?> IdPelaChaveAsync(string chave, CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave).Select(t => (Guid?)t.Id), ct);

    private async Task ValidarCadastrosAsync(NaturezaDoTitulo natureza, Guid contraparteId, Guid categoriaId, IReadOnlyList<ParteDoRateio>? rateio, CancellationToken ct)
    {
        await ValidacaoDeCadastros.ConferirAsync(Dados, natureza, contraparteId, categoriaId, rateio, ct).ConfigureAwait(false);
    }
}

/// <summary>Conferências de cadastro comuns a título, recorrência e lançamento à vista.</summary>
internal static class ValidacaoDeCadastros
{
    public static async Task ConferirAsync(IDadosDoFinanceiro dados, NaturezaDoTitulo natureza, Guid contraparteId, Guid categoriaId, IReadOnlyList<ParteDoRateio>? rateio, CancellationToken ct,
        Contraparte? aindaNaoSalva = null)
    {
        var contraparte = aindaNaoSalva ?? await dados.PrimeiroAsync(dados.Ler<Contraparte>().Where(c => c.Id == contraparteId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException(natureza == NaturezaDoTitulo.Receber ? "Escolha de quem receber (o cadastro não foi encontrado)." : "Escolha a quem pagar (o cadastro não foi encontrado).", "contraparte");
        if (!contraparte.Ativa)
        {
            throw new RegraVioladaException($"O cadastro de {contraparte.Nome} está desativado: reative-o ou escolha outro.", "contraparte");
        }

        var categoria = await dados.PrimeiroAsync(dados.Ler<Categoria>().Where(c => c.Id == categoriaId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("Escolha a categoria do plano de contas.", "categoria");
        categoria.ConferirLancamento(natureza == NaturezaDoTitulo.Receber ? NaturezaDaCategoria.Receita : NaturezaDaCategoria.Despesa);
        if (rateio is { Count: > 0 })
        {
            var ids = rateio.Select(r => r.CentroDeCustoId).Distinct().ToList();
            var ativos = await dados.ContarAsync(dados.Ler<CentroDeCusto>().Where(c => ids.Contains(c.Id) && c.Ativo), ct).ConfigureAwait(false);
            if (ativos != ids.Count)
            {
                throw new RegraVioladaException("Um centro de custo do rateio não existe ou está desativado.", "rateio");
            }
        }
    }
}
