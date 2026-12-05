using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>
/// v114 (Bloco 2g): o horário do passado entra com o convênio separado como a marcação de hoje faz (ConvenioSemTiss): o convênio com
/// guia no ConvenioId; o cartão ou a assistência sem ANS pela tabela dele, com o ConvenioId nulo. Uma leitura por convênio.
/// </summary>
public sealed partial class ImportadorDaAmplimed
{
    private readonly Dictionary<Guid, (Guid? ConvenioId, Guid? TabelaDoConvenioId)> _formas = [];

    private async Task<Agendamento> DoHistoricoAsync(Guid paciente, Guid profissional, DateTime ini, int duracao, TipoDeAgendamento natureza, Guid? convenio,
        string? obs, SituacaoDoAgendamento situacao, string motivo, DateTimeOffset quando, Guid? tipoId, CancellationToken ct)
    {
        var (comGuia, tabela) = (null as Guid?, null as Guid?);
        if (convenio is { } id)
        {
            if (!_formas.TryGetValue(id, out var forma))
            {
                _formas[id] = forma = await CDML.Aplicacao.Recepcao.ConvenioSemTiss.SepararAsync(dados, id, ct).ConfigureAwait(false);
            }

            (comGuia, tabela) = forma;
        }

        return Agendamento.DoHistorico(paciente, profissional, DateOnly.FromDateTime(ini), TimeOnly.FromDateTime(ini), duracao, natureza, comGuia,
            null, obs, situacao, motivo, Autor, quando, tipoId, tabela);
    }
}
