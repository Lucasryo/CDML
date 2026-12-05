using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"): as correções do gerente (<see cref="PermissoesDaRecepcao.CorrigirAtendimento"/>),
/// todas com motivo obrigatório na trilha. Cada uma reaproveita a regra de sempre do ato (a falta desfeita, o concluir, a conta
/// alinhada): nada se apaga e nenhum efeito do ato normal fica de fora.
/// </summary>
public sealed partial class ServicoDoAtendimento
{
    public const string FraseDoRecursoDesligado = "As correções do gerente estão desligadas em Configuração › Recursos.";

    public const string FraseDoPacote = "Este atendimento é de pacote: a troca mexeria na sessão. Cancele e marque de novo na forma certa, ou acerte o pacote em Pacotes.";

    private async Task ExigirRecursoLigadoAsync(CancellationToken ct)
    {
        if (!await CDML.Aplicacao.Recursos.RecursoNoMotor.LigadoAsync(recursos, CDML.Dominio.Recursos.RecursosDaClinica.CorrecoesDoGerente, ct).ConfigureAwait(false))
        {
            throw new RegraVioladaException(FraseDoRecursoDesligado);
        }
    }

    private static string MotivoDoGerente(string? motivo)
    {
        var m = (motivo ?? string.Empty).Trim();
        if (m.Length == 0)
        {
            throw new RegraVioladaException("Diga o motivo da correção: fica na trilha.", "motivo");
        }

        return m.Length > 300 ? throw new RegraVioladaException("O motivo passa de 300 caracteres: resuma.", "motivo") : m;
    }

    public Task<Resultado<string>> CorrigirAsync(CorrecaoDoGerente correcao, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(correcao);
        return ExecutarAsync(PermissoesDaRecepcao.CorrigirAtendimento, async () =>
        {
            await ExigirRecursoLigadoAsync(ct).ConfigureAwait(false);
            var motivo = MotivoDoGerente(correcao.Motivo);
            switch (correcao.Tipo)
            {
                case TipoDeCorrecao.DesfazerChegada:
                    return await DesfazerChegadaPeloGerenteAsync(correcao.AgendamentoId, motivo, ct).ConfigureAwait(false);
                case TipoDeCorrecao.DesfazerFalta:
                    var falta = await FaltaDesfeitaAsync(correcao.AgendamentoId, motivo, peloGerente: true, ct).ConfigureAwait(false);
                    return falta.Sobreposicao is { } s ? $"Falta desfeita. Atenção: {s}." : "Falta desfeita.";
                case TipoDeCorrecao.AtendidoForaDoSistema:
                    var concluido = await ConcluirAsync(correcao.AgendamentoId, primeiraVez: true, null, ct, motivo).ConfigureAwait(false);
                    return concluido.Guia == GuiaDoAtendimento.Pendente ? "Marcado como atendido. A guia ficou pendente para o faturamento."
                        : concluido.Guia == GuiaDoAtendimento.Enviada ? "Marcado como atendido. A guia foi para o faturamento." : "Marcado como atendido.";
                case TipoDeCorrecao.TrocarConvenio:
                    return await TrocarConvenioDepoisDaChegadaAsync(correcao.AgendamentoId, correcao.ConvenioId, motivo, ct).ConfigureAwait(false);
                case TipoDeCorrecao.DesfazerAtendido:
                    return await DesfazerAtendidoAsync(correcao.AgendamentoId, motivo, ct).ConfigureAwait(false);
                case TipoDeCorrecao.DesfazerRemarcacao:
                    return await DesfazerRemarcacaoAsync(correcao.AgendamentoId, motivo, ct).ConfigureAwait(false);
                case TipoDeCorrecao.DesfazerCancelamento:
                    return await DesfazerCancelamentoAsync(correcao.AgendamentoId, motivo, ct).ConfigureAwait(false);
                default:
                    throw new RegraVioladaException("Escolha o que corrigir.", "tipo");
            }
        }, ct);
    }

