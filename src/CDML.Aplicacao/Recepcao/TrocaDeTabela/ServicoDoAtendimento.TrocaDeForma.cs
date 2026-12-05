using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca passa a valer a qualquer instante, sem o chegou ou após o chegou"): a troca da FORMA do
/// atendimento (particular ↔ convênio sem ANS ↔ convênio com guia) num caminho só, para qualquer situação viva. Antes da chegada é
/// ato comum da recepção (sem motivo obrigatório); depois da chegada pede o motivo. A prévia e o ato passam pelas mesmas contas:
/// a tela mostra "de R$ X para R$ Y", o que falta receber e o que devolver ANTES de confirmar.
/// Ficam de trava: mês fechado, guia já criada e o que não é situação viva. Enquanto o acerto do Financeiro não entra, ficam também
/// (com a frase de sempre): repasse fechado, particular já pago indo para convênio com guia e tabela sem preço com pagamento.
/// </summary>
public sealed partial class ServicoDoAtendimento
{
    public const string AcaoDaFormaAntesDaChegada = "recepcao.forma-trocada";
    public const string AcaoDaFormaDepoisDaChegada = "recepcao.convenio-trocado-pelo-gerente";
    public const string MotivoDaSessaoNaTroca = "O atendimento passou para convênio: a sessão volta ao pacote";

    public Task<Resultado<PreviaDaForma>> PreverTrocaDeFormaAsync(Guid agendamentoId, Guid? convenioId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, () => FormaAsync(agendamentoId, convenioId, null, gravar: false, ct), ct);

    public Task<Resultado<PreviaDaForma>> TrocarFormaAsync(Guid agendamentoId, Guid? convenioId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.Agendar, () => FormaAsync(agendamentoId, convenioId, motivo, gravar: true, ct), ct);

