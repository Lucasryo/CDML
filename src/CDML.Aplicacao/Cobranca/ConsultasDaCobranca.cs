using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>Uma faixa de atraso, como o gestor configurou (padrão: 1 a 5, 6 a 15, 16 a 30, 31 a 60, acima de 60 dias).</summary>
public sealed record FaixaDeAtraso(string Nome, int DeDias, int? AteDias, int Devedores, int Parcelas, decimal Valor);

/// <summary>Uma linha da inadimplência por devedor.</summary>
/// <param name="PausadaAte">Pausa em vigor (promessa ou pedido), quando houver.</param>
/// <param name="PediuParaNaoReceber">Opt-out registrado na régua ou no cadastro: a equipe cobra pessoalmente.</param>
public sealed record DevedorInadimplente(
    Guid DevedorId,
    string Nome,
    OrigemDoTitulo Origem,
    int Parcelas,
    decimal Valor,
    int MaiorAtrasoEmDias,
    string Faixa,
    DateOnly VencimentoMaisAntigo,
    DateOnly? PausadaAte,
    string? MotivoDaPausa,
    bool PediuParaNaoReceber,
    DateOnly? UltimoContato,
    string? UltimoContatoCanal,
    ProximaEtapaPrevista ProximaEtapa);

/// <summary>
/// O próximo passo da régua para um devedor, se ninguém pagar: etapa, canal e dia; ou, quando não há,
/// o motivo (régua desligada, pausa, limite, nenhuma etapa à frente).
/// </summary>
public sealed record ProximaEtapaPrevista(DateOnly? Dia, string? Etapa, CanalDeCobranca? Canal, string? Motivo)
{
    public bool Existe => Dia is not null;
}

/// <summary>A inadimplência: o que venceu e não foi pago, por faixa de atraso e por devedor.</summary>
public sealed record PainelDeInadimplencia(
    DateOnly Hoje,
    decimal Total,
    int Devedores,
    IReadOnlyList<FaixaDeAtraso> Faixas,
    IReadOnlyList<DevedorInadimplente> PorDevedor);

/// <summary>Um envio que a régua faria num dos próximos dias, se ninguém pagar nem pausar antes.</summary>
public sealed record EnvioPrevisto(
    DateOnly Dia,
    Guid DevedorId,
    string Nome,
    OrigemDoTitulo Origem,
    CanalDeCobranca Canal,
    string Etapa,
    int Parcelas,
    decimal Valor,
    string? Observacao);

/// <summary>A simulação dos próximos dias: o que sairia e o que ficaria de fora (e por quê).</summary>
public sealed record SimulacaoDosProximosDias(
    bool ReguaLigada,
    IReadOnlyList<EnvioPrevisto> Envios,
    IReadOnlyList<ParcelaNaoCobradaPrevista> ForaDaRegua);

public sealed record ParcelaNaoCobradaPrevista(DateOnly Dia, Guid DevedorId, string Nome, string Motivo);

public sealed record TentativaVisao(DateTimeOffset Em, DesfechoDaTentativa? Desfecho, string? Mensagem);

/// <summary>Um envio no histórico, com o texto exatamente como saiu.</summary>
public sealed record EnvioVisao(
    Guid Id,
    DateOnly Dia,
    DateTimeOffset CriadoEm,
    Guid DevedorId,
    string Nome,
    CanalDeCobranca Canal,
    string Etapa,
    bool Manual,
    SituacaoDoEnvio Situacao,
    string SituacaoRotulo,
    decimal Valor,
    int Parcelas,
    int DiasEmAtraso,
    string? Destino,
    string Assunto,
    string Texto,
    string TextoCurto,
    string? LinkWhatsApp,
    string? MotivoDoDesvio,
    string? ConcluidoPor,
    DateTimeOffset? ConcluidoEm,
    string? Observacao,
    IReadOnlyList<TentativaVisao> Tentativas);