    public async Task<Resultado<DiaCorrigido>> CorrigirDiaAsync(Guid profissionalId, DateOnly dia, string? motivo, CancellationToken ct = default)
    {
        var lista = await ExecutarAsync(PermissoesDaRecepcao.CorrigirAtendimento, async () =>
        {
            await ExigirRecursoLigadoAsync(ct).ConfigureAwait(false);
            _ = MotivoDoGerente(motivo);
            if (dia > Hoje)
            {
                throw new RegraVioladaException($"{dia:dd/MM/yyyy} ainda não chegou: só se marca atendido o que já aconteceu.", "dia");
            }

            var ids = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => a.ProfissionalId == profissionalId && a.Data == dia
                    && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado || a.Situacao == SituacaoDoAgendamento.Chegou
                        || a.Situacao == SituacaoDoAgendamento.EmAtendimento))
                .OrderBy(a => a.Inicio).Select(a => new { a.Id, a.Inicio }), ct).ConfigureAwait(false);
            return ids.Count == 0
                ? throw new RegraVioladaException("Este profissional não tem ninguém para marcar como atendido neste dia.", "profissional")
                : ids.Select(x => (x.Id, x.Inicio)).ToList();
        }, ct).ConfigureAwait(false);
        if (!lista.Sucesso || lista.Valor is null)
        {
            return Resultado.Falha<DiaCorrigido>(lista.Mensagem ?? "Nada foi marcado.", lista.Campo, lista.Motivo ?? MotivoDaFalha.Regra);
        }

        // Um por um, cada um no salvamento dele (com a guia, o retorno e o pacote de cada): a recusa de um não trava os outros.
        var marcados = 0;
        var recusas = new List<string>();
        foreach (var (id, inicio) in lista.Valor)
        {
            var r = await CorrigirAsync(new CorrecaoDoGerente(TipoDeCorrecao.AtendidoForaDoSistema, id, motivo), ct).ConfigureAwait(false);
            if (r.Sucesso)
            {
                marcados++;
            }
            else
            {
                recusas.Add($"{inicio:HH\\:mm}: {r.Mensagem}");
            }
        }

        return Resultado.Ok(new DiaCorrigido(marcados, recusas));
    }

    private async Task<string> DesfazerChegadaPeloGerenteAsync(Guid agendamentoId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
        var registrada = a.ChegouEm?.ToOffset(Agora.Offset);
        var porQuem = a.ChegadaPorNome;
        a.DesfazerChegada(Autor, Agora, peloGerente: true);
        var volta = a.Situacao == SituacaoDoAgendamento.Confirmado ? "confirmado" : "agendado";
        Auditar("recepcao.chegada-desfeita-pelo-gerente", nameof(Agendamento), a.Id,
            $"Chegada desfeita fora do prazo (registrada em {registrada:dd/MM} às {registrada:HH\\:mm}{(porQuem is null ? null : $" por {porQuem}")}); o horário volta a {volta}", motivo);
        var recebido = await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return recebido ? "Chegada desfeita. O recebimento deste atendimento continua: se foi engano, estorne no caixa." : "Chegada desfeita.";
    }

    /// <summary>
    /// Convênio ↔ particular depois da chegada. Recusa com a guia criada (o domínio), com o mês ou o repasse fechados e, ao sair do
    /// particular, com dinheiro já recebido. A conta se alinha no mesmo salvar: uma conta só, ou nenhuma no convênio.
    /// v113.3: particular ↔ convênio sem ANS (e de um sem ANS para outro) é troca de TABELA do particular, aceita também com
    /// recebimento: a conta única vai ao preço da tabela nova pela regra da troca de atendimento
    /// (<see cref="ServicoDaTrocaDeAtendimento.AcertarATabelaSemSalvarAsync"/>); o recebimento e o caixa já lançados não mudam.
    /// </summary>
    private async Task<string> TrocarConvenioDepoisDaChegadaAsync(Guid agendamentoId, Guid? convenioId, string motivo, CancellationToken ct)
    {
        var a = await AgendamentoAsync(agendamentoId, ct).ConfigureAwait(false);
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

        // v111 (Qualidade): com pacote, a sessão não voltaria (para convênio) nem sairia (para particular já atendido). Recusa.
        if (await Dados.ExisteAsync(Dados.Ler<ConsumoDePacote>().Where(c => c.AgendamentoId == a.Id && c.DevolvidoEm == null), ct).ConfigureAwait(false)
            || await CDML.Aplicacao.Financeiro.Particular.PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false) is not null)
        {
            throw new RegraVioladaException(FraseDoPacote, "convenio");
        }

        var eraParticular = a.ConvenioId is null;
        // v113.3 (defeito da produção, 05/12/2026): particular ↔ convênio sem ANS (ou de um sem ANS para outro) continua particular e
        // só troca a TABELA de preço. Era recusado ("use Ajustar valor"), e o atendimento marcado na forma errada não se corrigia.
        var soATabela = eraParticular && convenioNovo is null;
        if (eraParticular && !soATabela)
        {
            var chave = ServicoDoBalcao.ChaveDoAtendimento(a.Id);
            var baixado = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null)
                .SelectMany(t => t.Parcelas).Select(p => p.ValorBaixado), ct).ConfigureAwait(false);
            if (baixado.Any(v => v != 0m) || await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Este atendimento já tem recebimento: estorne no caixa antes de passar para convênio.", "convenio");
            }
        }

        var de = await FormaDoAtendimentoAsync(a.ConvenioId ?? a.TabelaDoConvenioId, ct).ConfigureAwait(false);
        var para = await FormaDoAtendimentoAsync(convenioId, ct).ConfigureAwait(false);
        a.TrocarConvenioDepoisDaChegada(convenioNovo, tabelaNova);
        if (soATabela)
        {
            // A regra do dinheiro é a da troca de atendimento (v100), num lugar só: a conta única vai ao preço da tabela nova; já paga,
            // fica a diferença a receber ou a frase do "devolver" (nada se devolve sozinho); sem preço e já paga, recusa.
            var troca = new ServicoDaTrocaDeAtendimento(Dados, Usuario, Relogio, Calendario);
            var daConta = await troca.AcertarATabelaSemSalvarAsync(a, tabelaNova is null ? "A tabela do particular" : para, motivo, ct).ConfigureAwait(false);
            Auditar("recepcao.convenio-trocado-pelo-gerente", nameof(Agendamento), a.Id,
                $"Depois da chegada, o atendimento de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} {(tabelaNova is null ? $"voltou ao particular (era pela tabela de {de})" : $"passou de {de} para a tabela de {para}")}. {daConta.TrimEnd('.')}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return $"{(tabelaNova is null ? "Voltou ao particular." : $"Passou para a tabela de {para}.")} {daConta}";
        }

        var como = eraParticular ? "de particular para convênio" : convenioNovo is null ? "de convênio para particular" : "de um convênio para outro";
        Auditar("recepcao.convenio-trocado-pelo-gerente", nameof(Agendamento), a.Id, $"Depois da chegada, o atendimento de {a.Data:dd/MM/yyyy} às {a.Inicio:HH\\:mm} passou {como}", motivo);
        Titulo? conta = null;
        if (convenioNovo is not null)
        {
            await AlinharContaDoAtendimentoAsync(a, ct).ConfigureAwait(false); // a conta prevista do particular, sem pagamento, sai
        }
        else
        {
            conta = await ContaDoAgendamento.LancarNaCorrecaoSemSalvarAsync(Dados, a, Autor, Agora, Hoje, Trilha, motivo, ct).ConfigureAwait(false);
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return convenioNovo is not null
            ? a.Situacao == SituacaoDoAgendamento.Atendido ? "Passou para convênio. A guia ficou pendente para o faturamento." : "Passou para convênio."
            : conta is null ? "Passou para particular. Sem preço na tabela (ou coberto por pacote): o balcão cobra pelo valor informado." : "Passou para particular. A conta a receber entrou pelo preço da tabela.";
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