    private async Task<PreviaDaForma> FormaAsync(Guid agendamentoId, Guid? convenioId, string? motivo, bool gravar, CancellationToken ct)
    {
        // A prévia lê sem rastrear e não mexe no agendamento: o valor novo sai da tabela escolhida; só o ato troca e grava.
        var a = await ObterAsync((gravar ? Dados.Consultar<Agendamento>() : Dados.Ler<Agendamento>()).Where(x => x.Id == agendamentoId),
            "Agendamento não encontrado: recarregue a tela.", null, ct).ConfigureAwait(false);
        var (convenioNovo, tabelaNova) = await ConvenioSemTiss.SepararAsync(Dados, convenioId, ct).ConfigureAwait(false);
        if (convenioNovo == a.ConvenioId && tabelaNova == a.TabelaDoConvenioId)
        {
            throw new RegraVioladaException("É a mesma forma de agora: escolha outra.", "convenio");
        }

        if (convenioId is { } novo)
        {
            await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == novo && c.Situacao == SituacaoDoConvenio.Ativo),
                "Este convênio não está ativo: escolha outro, ou particular.", "convenio", ct).ConfigureAwait(false);
        }

        a.ConferirTrocaDeForma(convenioNovo, tabelaNova);
        var antesDaChegada = a.Aberto;
        var porque = !gravar ? string.Empty : antesDaChegada ? MotivoAntesDaChegada(motivo) : MotivoDoGerente(motivo);
        if (await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == a.Data.Year && f.Mes == a.Data.Month && f.ReabertoEm == null), ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(ServicoDaTrocaDeAtendimento.FraseDoMesFechado(a.Data), "situacao");
        }

        if (await Dados.ExisteAsync(from item in Dados.Ler<ItemDaProducaoNoFechamento>()
                join f in Dados.Ler<FechamentoDeRepasse>() on item.FechamentoId equals f.Id
                where item.AgendamentoId == a.Id && item.EstornadoEm == null && f.EstornadoEm == null
                select item.Id, ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException("O repasse deste atendimento já foi fechado: estorne o fechamento em Repasses antes de trocar.", "situacao");
        }

        var eraParticular = a.ConvenioId is null;
        var ficaParticular = convenioNovo is null;
        var soATabela = eraParticular && ficaParticular;
        var conta = await ContaDeAgoraAsync(a.Id, ct).ConfigureAwait(false);
        if (eraParticular && !ficaParticular && conta.Recebido)
        {
            throw new RegraVioladaException("Este atendimento já tem recebimento: estorne no caixa antes de passar para convênio.", "convenio");
        }

        var pacote = await PacoteNaFormaNovaAsync(a, eraParticular, ficaParticular, ct).ConfigureAwait(false);
        var precoNovo = ficaParticular ? await ValorNaTabelaAsync(a, tabelaNova, ct).ConfigureAwait(false) : null;
        var de = await FormaDoAtendimentoAsync(a.ConvenioId ?? a.TabelaDoConvenioId, ct).ConfigureAwait(false);
        var para = await FormaDoAtendimentoAsync(convenioId, ct).ConfigureAwait(false);
        if (soATabela && precoNovo is null && conta.Recebido && pacote is null)
        {
            throw new RegraVioladaException(ServicoDaTrocaDeAtendimento.FraseSemPrecoComPagamento(tabelaNova is null ? "A tabela do particular" : para), "convenio");
        }

        if (soATabela && conta.Parcelas > 1 && precoNovo != conta.Total && pacote is null)
        {
            // A mesma recusa do acerto (ServicoDaTrocaDeAtendimento.AcertarAsync), dita já na prévia.
            throw new RegraVioladaException("Esta conta foi parcelada pelo financeiro: o valor se ajusta em Financeiro › Contas a receber.", "valor");
        }

        var previa = Previa(conta, new Destino(de, para, ficaParticular, precoNovo, pacote));
        if (!gravar) return previa;

        a.TrocarForma(convenioNovo, tabelaNova);
        string feito;
        if (soATabela)
        {
            // Coberto por pacote: a troca de tabela não muda a cobrança (o pacote cobre o particular em qualquer tabela).
            var previstaSemPagamento = antesDaChegada && !conta.Recebido;
            feito = pacote is not null ? previa.Aviso ?? string.Empty
                : previstaSemPagamento ? string.Empty
                : await new ServicoDaTrocaDeAtendimento(Dados, Usuario, Relogio, Calendario)
                    .AcertarATabelaSemSalvarAsync(a, tabelaNova is null ? "A tabela do particular" : para, porque, ct).ConfigureAwait(false);
            // Antes da chegada e sem pagamento: a regra da chegada (v92). A conta prevista acompanha a tabela nova, uma só.
            if (pacote is null && previstaSemPagamento) await ContaDoAgendamento.RefazerPrevistaAsync(Dados, a, Autor, Agora, Hoje, Trilha, ct).ConfigureAwait(false);
            var como = tabelaNova is null ? $"voltou ao particular (era pela tabela de {de})" : $"passou de {de} para a tabela de {para}";
            Auditar(antesDaChegada ? AcaoDaFormaAntesDaChegada : AcaoDaFormaDepoisDaChegada, nameof(Agendamento), a.Id,
                $"{Quando(antesDaChegada)}, o atendimento de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} {como}{(feito.Length == 0 ? null : $". {feito.TrimEnd('.')}")}", porque);
            if (pacote is null && previstaSemPagamento)
            {
                // A frase diz o que FICOU na conta, lida depois de gravar (a conta que não pôde mudar não vira "foi de X para Y").
                await Dados.SalvarAsync(ct).ConfigureAwait(false);
                feito = DaContaPrevista(conta.Total, (await ContaDeAgoraAsync(a.Id, ct).ConfigureAwait(false)).Total);
            }

            feito = $"{(tabelaNova is null ? "Voltou ao particular." : $"Passou para a tabela de {para}.")} {feito}";
        }
        else
        {
            var como = eraParticular ? "de particular para convênio" : ficaParticular ? "de convênio para particular" : "de um convênio para outro";
            Auditar(antesDaChegada ? AcaoDaFormaAntesDaChegada : AcaoDaFormaDepoisDaChegada, nameof(Agendamento), a.Id,
                $"{Quando(antesDaChegada)}, o atendimento de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} passou {como} ({de} → {para})", porque);
            feito = await TrocarComGuiaAsync(a, antesDaChegada, ficaParticular, porque, ct).ConfigureAwait(false);
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return previa with { Feito = feito };
    }

    private static string DaContaPrevista(decimal? antes, decimal? depois) =>
        depois is not { } valor ? "Sem conta a receber prevista: o balcão cobra pelo valor informado."
        : antes == valor ? $"A conta a receber continua em {Dinheiro.Formatar(valor)}."
        : antes is { } era ? $"A conta a receber foi de {Dinheiro.Formatar(era)} para {Dinheiro.Formatar(valor)}."
        : $"A conta a receber entrou por {Dinheiro.Formatar(valor)}.";

    /// <summary>
    /// O pacote que cobre o atendimento na forma nova, sem mexer no agendamento. Quem já é particular: a cobertura de agora. Quem sai
    /// do convênio com guia para o particular: o pacote ativo que cobriria (a regra de marcar, como na troca de atendimento da v100).
    /// </summary>
    private async Task<CoberturaNaTroca?> PacoteNaFormaNovaAsync(Agendamento a, bool eraParticular, bool ficaParticular, CancellationToken ct)
    {
        if (eraParticular)
        {
            return await PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false) is { } c ? new CoberturaNaTroca(c.Nome, c.SessaoJaBaixada, false) : null;
        }

        if (!ficaParticular) return null;
        var saldo = await PacoteQueCobre.ParaMarcarAsync(Dados, a.PacienteId, a.Tipo, a.CodigoDoProcedimento, a.Data > Hoje ? a.Data : Hoje, ct).ConfigureAwait(false);
        return saldo is null ? null : new CoberturaNaTroca(saldo.Nome, false, a.Situacao == SituacaoDoAgendamento.Atendido);
    }

    /// <summary>Entra ou sai o convênio com guia: no convênio não há conta no balcão; no particular, a conta entra pelo preço da tabela.</summary>
    private async Task<string> TrocarComGuiaAsync(Agendamento a, bool antesDaChegada, bool ficaParticular, string motivo, CancellationToken ct)
    {
        if (!ficaParticular)
        {
            // A sessão do pacote já baixada volta (convênio não gasta pacote); a conta prevista do particular, sem pagamento, sai.
            await SessaoNoAtendimento.DevolverSemSalvarAsync(Dados, a.Id, MotivoDaSessaoNaTroca, Autor, Agora, Trilha, ct).ConfigureAwait(false);
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
            return a.Situacao == SituacaoDoAgendamento.Atendido ? "Passou para convênio. A guia ficou pendente para o faturamento." : "Passou para convênio.";
        }

        Titulo? conta = null;
        if (antesDaChegada)
        {
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false);
        }
        else
        {
            conta = await ContaDoAgendamento.LancarNaCorrecaoSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, motivo, ct).ConfigureAwait(false);
            // Já atendido e coberto por pacote: a sessão sai agora, pela regra única (não sairia mais em nenhum outro ato).
            if (a.Situacao == SituacaoDoAgendamento.Atendido) await BaixarSessaoDoPacoteAsync(a, ct).ConfigureAwait(false);
        }

        return antesDaChegada ? "Passou para particular."
            : conta is null ? "Passou para particular. Sem preço na tabela (ou coberto por pacote): o balcão cobra pelo valor informado."
            : "Passou para particular. A conta a receber entrou pelo preço da tabela.";
    }

    private sealed record ContaDeAgora(decimal? Total, decimal Pago, bool Recebido, decimal? AjusteAMao, int Parcelas);

    private sealed record Destino(string De, string Para, bool Particular, decimal? Preco, CoberturaNaTroca? Pacote);

    /// <param name="GastaSessao">Sai do convênio já atendido: a sessão do pacote é usada no ato da troca.</param>
    private sealed record CoberturaNaTroca(string Nome, bool SessaoJaBaixada, bool GastaSessao);

    /// <summary>A conta viva do atendimento (a chave do balcão), o que já entrou e se o valor foi ajustado à mão ("Ajustar valor").</summary>
    private async Task<ContaDeAgora> ContaDeAgoraAsync(Guid agendamentoId, CancellationToken ct)
    {
        var chave = ServicoDoBalcao.ChaveDoAtendimento(agendamentoId);
        var parcelas = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null)
            .SelectMany(t => t.Parcelas.Select(p => new { TituloId = t.Id, p.Valor, p.ValorBaixado })), ct).ConfigureAwait(false);
        var noBalcao = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == agendamentoId && r.EstornadoEm == null)
            .Select(r => r.Valor - r.Desconto), ct).ConfigureAwait(false);
        // Sem conta viva, o que entrou é o que o balcão recebeu (o líquido).
        var pago = parcelas.Count > 0 ? parcelas.Sum(p => p.ValorBaixado) : noBalcao.Sum();
        decimal? total = parcelas.Count == 0 ? null : parcelas.Sum(p => p.Valor);
        var titulos = parcelas.Select(p => p.TituloId).Distinct().ToList();
        var ajustado = titulos.Count > 0 && await Dados.ExisteAsync(Dados.Ler<AjusteDeValorDoTitulo>()
            .Where(x => titulos.Contains(x.TituloId) && x.Origem == ServicoDaTrocaDeAtendimento.OrigemDoAjuste), ct).ConfigureAwait(false);
        return new ContaDeAgora(total, pago, pago != 0m || noBalcao.Count > 0, ajustado ? total : null, parcelas.Count);
    }

    /// <summary>O valor do atendimento na tabela escolhida (nula: a do particular), sem mexer no agendamento; nulo: sem preço.</summary>
    private async Task<decimal?> ValorNaTabelaAsync(Agendamento a, Guid? tabela, CancellationToken ct)
    {
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == a.Tipo), ct).ConfigureAwait(false);
        var preco = await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos, a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId, a.Data, a.TipoDeAtendimentoId, tabela, ct)
            .ConfigureAwait(false);
        return preco is null ? null : await ContaDoAgendamento.ValorDaTabelaAsync(Dados, a, preco, ct).ConfigureAwait(false);
    }

    private static PreviaDaForma Previa(ContaDeAgora conta, Destino d)
    {
        var avisos = new List<string>();
        if (!d.Particular)
        {
            if (d.Pacote is { SessaoJaBaixada: true } baixada) avisos.Add($"A sessão já usada do pacote {baixada.Nome} volta ao pacote.");

            avisos.Add(conta.Total is null ? "Convênio: sem conta no balcão, o atendimento vai pela guia."
                : "Convênio: a conta a receber do particular sai e o atendimento vai pela guia.");
            return new PreviaDaForma(d.De, d.Para, conta.Total, null, conta.Pago, 0m, conta.Pago, false, string.Join(" ", avisos));
        }

        if (d.Pacote is { } pacote)
        {
            return new PreviaDaForma(d.De, d.Para, conta.Total, null, conta.Pago, 0m, 0m, false, pacote.GastaSessao
                ? $"Coberto pelo pacote {pacote.Nome}: nada a cobrar no balcão. O atendimento já foi feito: uma sessão do pacote será usada agora."
                : $"Coberto pelo pacote {pacote.Nome}: nada a cobrar no balcão.");
        }

        if (conta.AjusteAMao is { } ajustado && d.Preco is { } tabela && tabela != ajustado)
        {
            avisos.Add($"O valor foi ajustado à mão para {Dinheiro.Formatar(ajustado)}: a troca põe no lugar o preço da tabela nova, {Dinheiro.Formatar(tabela)}.");
        }

        if (d.Preco is not { } valor)
        {
            avisos.Add(conta.Total is null ? "Sem preço nessa tabela: o balcão cobra pelo valor informado."
                : "Sem preço nessa tabela: a conta a receber sai e o balcão cobra pelo valor informado.");
            return new PreviaDaForma(d.De, d.Para, conta.Total, null, conta.Pago, 0m, 0m, true, string.Join(" ", avisos));
        }

        if (conta.Pago > valor) avisos.Add("Nada é devolvido sozinho: registre a devolução no caixa.");
        return new PreviaDaForma(d.De, d.Para, conta.Total, valor, conta.Pago, Math.Max(0m, valor - conta.Pago), Math.Max(0m, conta.Pago - valor), false,
            avisos.Count == 0 ? null : string.Join(" ", avisos));
    }

    private static string Quando(bool antesDaChegada) => antesDaChegada ? "Antes da chegada" : "Depois da chegada";

    private static string MotivoAntesDaChegada(string? motivo)
    {
        var m = (motivo ?? string.Empty).Trim();
        return m.Length == 0 ? "Troca da forma antes da chegada" : m.Length > 300 ? throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo") : m;
    }

    /// <summary>"particular" ou o nome do convênio (operadora ou sem ANS), para a frase da tela e da trilha.</summary>
    private async Task<string> FormaDoAtendimentoAsync(Guid? convenioId, CancellationToken ct)
    {
        if (convenioId is not { } id) return "particular";
        return await Dados.PrimeiroAsync(from c in Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == id)
            join p in Dados.Ler<CDML.Dominio.Cadastros.Contraparte>() on c.ContraparteId equals p.Id
            select p.Nome, ct).ConfigureAwait(false) ?? "outro convênio";
    }
}