public sealed record PausaVisao(Guid Id, string Motivo, DateOnly Ate, string Observacao, string RegistradaPor, DateTimeOffset RegistradaEm, bool EmVigor, DateTimeOffset? EncerradaEm);

/// <summary>Tudo da régua sobre um devedor: envios, pausas e o pedido para não receber mensagens.</summary>
public sealed record HistoricoDoDevedor(
    Guid DevedorId,
    IReadOnlyList<EnvioVisao> Envios,
    IReadOnlyList<PausaVisao> Pausas,
    bool PediuParaNaoReceber,
    DateTimeOffset? PediuEm);

/// <summary>Uma tarefa de WhatsApp na lista da equipe: clicar no link, mandar e marcar.</summary>
/// <param name="Link">wa.me com o telefone do cadastro e a mensagem pronta. Nulo quando o telefone é inválido.</param>
public sealed record TarefaDeWhatsApp(
    Guid EnvioId,
    Guid DevedorId,
    string Nome,
    string? Telefone,
    string? Link,
    string Mensagem,
    decimal Valor,
    int DiasEmAtraso,
    string Etapa,
    DateOnly Dia,
    string? Observacao);

/// <summary>Um aviso interno aberto no painel (convênio, tarefa manual, promessa vencida, etapa de ligar).</summary>
public sealed record AvisoDeCobranca(
    Guid EnvioId,
    Guid DevedorId,
    string Nome,
    OrigemDoTitulo Origem,
    string Titulo,
    string Texto,
    decimal Valor,
    DateOnly Dia);

/// <summary>E-mails que não saíram: não configurado, gravado em arquivo (homologação), recusado ou sem confirmação.</summary>
/// <param name="EntregaDeVerdade">Falso no modo Arquivo: reenviar não faria nada sair ao paciente.</param>
public sealed record EmailsComProblema(
    bool EmailConfigurado,
    int NaoConfigurados,
    IReadOnlyList<EnvioVisao> Recusados,
    IReadOnlyList<EnvioVisao> SemConfirmacao,
    int GravadosEmArquivo = 0,
    bool EntregaDeVerdade = true);

/// <summary>Quanto foi pago depois de cada etapa (o pagamento conta para a última etapa enviada antes dele).</summary>
public sealed record EficaciaDaEtapa(
    string Etapa,
    int? Dias,
    int Envios,
    int ParcelasCobradas,
    int ParcelasPagasDepois,
    decimal ValorCobrado,
    decimal ValorRecebidoDepois,
    decimal PercentualPago);

