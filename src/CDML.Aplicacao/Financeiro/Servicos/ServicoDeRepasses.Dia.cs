using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// O repasse do dia (docs/decisoes/financeiro-repasses.md, item 18): o particular atendido e pago num dia, fechado pelo MESMO motor
/// do mês (<see cref="MotorDoRepasseParticular.CalcularDoDia"/>). O mesmo atendimento nunca entra em dois fechamentos: as chaves já
/// fechadas (dia ou mês) ficam de fora do cálculo, e o banco recusa a chave repetida. As peças são as do mês (produção, sessões,
/// abatimentos, quem recebe (ServicoDeRepasses.QuemRecebe.cs), competência da conta, gravação e trilha); aqui só muda o recorte do dia. O lote do dia está em
/// ServicoDeRepasses.LoteDoDia.cs.
/// </summary>
public sealed partial class ServicoDeRepasses
{
    public async Task<ResumoDoDia> ResumirDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        ExigirVer();
        var vigentes = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.Dia == dia && f.EstornadoEm == null)
            .Select(f => new { f.ProfissionalId, f.Total }), ct).ConfigureAwait(false);
        var fechados = vigentes.GroupBy(f => f.ProfissionalId).ToDictionary(g => g.Key, g => (Total: g.Sum(f => f.Total), Quantos: g.Count()));
        var comMovimento = await ProfissionaisComMovimentoNoDiaAsync(dia, ct).ConfigureAwait(false);
        comMovimento.UnionWith(fechados.Keys);

        // Só quem teve particular, sessão ou fechamento no dia (não a equipe inteira): o cálculo de cada um é o mesmo do fechamento.
        var ids = comMovimento.ToList();
        var profissionais = ids.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => ids.Contains(p.Id)), ct).ConfigureAwait(false);
        var regras = ids.Count == 0 ? [] : await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => ids.Contains(r.ProfissionalId)), ct).ConfigureAwait(false);
        var desativados = await ComCadastroDesativadoAsync(ids, ct).ConfigureAwait(false);
        var linhas = new List<ProfissionalNoDia>();
        foreach (var p in profissionais)
        {
            var calculo = await CalcularDoDiaAsync(p.Id, dia, regras.Where(r => r.ProfissionalId == p.Id).ToList(), ct).ConfigureAwait(false);
            var (fechado, quantos) = fechados.GetValueOrDefault(p.Id);
            if (calculo.Producao.Count == 0 && calculo.ParticularDeFora.Count == 0 && quantos == 0)
            {
                continue;
            }

            var semValor = calculo.Total <= 0 && fechado == 0;
            linhas.Add(new ProfissionalNoDia(p.Id, p.Nome, null, calculo.Total, fechado, Atendimentos(calculo.Producao), quantos)
            {
                // v122 (R2-4): "Fechado" e "A fechar" também dizem o atendido do dia que ficou de fora (sem pagamento, sem regra).
                Motivo = calculo.Total > 0 && desativados.ContainsKey(p.Id) ? "cadastro para pagamento desativado"
                    : semValor ? PorQueSemValor(calculo) : calculo.ParticularDeFora.Count > 0 ? PorQueFicaFora(calculo) : null,
                MotivoPrincipal = semValor && calculo.ParticularDeFora.Count > 0 ? calculo.ParticularDeFora.Min(x => x.Motivo) : null,
            });
        }

        var aFechar = linhas.Where(l => l.AFechar > 0).ToList();
        return new ResumoDoDia(dia, aFechar.Sum(l => l.AFechar), linhas.Sum(l => l.Fechado), aFechar.Count, FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje),
            linhas.OrderBy(l => l.Situacao == SituacaoDoRepasse.SemValor).ThenBy(l => l.Nome, StringComparer.Create(PtBr, ignoreCase: true)).ToList());
    }

    public async Task<PreviaDoDia?> CalcularPreviaDoDiaAsync(Guid profissionalId, DateOnly dia, CancellationToken ct = default)
    {
        ExigirVer();
        var profissional = await Dados.PrimeiroAsync(Dados.Ler<ProfissionalDaClinica>().Where(p => p.Id == profissionalId), ct).ConfigureAwait(false);
        if (profissional is null)
        {
            return null;
        }

        var convenios = await NomesDosConveniosAsync(ct).ConfigureAwait(false);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissionalId), ct).ConfigureAwait(false);
        var doDia = await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == profissionalId && f.Dia == dia), ct).ConfigureAwait(false);
        var contas = await ContasDosRepassesAsync(doDia.Where(f => f.Vigente).Select(f => f.TituloId).ToList(), ct).ConfigureAwait(false);
        var fechamentos = FechamentosDoDia(doDia, contas);
        var (calculo, ajustes) = await CalcularDoDiaComAjustesAsync(profissional.Id, dia, regras, ct).ConfigureAwait(false);
        var impedimento = FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje)
            ?? (calculo.Total > 0 ? await CadastroDesativadoAsync(profissional, ct).ConfigureAwait(false) : calculo.Total < 0 ? FraseDiaNegativo : fechamentos.Count > 0 ? FraseTudoFechadoNoDia : FraseNadaAFecharNoDia);
        var categorias = await CategoriasParaPagarAsync(ct).ConfigureAwait(false);
        return new PreviaDoDia(profissional.Id, profissional.Nome, null, dia, RegraEmFrase(regras, convenios, dia, $"em {dia:dd/MM/yyyy}"),
            calculo.Producao.OrderBy(l => l.Data).ThenBy(l => l.Detalhe, StringComparer.Ordinal).ToList(), calculo.Total, ParticularDeFora(calculo.ParticularDeFora, "dia", profissional.Nome),
            impedimento, categorias, fechamentos, Estornados(doDia))
        {
            Correcoes = ajustes.Select(a => new CorrecaoDoDia(a.Id, a.ChaveDaLinha ?? string.Empty, a.ChaveDeOrigem, a.Valor, a.Motivo, a.CriadoPorNome, a.CriadoEm)).ToList(),
        };
    }

    public Task<Resultado<Guid>> FecharDiaAsync(PedidoDeFechamentoDoDia pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.FecharRepasses, async () => (await FecharDiaUmAsync(pedido, null, ct).ConfigureAwait(false)).FechamentoId, ct);

    /// <summary>Fechar o dia sem valor: nada atendido e pago no dia que ainda não tenha sido fechado.</summary>
    internal const string FraseNadaAFecharNoDia = "Não há valor de repasse a fechar neste dia.";

    /// <summary>O dia já foi fechado e nada entrou depois: o que for atendido e pago agora aparece como "a fechar".</summary>
    internal const string FraseTudoFechadoNoDia = "Não há valor de repasse a fechar neste dia: tudo já foi fechado. O que entrar depois aparece aqui como a fechar.";

    /// <summary>Estorno maior que o recebido no dia: não há conta a pagar negativa; o abatimento entra no fechamento do mês.</summary>
    internal const string FraseDiaNegativo = "O dia ficou negativo (estorno maior que o recebido) e entra no fechamento do mês.";

    /// <summary>
    /// v120: reabrir um fechamento que já teve item abatido num fechamento posterior (estorno, glosa ou médico corrigido) soltaria o
    /// original com o desconto valendo. Reabre-se o posterior antes (a frase diz qual: o mais recente primeiro).
    /// </summary>
    private async Task RecusarSeAbatidoDepoisAsync(FechamentoDeRepasse fechamento, CancellationToken ct)
    {
        var chaves = fechamento.Producao.Select(i => $"abate:{i.ChaveDeOrigem}")
            .Concat(fechamento.Itens.Where(i => i.Base == BaseDoRepasse.Faturado).Select(i => $"glosa:{i.GuiaId:N}").Distinct()).ToList();
        var id = fechamento.Id;
        var posteriores = chaves.Count == 0
            ? []
            : await Dados.ListarAsync(
                from item in Dados.Ler<ItemDaProducaoNoFechamento>()
                join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
                where chaves.Contains(item.ChaveDeOrigem) && item.EstornadoEm == null && f.EstornadoEm == null && f.Id != id
                select f.Id, ct).ConfigureAwait(false);
        posteriores.AddRange(await RepasseDaCorrecao.FechamentosQueAbateramAsync(Dados, fechamento, ct).ConfigureAwait(false));
        if (posteriores.Count == 0)
        {
            return;
        }

        var ultimo = (await Dados.ListarAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => posteriores.Contains(f.Id)).OrderByDescending(f => f.FechadoEm)
            .Select(f => new { f.Dia, f.Ano, f.Mes, f.FechadoPorNome, f.FechadoEm }), ct).ConfigureAwait(false))[0];
        var qual = ultimo.Dia is { } dia ? $"{dia:dd/MM/yyyy}" : GuardiaoDoPeriodo.NomeDoMes(ultimo.Ano, ultimo.Mes).ToLower(PtBr);
        // Quem e a hora, como na lista: dois fechamentos do mesmo dia têm a mesma data.
        var quando = ultimo.FechadoEm.ToOffset(DiaEmBrasilia.Deslocamento).ToString("dd/MM/yyyy 'às' HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        throw new RegraVioladaException($"Reabra antes o fechamento de {qual} feito por {ultimo.FechadoPorNome} em {quando}: ele descontou um atendimento deste.", "fechamento");
    }

    /// <summary>Dois fechamentos ao mesmo tempo com o mesmo atendimento: o banco aceita um só.</summary>
    internal const string FraseAtendimentoJaFechado = "Este atendimento já entrou em outro fechamento. Recarregue a tela e confira.";

    /// <summary>
    /// O fechamento do dia de UM profissional (o individual e o lote passam por aqui), com as mesmas peças do mês: quem recebe, a
    /// competência da conta, a gravação e a trilha (<see cref="GravarFechamentoAsync"/>). Pode haver mais de um fechamento do mesmo
    /// dia: o segundo leva só o que entrou depois. Dois envios ao mesmo tempo: o índice único da chave de origem dos itens recusa o
    /// segundo, e nada dele entra.
    /// </summary>
    /// <param name="valorDaPrevia">No lote: o total que a pessoa confirmou na prévia. Se o recálculo der outro valor, nada é gravado.</param>
    private async Task<(Guid FechamentoId, decimal Total)> FecharDiaUmAsync(PedidoDeFechamentoDoDia pedido, LoteEmCurso? lote, CancellationToken ct, decimal? valorDaPrevia = null)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        var dia = pedido.Dia;
        if (FechamentoDeRepasse.ImpedimentoDoDia(dia, Hoje) is { } cedo)
        {
            throw new RegraVioladaException(cedo, "dia");
        }

        var profissional = await ObterAsync(Dados.Consultar<ProfissionalDaClinica>().Where(p => p.Id == pedido.ProfissionalId), "Profissional não encontrado: recarregue a tela.", "profissional", ct).ConfigureAwait(false);
        var vencimento = ConferirVencimento(pedido.Vencimento);
        var regras = await Dados.ListarAsync(Dados.Ler<RegraDeRepasse>().Where(r => r.ProfissionalId == profissional.Id), ct).ConfigureAwait(false);
        var calculo = await CalcularDoDiaAsync(profissional.Id, dia, regras, ct).ConfigureAwait(false);
        if (calculo.Total < 0)
        {
            throw new RegraVioladaException(FraseDiaNegativo, "dia");
        }

        if (calculo.Total == 0)
        {
            var id = profissional.Id;
            var jaFechado = await Dados.ExisteAsync(Dados.Ler<FechamentoDeRepasse>().Where(f => f.ProfissionalId == id && f.Dia == dia && f.EstornadoEm == null), ct).ConfigureAwait(false);
            throw new RegraVioladaException(jaFechado ? FraseTudoFechadoNoDia : FraseNadaAFecharNoDia, "dia");
        }

        if (valorDaPrevia is { } confirmado && confirmado != calculo.Total)
        {
            throw new RegraVioladaException(PedidoDeFechamentoEmLote.FraseValorMudou, "profissionais");
        }

        await RecusarNaConferenciaAsync(calculo, ct).ConfigureAwait(false);   // issue #10: o bloqueio da conferência, de novo no servidor
        var (contraparteId, categoriaId) = await QuemRecebeECategoriaAsync(profissional, pedido.CategoriaId, ct).ConfigureAwait(false);
        var competencia = await CompetenciaDaContaAsync(dia.Year, dia.Month, "dia", ct).ConfigureAwait(false);
        var fechamento = FechamentoDeRepasse.FecharDia(profissional.Id, dia, calculo, contraparteId, Hoje, Autor, Agora);
        try
        {
            await GravarFechamentoAsync(fechamento, profissional.Nome, categoriaId, competencia, vencimento, $"Repasse do dia {dia:dd/MM/yyyy} · {profissional.Nome}",
                ChaveDoTituloDoDia(profissional.Id, dia, fechamento.Id), lote, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is RegistroRepetidoException or GravacaoConcorrenteException)
        {
            // Outro envio do mesmo dia gravou primeiro (duplo clique, duas pessoas): nada deste entrou.
            Dados.Descartar();
            throw new ConflitoDitoException(FraseAtendimentoJaFechado, e);
        }

        return (fechamento.Id, fechamento.Total);
    }

    /// <summary>
    /// O cálculo do dia de um profissional, pelo motor do mês: o particular cuja data de entrada é o dia e as sessões de pacote do
    /// dia, sem as chaves já fechadas (dia ou mês), mais o estorno de recebimento de linha já fechada (feito até o dia e ainda não
    /// abatido). Guia de convênio, glosa e ajuste do mês ficam no mês; a correção do dia (v121) entra aqui.
    /// </summary>
    private async Task<CalculoDeRepasse> CalcularDoDiaAsync(Guid profissionalId, DateOnly dia, IReadOnlyCollection<RegraDeRepasse> regras, CancellationToken ct) =>
        (await CalcularDoDiaComAjustesAsync(profissionalId, dia, regras, ct).ConfigureAwait(false)).Calculo;

    /// <summary>O cálculo do dia e as correções do dia que entram nele (ainda fora de fechamento).</summary>
    private async Task<(CalculoDeRepasse Calculo, List<AjusteDeRepasse> Ajustes)> CalcularDoDiaComAjustesAsync(Guid profissionalId, DateOnly dia,
        IReadOnlyCollection<RegraDeRepasse> regras, CancellationToken ct)
    {
        var fechadas = await ChavesFechadasAsync(profissionalId, ct).ConfigureAwait(false);
        var (producao, foraDoBalcao, deOutros) = await ProducaoParticularAsync(profissionalId, dia, dia, fechadas, soDoDia: true, ct).ConfigureAwait(false);
        var (sessoes, sessoesDeOutros) = await SessoesAsync(profissionalId, dia, dia, fechadas, ct).ConfigureAwait(false);
        var (linhas, deFora) = MotorDoRepasseParticular.CalcularDoDia(profissionalId, producao, sessoes, regras, dia);
        var abatimentos = await AbatimentosAsync(profissionalId, dia, fechadas, comGlosa: false, ct).ConfigureAwait(false);
        var ajustes = (await Dados.ListarAsync(Dados.Ler<AjusteDeRepasse>().Where(a => a.ProfissionalId == profissionalId && a.Dia == dia && a.CanceladoEm == null)
            .OrderBy(a => a.CriadoEm), ct).ConfigureAwait(false)).Where(a => !fechadas.ContainsKey(a.ChaveDeOrigem)).ToList();
        return (new CalculoDeRepasse([], [])
        {
            Producao = [.. linhas, .. abatimentos, .. ajustes.Select(a => a.ComoLinha())],
            ParticularDeFora = [.. deFora, .. foraDoBalcao.Where(f => f.Data == dia), .. deOutros, .. sessoesDeOutros],
        }, ajustes);
    }

    /// <summary>
    /// Quem tem algo no dia, numa leitura por origem: recebimento vivo do particular que pode entrar no dia (pago no dia, ou de
    /// atendimento no dia), atendido no dia sem pagamento, e sessão de pacote do dia.
    /// </summary>
    private async Task<HashSet<Guid>> ProfissionaisComMovimentoNoDiaAsync(DateOnly dia, CancellationToken ct)
    {
        var doBalcao = await Dados.ListarAsync(
            (from r in Dados.Ler<RecebimentoNoBalcao>()
             join a in Dados.Ler<Agendamento>() on r.AgendamentoId equals a.Id
             where a.ConvenioId == null && r.EstornadoEm == null && ((r.Data == dia && a.Data <= dia) || (a.Data == dia && r.Data <= dia))
             select a.ProfissionalId).Distinct(), ct).ConfigureAwait(false);
        var semPagamento = await Dados.ListarAsync(Dados.Ler<Agendamento>()
            .Where(a => a.ConvenioId == null && a.Data == dia && (a.Situacao == SituacaoDoAgendamento.Atendido || a.AtendidoEm != null))
            .Select(a => a.ProfissionalId).Distinct(), ct).ConfigureAwait(false);
        var sessoes = await pacotes.RealizadasAsync(dia, dia, null, ct).ConfigureAwait(false);
        return [.. doBalcao, .. semPagamento, .. sessoes.Where(s => s.PacotePago).Select(s => s.ProfissionalId)];
    }

    /// <summary>Por que o dia de um profissional está sem valor, curto, para a linha da lista.</summary>
    private static string PorQueSemValor(CalculoDeRepasse calculo)
    {
        if (calculo.Total < 0)
        {
            return "estorno maior que o recebido";
        }

        var motivos = PorQueFicaFora(calculo);
        return motivos.Length == 0 ? "o repasse calculado é zero" : motivos;
    }

    /// <summary>O que ficou de fora do dia, por motivo, curto: "1 sem regra de repasse · 1 sem pagamento no balcão".</summary>
    private static string PorQueFicaFora(CalculoDeRepasse calculo) =>
        string.Join(" · ", calculo.ParticularDeFora.GroupBy(x => x.Motivo).OrderBy(g => g.Key).Select(g => g.Key switch
        {
            MotivoDoParticularDeFora.SemRegra => $"{Atendimentos(g)} sem regra de repasse",
            MotivoDoParticularDeFora.AguardandoPagamento => $"{Atendimentos(g)} sem pagamento no balcão",
            MotivoDoParticularDeFora.AguardandoAtendimento => $"{Atendimentos(g)} {Plural.Palavra(Atendimentos(g), "pago", "pagos")} sem atendimento",
            _ => $"{Atendimentos(g)} no repasse de outro profissional",
        }));

    /// <summary>Atendimentos (particular, um por atendimento) e sessões que entram: a mesma contagem da lista do mês.</summary>
    private static int Atendimentos(IReadOnlyList<LinhaDaProducao> producao) =>
        producao.Where(l => l.Origem == OrigemDaProducao.Particular).Select(l => l.AgendamentoId).Distinct().Count()
        + producao.Count(l => l.Origem == OrigemDaProducao.SessaoDePacote);
}
