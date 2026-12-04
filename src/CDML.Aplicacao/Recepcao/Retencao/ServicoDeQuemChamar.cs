using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recepcao.Retencao;

public interface IQuemChamarDeVolta
{
    /// <summary>
    /// Recepcao.Retencao: quem está para convidar na regra, na ordem sugerida, com o porquê e a mensagem pronta. Só leitura: nada
    /// é enviado nem gravado. Com o recurso desligado, lista vazia.
    /// </summary>
    Task<ListaDeSugeridos> SugeridosAsync(Guid regraId, CancellationToken ct = default);
}

/// <summary>
/// v111, "Quem chamar de volta primeiro". Parte da MESMA lista da retenção (<see cref="IServicoDaRetencao.PainelAsync"/>: quem
/// cai na regra e está para convidar) e lê, em três idas ao banco para a lista inteira, o histórico administrativo de cada um: a
/// agenda (atendidos e faltas), o balcão (o que pagou) e o retorno pedido pelo profissional. A ordem e as frases são de
/// <see cref="RegraDeQuemChamar"/>. Nada clínico é lido (a recepção não lê prontuário).
/// </summary>
public sealed class ServicoDeQuemChamar(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IServicoDaRetencao retencao, IServicoDeRecursos? recursos = null)
    : ServicoDoFinanceiro(dados, usuario, relogio), IQuemChamarDeVolta
{
    /// <summary>Quantos a recepção vê por vez: a lista do dia, não a regra inteira.</summary>
    public const int Maximo = 30;

    public async Task<ListaDeSugeridos> SugeridosAsync(Guid regraId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRetencao.Trabalhar);
        var hoje = Hoje;
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaGestaoV111.QuemChamarDeVolta, ct).ConfigureAwait(false)) return ListaDeSugeridos.Vazia;
        var painel = await retencao.PainelAsync(regraId, null, ct).ConfigureAwait(false);
        if (painel.RegraId != regraId || painel.Regra is not { Vigente: true } regra) return ListaDeSugeridos.Vazia;
        var candidatos = painel.Pacientes.Where(p => p.Estado == EstadoNaRetencao.ParaConvidar)
            .Select(p => new Candidato(p.PacienteId, p.Paciente, p.Telefone, p.UltimoAtendimento, p.DiasSem, null)).ToList();
        candidatos.AddRange(await ComRetornoEmAtrasoAsync(regra, candidatos.Select(c => c.PacienteId).ToHashSet(), hoje, ct).ConfigureAwait(false));
        if (candidatos.Count == 0) return ListaDeSugeridos.Vazia;
        var ids = candidatos.Select(p => p.PacienteId).ToList();

        var agenda = (await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(a => ids.Contains(a.PacienteId) && (a.Situacao == SituacaoDoAgendamento.Atendido || a.Situacao == SituacaoDoAgendamento.Faltou))
                .Select(a => new { a.PacienteId, a.Data, a.Situacao }), ct).ConfigureAwait(false)).ToLookup(a => a.PacienteId);
        var pagos = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => ids.Contains(r.PacienteId) && r.EstornadoEm == null)
                .Select(r => new { r.PacienteId, r.Valor, r.Desconto }), ct).ConfigureAwait(false))
            .GroupBy(r => r.PacienteId).ToDictionary(g => g.Key, g => g.Sum(r => r.Valor - r.Desconto));
        var clinica = await ExecutorDaConfirmacaoPorWhatsApp.NomeDaClinicaAsync(Dados, ct).ConfigureAwait(false) ?? string.Empty;

        var historicos = candidatos.ToDictionary(p => p.PacienteId, p =>
        {
            var visitas = agenda[p.PacienteId].Where(a => a.Situacao == SituacaoDoAgendamento.Atendido).Select(a => a.Data).Distinct().OrderBy(d => d).ToList();
            var faltas = agenda[p.PacienteId].Count(a => a.Situacao == SituacaoDoAgendamento.Faltou);
            int? intervalo = visitas.Count >= 3 ? (visitas[^1].DayNumber - visitas[0].DayNumber) / (visitas.Count - 1) : null;
            return new HistoricoParaVoltar(p.DiasSem, Math.Max(1, visitas.Count), faltas, pagos.GetValueOrDefault(p.PacienteId), p.RetornoPedidoPara, intervalo);
        });
        var mediana = RegraDeQuemChamar.Mediana(historicos.Values.Select(h => h.ValorHistorico));
        // O corte vem por último, depois de todos os filtros e da ordem: o total é o de quem estava na ordem.
        return RegraDeQuemChamar.Cortar(RegraDeQuemChamar.Ordenar(candidatos.Select(p =>
        {
            var h = historicos[p.PacienteId];
            var situacao = RegraDeQuemChamar.Situacao(h);
            return new SugeridoParaVoltar(p.PacienteId, p.Nome, p.Telefone, p.DiasSem, RegraDeQuemChamar.Pontos(h, mediana), RegraDeQuemChamar.PorQue(h), situacao,
                RegraDeQuemChamar.Mensagem(situacao, RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(p.Nome), clinica), p.RetornoPedidoPara is null);
        })), Maximo);
    }

    private sealed record Candidato(Guid PacienteId, string Nome, string? Telefone, DateOnly UltimoAtendimento, int DiasSem, DateOnly? RetornoPedidoPara);

    /// <summary>
    /// Quem tem retorno pedido pelo profissional em atraso (a data pedida já passou, o retorno segue em aberto e não há horário
    /// marcado) e está sem vir há pelo menos o X da regra. A lista da regra não os traz (a porta deles é Recados e pendências ›
    /// Retornos), mas é quem mais vale chamar: entram só nos sugeridos, com o caminho para os Retornos. Só na regra simples
    /// ("sem voltar há X dias", sem filtro de profissional, tipo, idade ou pagamento): com filtro, não dá para dizer que caem nela.
    /// Quem pediu para não receber, o cadastro inativo e o mesclado ficam fora, como na lista.
    /// </summary>
    private async Task<List<Candidato>> ComRetornoEmAtrasoAsync(RegraDeRetencaoNaTela regra, HashSet<Guid> jaNaLista, DateOnly hoje, CancellationToken ct)
    {
        if (regra.Tipo != TipoDaRegraDeRetencao.SemVoltar || regra.ProfissionalId is not null || regra.Especialidade is not null || regra.TipoDeAtendimentoId is not null
            || regra.IdadeMinima is not null || regra.IdadeMaxima is not null || regra.Pagamento != PagamentoNaRetencao.Qualquer || regra.ConvenioId is not null)
        {
            return [];
        }

        // Retorno devido é de quem vê os Retornos (Recados e pendências): sem essa permissão, a retenção não os mostra por outro caminho.
        if (!Usuario.Pode(PermissoesDasPendencias.RetornosDevidos)) return [];

        // O retorno "em N dias": a data pedida é o prazo menos a folga (RetornoDevido.Pedir).
        var limite = hoje.AddDays(RetornoDevido.FolgaDoPedido);
        var retornos = (await Dados.ListarAsync(Dados.Ler<RetornoDevido>()
                .Where(r => r.Situacao == SituacaoDoRetorno.Aberto && r.Origem == OrigemDoRetorno.PedidoDoProfissional && r.Prazo < limite)
                .Select(r => new { r.PacienteId, r.Prazo }), ct).ConfigureAwait(false))
            .Where(r => !jaNaLista.Contains(r.PacienteId)).GroupBy(r => r.PacienteId).ToDictionary(g => g.Key, g => g.Max(r => r.Prazo).AddDays(-RetornoDevido.FolgaDoPedido));
        if (retornos.Count == 0) return [];
        var ids = retornos.Keys.ToList();
        var agenda = await Dados.ListarAsync(Dados.Ler<Agendamento>().Where(a => ids.Contains(a.PacienteId) && (a.Situacao == SituacaoDoAgendamento.Atendido
                || (a.Data >= hoje && (a.Situacao == SituacaoDoAgendamento.Agendado || a.Situacao == SituacaoDoAgendamento.Confirmado))))
            .Select(a => new { a.PacienteId, a.Data, a.Situacao }), ct).ConfigureAwait(false);
        var naoRecebem = (await Dados.ListarAsync(Dados.Ler<PreferenciaDeRetencao>().Where(p => ids.Contains(p.Id) && p.NaoRecebe).Select(p => p.Id), ct).ConfigureAwait(false)).ToHashSet();
        var fichas = (await Dados.ListarAsync(Dados.Ler<Paciente>().Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.NomeSocial, p.MescladoNoId }), ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id);
        var cadastros = await Dados.ListarAsync(Dados.Ler<CDML.Dominio.Cadastros.Contraparte>().Where(c => ids.Contains(c.Id) && c.Ativa).Select(c => new { c.Id, c.Nome, c.Telefone }), ct)
            .ConfigureAwait(false);
        var lista = new List<Candidato>();
        foreach (var c in cadastros)
        {
            var dele = agenda.Where(a => a.PacienteId == c.Id).ToList();
            var ficha = fichas.GetValueOrDefault(c.Id);
            if (naoRecebem.Contains(c.Id) || ficha?.MescladoNoId is not null || dele.Any(a => a.Situacao != SituacaoDoAgendamento.Atendido)) continue;
            if (dele.Count == 0) continue;
            var ultimo = dele.Max(a => a.Data);
            var dias = hoje.DayNumber - ultimo.DayNumber;
            if (dias < regra.Dias || retornos[c.Id] <= ultimo) continue;
            lista.Add(new Candidato(c.Id, Paciente.NomeParaChamar(c.Nome, ficha?.NomeSocial), c.Telefone, ultimo, dias, retornos[c.Id]));
        }

        return lista;
    }
}
