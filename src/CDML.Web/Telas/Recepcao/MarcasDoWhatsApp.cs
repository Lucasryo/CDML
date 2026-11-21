using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;

namespace CDML.Web.Telas.Recepcao;

/// <summary>
/// A leitura EM LOTE das marcas do WhatsApp dos horários visíveis (agenda da recepção, agenda e dia do médico): uma chamada de
/// <see cref="IWhatsAppNaTela.SelosAsync"/> com todos os ids, nunca uma por cartão (LeiturasEmParaleloNoBanco). Fonte única: o
/// mesmo motor do selo do pop-out. Com o recurso "crm-whatsapp" desligado, nada aparece. Falha de leitura fica em
/// <see cref="Falhou"/> (a tela diz "não consegui ler"); sem mensagem, não há marca.
/// </summary>
public sealed class MarcasDoWhatsApp
{
    private static readonly Action<ILogger, Exception?> NaoLidas =
        LoggerMessage.Define(LogLevel.Warning, new EventId(4710, "MarcasDoWhatsApp"), "Marcas do WhatsApp não lidas");

    private IReadOnlyDictionary<Guid, SeloDoWhatsApp> _selos = new Dictionary<Guid, SeloDoWhatsApp>();

    /// <summary>O recurso está ligado e a leitura foi tentada.</summary>
    public bool Ligado { get; private set; }

    /// <summary>A leitura falhou: a tela diz que não leu, nunca finge "sem mensagem".</summary>
    public bool Falhou { get; private set; }

    public SeloDoWhatsApp? Do(Guid agendamentoId) => Ligado && !Falhou ? _selos.GetValueOrDefault(agendamentoId) : null;

    public async Task LerAsync(IWhatsAppNaTela whatsApp, IServicoDeRecursos recursos, IEnumerable<Guid> agendamentos, ILogger log, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(whatsApp);
        ArgumentNullException.ThrowIfNull(recursos);
        ArgumentNullException.ThrowIfNull(log);
        var ids = (agendamentos ?? []).Distinct().ToList();
        (_selos, Falhou) = (new Dictionary<Guid, SeloDoWhatsApp>(), false);
        try
        {
            Ligado = await recursos.EstaLigadoAsync(CatalogoDeRecursos.CrmWhatsApp, ct);
            if (!Ligado || ids.Count == 0) return;
            _selos = await whatsApp.SelosAsync(ids, ct);
        }
        catch (UnauthorizedAccessException)
        {
            // Quem não vê a agenda da recepção nem a própria não tem marca (não é falha de leitura).
            Ligado = false;
        }
#pragma warning disable CA1031 // a marca é um detalhe: a agenda continua, e a tela diz que não leu
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            NaoLidas(log, ex);
            Falhou = true;
        }
    }
}
