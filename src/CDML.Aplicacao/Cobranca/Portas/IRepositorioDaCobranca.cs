using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca.Portas;

/// <summary>
/// As tabelas da régua (só dela). Implementado em Infraestrutura/Persistencia/Cobranca com o
/// BancoCdml. Tudo que se acrescenta antes de <see cref="SalvarAsync"/> grava junto ou não grava:
/// é assim que a trilha de auditoria e a fila de envios entram no mesmo salvamento do ato.
/// </summary>
public interface IRepositorioDaCobranca
{
    /// <summary>A régua da instalação, com as etapas, acompanhada para alteração. Nula antes da primeira vez.</summary>
    Task<Regua?> ObterReguaAsync(CancellationToken ct = default);

    void Adicionar(Regua regua);

    void Adicionar(EnvioDeCobranca envio);

    void Adicionar(PausaDaCobranca pausa);

    void Adicionar(RecusaDeContato recusa);

    void Adicionar(RegistroDaTrilhaDeCobranca registro);

    /// <summary>Pausas não encerradas que ainda contam no dia: ativas, ou promessa vencida sem aviso.</summary>
    Task<IReadOnlyList<PausaDaCobranca>> PausasEmVigorAsync(DateOnly dia, CancellationToken ct = default);

    Task<IReadOnlyList<PausaDaCobranca>> PausasDoDevedorAsync(Guid devedorId, CancellationToken ct = default);

    Task<PausaDaCobranca?> ObterPausaAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlySet<Guid>> DevedoresComRecusaAsync(CancellationToken ct = default);

    Task<RecusaDeContato?> RecusaAtivaAsync(Guid devedorId, CancellationToken ct = default);

    /// <summary>Marcas parcela + etapa já gravadas, para as parcelas pedidas.</summary>
    Task<IReadOnlySet<MarcaDeEtapa>> MarcasDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default);

    /// <summary>Envios ao paciente (e-mail ou WhatsApp, não cancelados) entre as datas, inclusive: base dos limites diário e semanal.</summary>
    Task<IReadOnlyList<MensagemAoPaciente>> MensagensAoPacienteAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    Task<bool> EtapaJaFoiUsadaAsync(Guid etapaId, CancellationToken ct = default);

    Task<EnvioDeCobranca?> ObterEnvioAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<EnvioDeCobranca>> EnviosNaSituacaoAsync(SituacaoDoEnvio situacao, CanalDeCobranca? canal, int maximo, CancellationToken ct = default);

    /// <summary>Envios ainda em aberto (fila, tarefa, aviso, sem configuração, recusado), mais antigos primeiro.</summary>
    Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoAsync(int maximo, CancellationToken ct = default);

    Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default);

    Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoDevedorAsync(Guid devedorId, CancellationToken ct = default);

    Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoPeriodoAsync(DateOnly de, DateOnly ate, CancellationToken ct = default);

    Task<IReadOnlyList<RegistroDaTrilhaDeCobranca>> TrilhaAsync(Guid? alvoId, int maximo, CancellationToken ct = default);

    Task SalvarAsync(CancellationToken ct = default);
}
