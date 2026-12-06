using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026: "o que faltou no dia a dia"): as correções do gerente (v114: uma permissão por tipo, <see cref="CorrecoesDoGerenteNaLinha.Permissao"/>),
/// todas com motivo obrigatório na trilha. Cada uma reaproveita a regra de sempre do ato (a falta desfeita, o concluir, a conta
/// alinhada): nada se apaga e nenhum efeito do ato normal fica de fora.
/// </summary>
public sealed partial class ServicoDoAtendimento
{
    public const string FraseDoRecursoDesligado = "As correções do gerente estão desligadas em Configuração › Recursos.";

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
        return ExecutarAsync(CorrecoesDoGerenteNaLinha.Permissao(correcao.Tipo), async () =>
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
                    // v114: a tela não oferece mais esta correção (é a ação "Trocar particular ou convênio" da linha). O caso fica para quem ainda
                    // chama pelo contrato antigo, e passa pelo mesmo caminho único (FormaAsync).
                    return (await FormaAsync(correcao.AgendamentoId, correcao.ConvenioId, motivo, gravar: true, ct).ConfigureAwait(false)).Feito ?? "Trocado.";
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
        var lista = await ExecutarAsync(PermissoesDaRecepcao.MarcarAtendidoForaDoSistema, async () =>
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
}
