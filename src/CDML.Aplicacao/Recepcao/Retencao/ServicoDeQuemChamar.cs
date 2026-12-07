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
/// agenda (atendidos e faltas) e o balcão (o que pagou). A ordem e as frases são de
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
        if (!await RecursoNoMotor.LigadoAsync(recursos, RecursosDaGestaoV111.QuemChamarDeVolta, ct).ConfigureAwait(false)) return ListaDeSugeridos.Vazia;
        var painel = await retencao.PainelAsync(regraId, null, ct).ConfigureAwait(false);
        if (painel.RegraId != regraId || painel.Regra is not { Vigente: true }) return ListaDeSugeridos.Vazia;
        var candidatos = painel.Pacientes.Where(p => p.Estado == EstadoNaRetencao.ParaConvidar)
            .Select(p => new Candidato(p.PacienteId, p.Paciente, p.Telefone, p.UltimoAtendimento, p.DiasSem)).ToList();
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
            return new HistoricoParaVoltar(p.DiasSem, Math.Max(1, visitas.Count), faltas, pagos.GetValueOrDefault(p.PacienteId), intervalo);
        });
        var mediana = RegraDeQuemChamar.Mediana(historicos.Values.Select(h => h.ValorHistorico));
        // O corte vem por último, depois de todos os filtros e da ordem: o total é o de quem estava na ordem.
        return RegraDeQuemChamar.Cortar(RegraDeQuemChamar.Ordenar(candidatos.Select(p =>
        {
            var h = historicos[p.PacienteId];
            var situacao = RegraDeQuemChamar.Situacao(h);
            return new SugeridoParaVoltar(p.PacienteId, p.Nome, p.Telefone, p.DiasSem, RegraDeQuemChamar.Pontos(h, mediana), RegraDeQuemChamar.PorQue(h), situacao,
                RegraDeQuemChamar.Mensagem(situacao, RegraDaConfirmacaoPorWhatsApp.PrimeiroNome(p.Nome), clinica));
        })), Maximo);
    }

    private sealed record Candidato(Guid PacienteId, string Nome, string? Telefone, DateOnly UltimoAtendimento, int DiasSem);

}
