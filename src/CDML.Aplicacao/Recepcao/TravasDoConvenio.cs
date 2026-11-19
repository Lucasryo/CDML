using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// A trava de consulta e a cobertura do convênio, conferidas em TODAS as portas de marcação (marcar, encaixe, série, lista de
/// espera, remarcar e a chegada sem horário). Nunca na chegada de quem já estava marcado. Uma regra, um lugar.
/// </summary>
public static class TravasDoConvenio
{
    /// <summary>
    /// Recusa (com a frase e a saída) quando o plano não cobre o tipo, ou quando a consulta cai a menos de N dias de outra pelo
    /// mesmo convênio sem liberação da gerência para o dia.
    /// </summary>
    /// <param name="ignorar">O próprio agendamento, na remarcação.</param>
    public static async Task ConferirAsync(IDadosDoFinanceiro dados, Guid pacienteId, Guid? convenioId, DateOnly data, TipoDeAgendamento natureza,
        Guid? tipoDeAtendimentoId, Guid? ignorar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        if (convenioId is not { } convenio)
        {
            return;
        }

        var regras = await dados.PrimeiroAsync(dados.Ler<RegrasDoConvenioNaAgenda>().Where(r => r.Id == convenio), ct).ConfigureAwait(false);
        var nome = await NomeAsync(dados, convenio, ct).ConfigureAwait(false);
        if (tipoDeAtendimentoId is { } tipo && regras is not null && regras.TiposNaoCobertos.Contains(tipo))
        {
            var tipoNome = await dados.PrimeiroAsync(dados.Ler<TipoDeAtendimentoDaAgenda>().Where(t => t.Id == tipo).Select(t => t.Nome), ct).ConfigureAwait(false) ?? "Este atendimento";
            throw new RegraVioladaException($"{nome} não cobre {tipoNome}: marque como particular.", "convenio");
        }

        if (natureza != TipoDeAgendamento.Consulta)
        {
            return;
        }

        var intervalo = RegrasDoConvenioNaAgenda.Efetivo(regras?.IntervaloEntreConsultasEmDias);
        if (intervalo <= 0)
        {
            return;
        }

        var de = data.AddDays(-(intervalo - 1));
        var ate = data.AddDays(intervalo - 1);
        var outras = await dados.ListarAsync(dados.Ler<Agendamento>()
            .Where(a => a.PacienteId == pacienteId && a.ConvenioId == convenio && a.Tipo == TipoDeAgendamento.Consulta && a.Data >= de && a.Data <= ate
                && a.Situacao != SituacaoDoAgendamento.Cancelado && a.Situacao != SituacaoDoAgendamento.Faltou && (ignorar == null || a.Id != ignorar))
            .Select(a => a.Data), ct).ConfigureAwait(false);
        if (RegraDaTravaDeConsulta.QuemTrava(data, intervalo, outras) is not { } trava)
        {
            return;
        }

        if (await dados.ExisteAsync(dados.Ler<LiberacaoDaTravaDeConsulta>().Where(l => l.PacienteId == pacienteId && l.ConvenioId == convenio && l.Data == data), ct)
                .ConfigureAwait(false))
        {
            return;
        }

        throw new RegraVioladaException(
            $"{nome} permite uma consulta a cada {intervalo} dias e há outra em {trava:dd/MM/yyyy}. Peça a liberação da gerência ou marque como particular.", "trava");
    }

    private static async Task<string> NomeAsync(IDadosDoFinanceiro dados, Guid convenio, CancellationToken ct) =>
        await dados.PrimeiroAsync(
            from c in dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == convenio)
            join p in dados.Ler<Contraparte>() on c.ContraparteId equals p.Id
            select p.Nome, ct).ConfigureAwait(false) ?? "O convênio";
}
