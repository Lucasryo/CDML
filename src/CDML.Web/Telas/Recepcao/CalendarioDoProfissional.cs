using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Design;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// O calendário de quem marca (v89, dono, 28/11/2026): a situação de cada dia (livre, cheio, sem atendimento, feriado, bloqueado) do
/// profissional escolhido, lida do motor um mês por vez e guardada enquanto a tela vive. Ligue no CampoData:
/// <c>SituacaoDoDia="cal.Situacao" OnMesVisivel="m =&gt; cal.MesVisivelAsync(m)"</c>. Sem profissional, nenhum dia é marcado.
/// </summary>
public sealed partial class CalendarioDoProfissional(IMarcacaoNaTela? marcacao, ILogger log)
{
    private readonly Dictionary<(int Ano, int Mes), IReadOnlyDictionary<DateOnly, SituacaoDoDiaNaAgenda>> _meses = [];
    private Guid? _profissional;

    public Guid? Profissional => _profissional;

    /// <summary>Troca o profissional (o calendário esquece os meses lidos do anterior).</summary>
    public void Para(Guid? profissionalId)
    {
        if (profissionalId == _profissional) return;
        _profissional = profissionalId;
        _meses.Clear();
    }

    /// <summary>O mês que o calendário mostra: lê se ainda não leu. Falha de leitura deixa o mês sem marca (o motor confere ao marcar).</summary>
    public async Task MesVisivelAsync(DateOnly primeiroDia)
    {
        if (marcacao is null || _profissional is not { } id || _meses.ContainsKey((primeiroDia.Year, primeiroDia.Month))) return;
        try
        {
            _meses[(primeiroDia.Year, primeiroDia.Month)] = await marcacao.SituacaoDoMesAsync(id, primeiroDia.Year, primeiroDia.Month);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            NaoLeu(log, ex);
        }
    }

    public SituacaoDoDia? Situacao(DateOnly dia) =>
        _profissional is null || !_meses.TryGetValue((dia.Year, dia.Month), out var mes) || !mes.TryGetValue(dia, out var s) ? null : s switch
        {
            SituacaoDoDiaNaAgenda.Livre => SituacaoDoDia.Livre,
            SituacaoDoDiaNaAgenda.Cheio => SituacaoDoDia.Cheio,
            SituacaoDoDiaNaAgenda.Feriado => SituacaoDoDia.Feriado,
            SituacaoDoDiaNaAgenda.Bloqueado => SituacaoDoDia.Bloqueado,
            _ => SituacaoDoDia.SemAtendimento,
        };

    /// <summary>Para o encaixe: fora da grade vale (o dia sem atendimento e o cheio se escolhem); feriado e bloqueio continuam riscados.</summary>
    public SituacaoDoDia? SituacaoParaEncaixe(DateOnly dia) => SituacaoParaBloquear(dia);

    /// <summary>A data digitada num mês que o calendário ainda não mostrou: lê o mês antes de conferir (o motor confere de novo ao marcar).</summary>
    public async Task<SituacaoDoDia?> ConferirAsync(DateOnly dia)
    {
        await MesVisivelAsync(new DateOnly(dia.Year, dia.Month, 1));
        return Situacao(dia);
    }

    /// <summary>Para o Bloqueio: o dia já bloqueado ou de feriado fica riscado; o resto (inclusive o cheio) se escolhe.</summary>
    public SituacaoDoDia? SituacaoParaBloquear(DateOnly dia) => Situacao(dia) switch
    {
        SituacaoDoDia.Feriado or SituacaoDoDia.Bloqueado => Situacao(dia),
        null => null,
        _ => SituacaoDoDia.Livre,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Calendário: situação do mês não lida.")]
    private static partial void NaoLeu(ILogger logger, Exception erro);
}
