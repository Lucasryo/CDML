using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Contratos;

/// <summary>
/// Recados, retornos devidos e documentos para entregar nas telas: Recepção › Recados e pendências (a recepção vê tudo), Início ›
/// Recados (quem recebe vê os seus), o bloco da Minha agenda e as pendências do paciente na ficha. Só tradução: as regras e o que
/// cada pessoa pode ver estão no motor (<see cref="IServicoDasPendencias"/>). Os erros vêm no nome do campo do motor ("assunto").
/// </summary>
public interface IPendenciasNaTela
{
    Task<IReadOnlyList<RecadoNaTela>> RecadosAsync(bool soOsMeus, CancellationToken ct = default);

    Task<ListaFiltrada<RecadoNaTela>> RecadosAsync(bool soOsMeus, FiltroDosRecados filtro, CancellationToken ct = default);

    Task<ResultadoDaAcao> AnotarRecadoAsync(DadosDoRecado dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> ResponderRecadoAsync(Guid recadoId, string? resposta, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarRetornoDoRecadoAsync(Guid recadoId, MeioDeContato meio, bool falou, string? resumo, CancellationToken ct = default);

    Task<ResultadoDaAcao> ResolverRecadoAsync(Guid recadoId, string? desfecho, CancellationToken ct = default);

    Task<IReadOnlyList<RetornoNaTela>> RetornosAsync(bool soOsMeus, CancellationToken ct = default);

    Task<ResultadoDaAcao> PedirRetornoAsync(PedidoDeRetorno pedido, CancellationToken ct = default);

    Task<ResultadoDaAcao> RegistrarContatoDoRetornoAsync(Guid retornoId, MeioDeContato meio, string? resumo, CancellationToken ct = default);

    Task<ResultadoDaAcao> DispensarRetornoAsync(Guid retornoId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<PrazoDeRetornoNaTela>> PrazosDeRetornoAsync(CancellationToken ct = default);

    Task<ResultadoDaAcao> DefinirPrazoDeRetornoAsync(DadosDoPrazoDeRetorno dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> DesativarPrazoDeRetornoAsync(Guid prazoId, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentoNaTela>> DocumentosAsync(bool soOsMeus, CancellationToken ct = default);

    /// <summary>Protocola; o <see cref="ResultadoDaAcao.Mensagem"/> leva o protocolo e o Id é o do documento.</summary>
    Task<ResultadoDaAcao> ProtocolarDocumentoAsync(DadosDoDocumento dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> DocumentoNaClinicaAsync(Guid documentoId, CancellationToken ct = default);

    Task<ResultadoDaAcao> AvisarDocumentoAsync(Guid documentoId, MeioDeContato meio, CancellationToken ct = default);

    Task<ResultadoDaAcao> EntregarDocumentoAsync(Guid documentoId, DadosDaEntrega dados, CancellationToken ct = default);

    Task<ResultadoDaAcao> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default);

    Task<AvisosDasPendencias> AvisosAsync(CancellationToken ct = default);

    Task<PendenciasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ProfissionalDestinatario>> ProfissionaisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<PacienteDoProfissional>> MeusPacientesAsync(CancellationToken ct = default);
}
