using CDML.Aplicacao.Financeiro.Particular;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v114 (dono, 05/12/2026: "a troca de atendimento/correção passa a valer a qualquer instante… correção de valor sem trava de contas
/// e afins"): o dinheiro da troca de FORMA (particular, convênio sem ANS, operadora ANS), em qualquer situação viva do atendimento.
/// Nunca recusa pelo estado da conta: acerta e mostra antes. Sem conta, cria; sem pagamento, vai ao valor novo; paga e o novo é maior,
/// fica a diferença a receber na mesma conta; paga e o novo é menor, diz quanto devolver (nada se devolve sozinho, o recibo fica); sem
/// preço na tabela nova, a tela pede o valor; conta parcelada, acertam-se as parcelas em aberto. Uma conta só, com a trilha.
/// </summary>
public sealed partial class ServicoDaTrocaDeAtendimento
{
    public const string OrigemDaTabela = "Troca de tabela";

    public const string OrigemDoConvenio = "Troca para convênio";

    /// <summary>A frase de quando falta o valor: a tabela (ou o atendimento) nova não tem preço e a tela precisa perguntar.</summary>
    public static string FraseDoValorQueFalta(string oQue) =>
        $"{oQue} não tem preço em Serviços e preços: informe o valor combinado, com o motivo.";

    private static void ConferirOValorInformado(decimal? valor)
    {
        if (valor is { } v && (v < 0 || !Dinheiro.TemDuasCasas(v)))
        {
            throw new RegraVioladaException("O valor fica em zero ou mais, com duas casas (zero é cortesia).", "valor");
        }
    }

    /// <summary>
    /// O ajuste manual ("Ajustar valor") que a conta carrega e que a ida ao valor novo desfaz. Nulo quando não há, ou quando o valor
    /// da conta não muda (preço igual, ou já paga e o novo é menor: a conta fica no que foi recebido e a prévia só diz o "devolver").
    /// </summary>
    private async Task<decimal?> AjusteDesfeitoAsync(Titulo titulo, decimal? novo, CancellationToken ct)
    {
        var pago = titulo.Parcelas.Sum(p => p.ValorBaixado);
        if ((novo is { } n ? Math.Max(n, pago) : pago) == titulo.ValorTotal && (novo is not null || pago > 0)) return null;
        var id = titulo.Id;
        var manual = await Dados.SomarAsync(Dados.Ler<AjusteDeValorDoTitulo>().Where(x => x.TituloId == id && x.Origem == OrigemDoAjuste).Select(x => x.Valor), ct).ConfigureAwait(false);
        return manual == 0 ? null : Math.Abs(manual);
    }

    /// <summary>
    /// O atendimento particular que troca de TABELA (particular ↔ convênio sem ANS, de um sem ANS para outro, ou que chega de uma
    /// operadora ANS). Com <paramref name="gravar"/>, chame DEPOIS de trocar a forma no agendamento e antes do salvar do ato (quem
    /// chama salva); sem ele é a prévia, e o agendamento pode estar ainda na forma antiga: o preço sai sempre de
    /// <paramref name="tabelaNova"/>, nunca do agendamento.
    /// </summary>
    /// <param name="tabelaNova">O convênio sem ANS da tabela nova; nulo: a tabela do particular.</param>
    /// <param name="nomeDaTabela">Para as frases: "A tabela do particular", ou o nome do convênio sem ANS.</param>
    /// <param name="valorInformado">O valor combinado quando a tabela nova não tem preço (com preço, não é usado).</param>
    internal async Task<PreviaDaTroca> AcertarATabelaAsync(Agendamento a, Guid? tabelaNova, string nomeDaTabela, string motivo, decimal? valorInformado, bool gravar,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        ConferirOValorInformado(valorInformado);
        var titulo = await TituloAsync(a.Id, gravar, ct).ConfigureAwait(false);
        var tipo = a.Tipo;
        var precos = await Dados.ListarAsync(Dados.Ler<PrecoDoParticular>().Where(p => p.Tipo == tipo), ct).ConfigureAwait(false);
        var preco = await ContaDoAgendamento.PrecoPeloCatalogoAsync(Dados, precos, a.Tipo, a.CodigoDoProcedimento, a.ProfissionalId, a.Data, a.TipoDeAtendimentoId, tabelaNova, ct)
            .ConfigureAwait(false);
        // Os itens primeiro: com preço da consulta, a soma dos procedimentos dela já é a da tabela nova; sem, o valor combinado é o todo.
        var itens = await ItensNaTabelaAsync(a, tabelaNova, nomeDaTabela, osDaConsulta: preco is not null, gravar, ct).ConfigureAwait(false);
        var novo = preco is null ? valorInformado : await ContaDoAgendamento.ValorDaTabelaAsync(Dados, a, preco, ct).ConfigureAwait(false) + itens.NaConsulta;
        var pago = titulo?.Parcelas.Sum(p => p.ValorBaixado) ?? 0m;
        var recebido = pago > 0m || await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false);
        var pacote = (await PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false))?.Nome;
        var pedeValor = novo is null && pacote is null;
        if (pedeValor && recebido)
        {
            // Já pago e sem preço na tabela nova: só segue com o valor que a tela perguntar.
            if (gravar) throw new RegraVioladaException(FraseDoValorQueFalta(nomeDaTabela), "valor");
            return new PreviaDaTroca(string.Empty, string.Empty, titulo?.ValorTotal, null, pago, 0m, 0m, false, FraseDoValorQueFalta(nomeDaTabela), null, PedeValor: true,
                Itens: itens.Linhas, DoExtra: await AplicarOsItensAsync(a, itens, titulo, motivo, gravar: false, ct).ConfigureAwait(false));
        }

        var desfeito = titulo is null ? null : await AjusteDesfeitoAsync(titulo, novo, ct).ConfigureAwait(false);
        var repasse = titulo is null || novo is null || novo == titulo.ValorTotal ? null : await AvisoDoRepasseFechadoAsync(a, ct).ConfigureAwait(false);
        PreviaDaTroca p;
        if (titulo is null)
        {
            // Sem conta (marcado sem preço, vinha pela guia, ou a conta foi cancelada à mão): entra pela tabela nova, uma só.
            var cobra = pacote is null && !recebido && novo is > 0m;
            var conta = gravar && cobra
                ? await ContaDoAgendamento.LancarPrevistaSemSalvarAsync(Dados, a, Autor, Agora, Trilha, ct, "na troca de tabela", preco is null ? valorInformado : novo, motivo,
                    liberarCancelada: true).ConfigureAwait(false)
                : null;
            var cobertura = pacote is not null ? $"Coberto pelo pacote {pacote}."
                : novo is null ? FraseDoValorQueFalta(nomeDaTabela)
                : gravar && cobra && conta is null ? "A conta a receber não foi lançada aqui (balcão sem configurar, mês fechado ou cadastro do paciente fora de uso): o balcão cobra."
                : null;
            p = new PreviaDaTroca(string.Empty, string.Empty, null, pacote is null ? novo : null, 0m, cobra ? novo ?? 0m : 0m, 0m, false, cobertura, null);
        }
        else
        {
            p = await AcertarAsync(a, titulo, novo, $"{OrigemDaTabela}: {motivo}", OrigemDaTabela, gravar, ct).ConfigureAwait(false);
            if (gravar && titulo.CanceladoEm is null)
            {
                // Também com o preço igual (o AcertarAsync só redescreve quando o valor muda): a conta passa a dizer a tabela nova.
                titulo.DefinirDescricao(ContaDoAgendamento.Referente(a, preco, await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false)),
                    titulo.Documento);
            }
        }

        var doExtra = await AplicarOsItensAsync(a, itens, titulo, motivo, gravar, ct).ConfigureAwait(false);
        return p with { PedeValor = pedeValor, AjusteDesfeito = desfeito, AvisoDoRepasse = repasse, Itens = itens.Linhas, DoExtra = doExtra, NaConsulta = itens.NaConsulta };
    }

    /// <summary>
    /// O atendimento particular que passa a ir por uma operadora ANS (pela guia). O recibo fica: a conta já recebida continua, no
    /// valor recebido, e a parte em aberto sai; a prévia diz quanto devolver (tudo o que foi recebido), e nada se devolve sozinho. Sem
    /// pagamento, a conta sai. A sessão de pacote que o atendimento gastou volta. Chame antes do salvar do ato (quem chama salva).
    /// </summary>
    internal async Task<PreviaDaTroca> AcertarParaConvenioAsync(Agendamento a, string motivo, bool gravar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(a);
        var porque = $"{OrigemDoConvenio}: {motivo}";
        var titulo = await TituloAsync(a.Id, gravar, ct).ConfigureAwait(false);
        // O repasse já fechado como particular: com regra em percentual, a devolução registrada no caixa já o abate (RepasseDaTroca);
        // com valor fixo (ou sem regra), nada o abateria, e o que foi repassado sai aqui, como ajuste no próximo repasse.
        var repassado = await RepasseDaTroca.RepassadoNoFechadoAsync(Dados, a.Id, ct).ConfigureAwait(false);
        var percentual = await RepasseDaTroca.RegraAsync(Dados, a, a.Tipo, a.CodigoDoProcedimento, a.TipoDeAtendimentoId, ct).ConfigureAwait(false) is { Tipo: TipoDeRepasse.Percentual };
        var repasse = repassado == 0 ? null
            : percentual ? await AvisoDoRepasseFechadoAsync(a, ct).ConfigureAwait(false)
            : await AjusteNoProximoRepasseAsync(a, -repassado, "de particular para convênio", gravar, ct).ConfigureAwait(false);
        var sessao = gravar ? await SessaoNoAtendimento.DevolverSemSalvarAsync(Dados, a.Id, porque, Autor, Agora, Trilha, ct).ConfigureAwait(false)
            : await PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false) is { SessaoJaBaixada: true };
        var daSessao = sessao ? " A sessão do pacote volta ao pacote." : string.Empty;
        if (titulo is null)
        {
            // Sem conta viva, o que entrou é o que o balcão recebeu (o líquido, sem os estornados): também se devolve.
            var noBalcao = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null)
                .Select(r => r.Valor - r.Desconto), ct).ConfigureAwait(false)).Sum();
            return noBalcao > 0
                ? new PreviaDaTroca(string.Empty, string.Empty, null, null, noBalcao, 0m, noBalcao, true, FraseDaDevolucao(noBalcao) + daSessao, null, repasse)
                : new PreviaDaTroca(string.Empty, string.Empty, null, null, 0m, 0m, 0m, true, $"Convênio: sem conta no balcão.{daSessao}", null, repasse);
        }

        var total = titulo.ValorTotal;
        var pago = titulo.Parcelas.Sum(p => p.ValorBaixado);
        if (pago == 0m)
        {
            if (gravar)
            {
                titulo.Cancelar(porque, Autor, Agora);
                titulo.LiberarChaveDeOrigem();
                Auditar("titulo.cancelado", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento cancelada: {titulo.Descricao}", porque);
            }

            return new PreviaDaTroca(string.Empty, string.Empty, total, null, 0m, 0m, 0m, true, $"A conta a receber de {Moeda(total)} sai: o convênio paga pela guia.{daSessao}", null, repasse);
        }

        if (gravar) await ServicoDasDevolucoesPendentes.MarcarSemSalvarAsync(Dados, titulo, a.Id, 0m, ct).ConfigureAwait(false);
        if (gravar && total > pago)
        {
            var competencia = await MesFechadoAsync(titulo.Competencia, ct).ConfigureAwait(false) ? Hoje : titulo.Competencia;
            foreach (var ajuste in titulo.ReduzirParaOValor(pago, Hoje, competencia, OrigemDoConvenio, a.Id, porque, Autor, Agora)) Dados.Adicionar(ajuste);
            Auditar("titulo.valor", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento: de {Moeda(total)} para {Moeda(pago)} (só o que já foi recebido)", porque);
        }

        return new PreviaDaTroca(string.Empty, string.Empty, total, null, pago, 0m, pago, true,
            FraseDaDevolucao(pago) + daSessao, null, repasse);
    }

    private static string FraseDaDevolucao(decimal pago) =>
        $"Já recebido {Moeda(pago)} como particular: devolver {Moeda(pago)} ao paciente. Nada foi devolvido sozinho e o recibo fica: registre a devolução no caixa.";

    /// <summary>
    /// O repasse já fechado do atendimento não se refaz na troca que só muda o valor: ele segue o dinheiro. A devolução registrada no
    /// caixa (ligada ao atendimento) abate o percentual no próximo repasse; a regra de valor fixo não muda com o valor. Só o aviso.
    /// </summary>
    private async Task<string?> AvisoDoRepasseFechadoAsync(Agendamento a, CancellationToken ct)
    {
        if (await RepasseDaTroca.RepassadoNoFechadoAsync(Dados, a.Id, ct).ConfigureAwait(false) == 0) return null;
        var profissional = await ContaDoAgendamento.NomeDoProfissionalAsync(Dados, a.ProfissionalId, ct).ConfigureAwait(false);
        return $"O repasse de {profissional} deste atendimento já foi fechado e não se refaz aqui: a devolução, quando registrada no caixa, abate o repasse do próximo mês.";
    }
}