/// <summary>As leituras das telas da régua. Nada aqui grava, exceto a criação da régua padrão na primeira vez.</summary>
public sealed class ConsultasDaCobranca(
    IRepositorioDaCobranca repositorio,
    ILeituraDeTitulosParaCobranca titulos,
    IDadosDaClinicaParaCobranca dadosDaClinica,
    IEnvioDeEmail email,
    ICalendarioDeDiasUteis calendario,
    IRelogio relogio,
    IFaixasDeAtrasoDaClinica? faixasDaClinica = null,
    IModoDoEmail? modoDoEmail = null)
{
    /// <summary>
    /// Inadimplência de hoje por faixa e por devedor. <paramref name="origem"/> nula traz particular e
    /// convênio. <paramref name="faixas"/> nulo usa as faixas configuradas pelo gestor (ou o padrão).
    /// </summary>
    public async Task<PainelDeInadimplencia> InadimplenciaAsync(OrigemDoTitulo? origem = OrigemDoTitulo.Particular, FaixasDeAtraso? faixas = null, CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        var definicao = faixas ?? (faixasDaClinica is null ? FaixasDeAtraso.Padrao : await faixasDaClinica.ObterAsync(ct));
        var vencidas = (await titulos.ParcelasEmAbertoAsync(hoje.AddDays(-1), ct))
            .Where(p => p.Situacao == SituacaoDaParcela.EmAberto && p.SaldoEmAberto > 0 && (origem is null || p.Origem == origem))
            .Select(p => (Parcela: p, Atraso: PlanejadorDaRegua.DiasEmAtraso(p, hoje, calendario.EhDiaUtil)))
            .Where(x => x.Atraso > 0)
            .ToList();

        var pausas = await repositorio.PausasEmVigorAsync(hoje, ct);
        var recusas = await repositorio.DevedoresComRecusaAsync(ct);
        var ultimos = (await repositorio.EnviosDoPeriodoAsync(hoje.AddDays(-180), hoje, ct))
            .Where(e => e.Situacao is SituacaoDoEnvio.Enviado or SituacaoDoEnvio.FeitoPelaEquipe)
            .GroupBy(e => e.DevedorId)
            .ToDictionary(g => g.Key, g => g.MaxBy(e => e.CriadoEm)!);

        var porFaixa = definicao.Faixas.Select(f =>
        {
            var naFaixa = vencidas.Where(x => f.Contem(x.Atraso)).ToList();
            return new FaixaDeAtraso(f.Nome, f.DeDias, f.AteDias, naFaixa.Select(x => x.Parcela.DevedorId).Distinct().Count(), naFaixa.Count, naFaixa.Sum(x => x.Parcela.SaldoEmAberto));
        }).ToList();

        var simulacao = await SimularAsync(DiasParaAProximaEtapa, ct);
        var porDevedor = vencidas
            .GroupBy(x => (x.Parcela.DevedorId, x.Parcela.Origem))
            .Select(g =>
            {
                var maior = g.Max(x => x.Atraso);
                var pausa = pausas.Where(p => p.DevedorId == g.Key.DevedorId && p.AtivaEm(hoje)).MaxBy(p => p.Ate);
                ultimos.TryGetValue(g.Key.DevedorId, out var ultimo);
                return new DevedorInadimplente(
                    g.Key.DevedorId,
                    g.First().Parcela.NomeDoDevedor,
                    g.Key.Origem,
                    g.Count(),
                    g.Sum(x => x.Parcela.SaldoEmAberto),
                    maior,
                    definicao.FaixaDe(maior).Nome,
                    g.Min(x => x.Parcela.Vencimento),
                    pausa?.Ate,
                    pausa is null ? null : RotulosDaCobranca.Motivo(pausa.Motivo),
                    recusas.Contains(g.Key.DevedorId) || g.Any(x => x.Parcela.PediuParaNaoReceber),
                    ultimo?.DiaDeReferencia,
                    ultimo is null ? null : RotulosDaCobranca.Canal(ultimo.Canal),
                    ProximaEtapa(g.Key.DevedorId, pausa, simulacao));
            })
            .OrderByDescending(d => d.Valor)
            .ThenByDescending(d => d.MaiorAtrasoEmDias)
            .ToList();

        return new PainelDeInadimplencia(hoje, vencidas.Sum(x => x.Parcela.SaldoEmAberto), porDevedor.Count, porFaixa, porDevedor);
    }

    /// <summary>
    /// Simula os próximos <paramref name="dias"/> dias com a régua atual, supondo que ninguém pague
    /// nem pause: quem receberia o quê, por qual canal. Mostra também quem ficaria de fora e por quê.
    /// Com a régua desligada, simula como se estivesse ligada (para o gestor ver antes de ligar).
    /// </summary>
    public async Task<SimulacaoDosProximosDias> ProximosEnviosAsync(int dias = 7, CancellationToken ct = default)
    {
        var simulacao = await SimularAsync(Math.Clamp(dias, 1, 31), ct);
        return new SimulacaoDosProximosDias(simulacao.ReguaLigada, simulacao.Envios, simulacao.ForaDaRegua);
    }

    /// <summary>Até onde a inadimplência procura a próxima etapa de cada devedor.</summary>
    public const int DiasParaAProximaEtapa = 60;

    private async Task<SimulacaoDosProximosDias> SimularAsync(int dias, CancellationToken ct)
    {
        var hoje = relogio.Hoje;
        var regua = await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct);
        var parcelas = await titulos.ParcelasEmAbertoAsync(hoje.AddDays(dias - 1 + regua.MaiorAntecedenciaEmDias), ct);
        var marcas = new HashSet<MarcaDeEtapa>(await repositorio.MarcasDasParcelasAsync(parcelas.Select(p => p.ParcelaId).ToList(), ct));
        var pausas = await repositorio.PausasEmVigorAsync(hoje, ct);
        var recusas = await repositorio.DevedoresComRecusaAsync(ct);
        var mensagens = (await repositorio.MensagensAoPacienteAsync(hoje.AddDays(-6), hoje, ct)).ToList();

        // A simulação não pode mexer na régua de verdade: liga numa cópia lógica.
        var reguaSimulada = regua.Ligada ? regua : CopiaLigada(regua);
        var avisadas = new HashSet<Guid>();
        var envios = new List<EnvioPrevisto>();
        var fora = new List<ParcelaNaoCobradaPrevista>();
        for (var i = 0; i < dias; i++)
        {
            var dia = hoje.AddDays(i);
            var pausasDoDia = pausas.Where(p => !avisadas.Contains(p.Id)).ToList();
            var plano = PlanejadorDaRegua.Planejar(new EntradaDoPlanejador(
                dia, reguaSimulada, parcelas, pausasDoDia, recusas, marcas,
                mensagens, calendario.EhDiaUtil));
            foreach (var e in plano.Envios)
            {
                if (e.Canal != CanalDeCobranca.AvisoInterno)
                {
                    mensagens.Add(new MensagemAoPaciente(e.DevedorId, dia));
                }

                envios.Add(new EnvioPrevisto(dia, e.DevedorId, e.NomeDoDevedor, e.Origem, e.Canal,
                    e.PausaId is not null ? "Promessa vencida" : e.Etapa?.Nome ?? string.Empty, e.Itens.Count, e.Valor, e.MotivoDoDesvio));
                foreach (var item in e.Itens.Where(x => x.EtapaId is not null))
                {
                    marcas.Add(new MarcaDeEtapa(item.Parcela.ParcelaId, item.EtapaId!.Value));
                }

                if (e.PausaId is { } pausaId)
                {
                    avisadas.Add(pausaId);
                }
            }

            fora.AddRange(plano.NaoCobradas.Select(n => new ParcelaNaoCobradaPrevista(dia, n.DevedorId, n.NomeDoDevedor, n.Motivo)));
        }

        return new SimulacaoDosProximosDias(regua.Ligada, envios, fora.DistinctBy(f => (f.Dia, f.DevedorId, f.Motivo)).ToList());
    }

    public async Task<HistoricoDoDevedor> HistoricoDoDevedorAsync(Guid devedorId, CancellationToken ct = default)
    {
        var hoje = relogio.Hoje;
        var envios = (await repositorio.EnviosDoDevedorAsync(devedorId, ct)).OrderByDescending(e => e.CriadoEm).Select(Visao).ToList();
        var pausas = (await repositorio.PausasDoDevedorAsync(devedorId, ct))
            .OrderByDescending(p => p.RegistradaEm)
            .Select(p => new PausaVisao(p.Id, RotulosDaCobranca.Motivo(p.Motivo), p.Ate, p.Observacao, p.RegistradaPorNome, p.RegistradaEm, p.AtivaEm(hoje), p.EncerradaEm))
            .ToList();
        var recusa = await repositorio.RecusaAtivaAsync(devedorId, ct);
        return new HistoricoDoDevedor(devedorId, envios, pausas, recusa is not null, recusa?.RegistradaEm);
    }

    public async Task<IReadOnlyList<TarefaDeWhatsApp>> TarefasDeWhatsAppPendentesAsync(CancellationToken ct = default) =>
        (await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.AguardandoEquipe, CanalDeCobranca.TarefaWhatsApp, 500, ct))
            .OrderBy(e => e.DiaDeReferencia)
            .ThenByDescending(e => e.Itens.Select(i => i.DiasEmAtraso).DefaultIfEmpty(0).Max())
            .Select(e => new TarefaDeWhatsApp(
                e.Id, e.DevedorId, e.NomeDoDevedor, e.Destino, e.LinkWhatsApp, e.TextoCurto, e.Valor,
                e.Itens.Select(i => i.DiasEmAtraso).DefaultIfEmpty(0).Max(), e.NomeDaEtapa, e.DiaDeReferencia, e.MotivoDoDesvio))
            .ToList();

    public async Task<IReadOnlyList<AvisoDeCobranca>> AvisosAbertosAsync(CancellationToken ct = default) =>
        (await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.AvisoAberto, CanalDeCobranca.AvisoInterno, 500, ct))
            .OrderBy(e => e.DiaDeReferencia)
            .Select(e => new AvisoDeCobranca(e.Id, e.DevedorId, e.NomeDoDevedor, e.Origem, e.Assunto, e.Texto, e.Valor, e.DiaDeReferencia))
            .ToList();

    public async Task<EmailsComProblema> EmailsComProblemaAsync(CancellationToken ct = default)
    {
        var naoConfigurados = await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.NaoConfigurado, CanalDeCobranca.Email, 1000, ct);
        var recusados = await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.Recusado, CanalDeCobranca.Email, 200, ct);
        var semConfirmacao = await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.NaoSeSabe, CanalDeCobranca.Email, 200, ct);
        var gravados = await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.GravadoEmArquivo, CanalDeCobranca.Email, 1000, ct);
        return new EmailsComProblema(email.Configurado, naoConfigurados.Count, recusados.Select(Visao).ToList(), semConfirmacao.Select(Visao).ToList(),
            gravados.Count, modoDoEmail is not { EntregaDeVerdade: false });
    }

    /// <summary>
    /// Eficácia por etapa no período: das parcelas cobradas, quantas foram pagas depois. O pagamento
    /// conta para a última etapa que saiu antes dele. Só conta envio que de fato falou com alguém.
    /// </summary>
    public async Task<IReadOnlyList<EficaciaDaEtapa>> EficaciaAsync(DateOnly de, DateOnly ate, CancellationToken ct = default)
    {
        var envios = (await repositorio.EnviosDoPeriodoAsync(de, ate, ct))
            .Where(e => e.Origem == OrigemDoTitulo.Particular
                && e.Situacao is SituacaoDoEnvio.Enviado or SituacaoDoEnvio.FeitoPelaEquipe or SituacaoDoEnvio.AvisoResolvido)
            .ToList();
        var situacoes = (await titulos.SituacaoDasParcelasAsync(envios.SelectMany(e => e.Itens.Select(i => i.ParcelaId)).Distinct().ToList(), ct))
            .ToDictionary(s => s.ParcelaId);

        // Para cada parcela paga, a última etapa enviada até o dia do pagamento leva o crédito.
        var credito = new Dictionary<(Guid EnvioId, Guid ParcelaId), decimal>();
        foreach (var porParcela in envios.SelectMany(e => e.Itens.Select(i => (Envio: e, Item: i))).GroupBy(x => x.Item.ParcelaId))
        {
            if (!situacoes.TryGetValue(porParcela.Key, out var s) || s.QuitadaEm is null || s.Situacao != SituacaoDaParcela.Paga)
            {
                continue;
            }

            var ultimo = porParcela.Where(x => x.Envio.DiaDeReferencia <= s.QuitadaEm).MaxBy(x => x.Envio.CriadoEm);
            if (ultimo.Envio is not null)
            {
                credito[(ultimo.Envio.Id, porParcela.Key)] = s.ValorRecebido > 0 ? s.ValorRecebido : ultimo.Item.Valor;
            }
        }

        return envios
            .GroupBy(e => (Nome: e.Manual ? "Envio manual" : e.NomeDaEtapa, e.DiasDaEtapa, e.Manual))
            .Select(g =>
            {
                var itens = g.SelectMany(e => e.Itens.Select(i => (Envio: e, Item: i))).ToList();
                var pagas = itens.Where(x => credito.ContainsKey((x.Envio.Id, x.Item.ParcelaId))).ToList();
                var cobrado = itens.Sum(x => x.Item.Valor);
                var recebido = pagas.Sum(x => credito[(x.Envio.Id, x.Item.ParcelaId)]);
                return new EficaciaDaEtapa(
                    g.Key.Nome,
                    g.Key.Manual ? null : g.Key.DiasDaEtapa,
                    g.Count(),
                    itens.Count,
                    pagas.Count,
                    cobrado,
                    recebido,
                    itens.Count == 0 ? 0 : Math.Round(100m * pagas.Count / itens.Count, 1, MidpointRounding.AwayFromZero));
            })
            .OrderBy(e => e.Dias ?? int.MaxValue)
            .ToList();
    }

    public async Task<ReguaVisao> ReguaAsync(CancellationToken ct = default) =>
        ConfiguracaoDaRegua.Visao(await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct), email.Configurado, await dadosDaClinica.ObterAsync(ct),
            email.Configurado && modoDoEmail is { EntregaDeVerdade: false });

    public async Task<IReadOnlyList<RegistroDaTrilhaDeCobranca>> TrilhaAsync(Guid? alvoId = null, int maximo = 200, CancellationToken ct = default) =>
        await repositorio.TrilhaAsync(alvoId, maximo, ct);

    private static ProximaEtapaPrevista ProximaEtapa(Guid devedorId, PausaDaCobranca? pausa, SimulacaoDosProximosDias simulacao)
    {
        if (!simulacao.ReguaLigada)
        {
            return new ProximaEtapaPrevista(null, null, null, "A régua está desligada.");
        }

        var proximo = simulacao.Envios.FirstOrDefault(e => e.DevedorId == devedorId);
        if (proximo is not null)
        {
            return new ProximaEtapaPrevista(proximo.Dia, proximo.Etapa, proximo.Canal, proximo.Observacao);
        }

        if (pausa is not null)
        {
            return new ProximaEtapaPrevista(null, null, null, $"{RotulosDaCobranca.Motivo(pausa.Motivo)}: régua pausada até {ValoresDaMensagem.Data(pausa.Ate)}.");
        }

        var fora = simulacao.ForaDaRegua.FirstOrDefault(f => f.DevedorId == devedorId);
        return new ProximaEtapaPrevista(null, null, null,
            fora?.Motivo ?? $"Nenhuma etapa da régua nos próximos {DiasParaAProximaEtapa} dias. Para cobrar agora, use o envio manual.");
    }

    internal static EnvioVisao Visao(EnvioDeCobranca e) => new(
        e.Id, e.DiaDeReferencia, e.CriadoEm, e.DevedorId, e.NomeDoDevedor, e.Canal, e.NomeDaEtapa, e.Manual, e.Situacao,
        RotulosDaCobranca.Situacao(e.Situacao), e.Valor, e.Itens.Count, e.Itens.Select(i => i.DiasEmAtraso).DefaultIfEmpty(0).Max(),
        e.Destino, e.Assunto, e.Texto, e.TextoCurto, e.LinkWhatsApp, e.MotivoDoDesvio, e.ConcluidoPorNome, e.ConcluidoEm, e.Observacao,
        e.Tentativas.Select(t => new TentativaVisao(t.Em, t.Desfecho, t.Mensagem)).ToList());

    private static Regua CopiaLigada(Regua original)
    {
        var copia = new Regua(original.Id, original.Nome);
        copia.DefinirHorario(original.InicioDoEnvio, original.FimDoEnvio);
        copia.DefinirTolerancia(original.ToleranciaEmDias);
        copia.DefinirMaximoPorSemana(original.MaximoPorSemana);
        foreach (var e in original.Etapas)
        {
            copia.AdicionarEtapa(e.Id, e.Nome, e.DiasEmRelacaoAoVencimento, e.Canal, e.Modelo);
            copia.LigarEtapa(e.Id, e.Ligada);
        }

        copia.Ligar();
        return copia;
    }
}
