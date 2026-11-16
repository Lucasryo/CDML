using CDML.Aplicacao.Filtros;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>Um passo do recado como a tela mostra.</summary>
public sealed record AndamentoDoRecadoNaTela(TipoDeAndamentoDoRecado Tipo, string Texto, MeioDeContato? Meio, DateTimeOffset Em, string Por);

/// <summary>
/// Um recado como a tela mostra. <paramref name="Reservado"/>: recado de saúde que esta pessoa não lê (o assunto vem trocado
/// por <see cref="RegrasDosRecados.AssuntoReservado"/> e o texto vem nulo). <paramref name="ParaMim"/>: esta pessoa recebe e
/// pode responder.
/// </summary>
public sealed record RecadoNaTela(Guid RecadoId, Guid? PacienteId, string DeQuem, string? Telefone, string Assunto, string? Texto, bool SobreSaude, bool Reservado,
    DestinoDoRecado Destino, Guid? ProfissionalId, string ParaQuem, UrgenciaDoRecado Urgencia, DateTimeOffset Prazo, bool Atrasado, SituacaoDoRecado Situacao,
    DateTimeOffset AnotadoEm, string AnotadoPor, bool ParaMim, string? Desfecho, DateTimeOffset? ResolvidoEm, IReadOnlyList<AndamentoDoRecadoNaTela> Andamentos);

/// <summary>Um retorno devido como a tela mostra. O estado (marcado, no prazo, vencendo, vencido) vem calculado.</summary>
public sealed record RetornoNaTela(Guid RetornoId, Guid PacienteId, string Paciente, string? Telefone, OrigemDoRetorno Origem, Guid? ProfissionalId, string ComQuem,
    string? PedidoPor, DateOnly DataDeOrigem, DateOnly APartirDe, DateOnly Prazo, EstadoDoRetorno Estado, string? Orientacao, int Tentativas,
    DateTimeOffset? UltimoContatoEm, string? UltimoContato, DateOnly? MarcadoPara, DateOnly DiaParaAgendar);

/// <summary>Um documento para entregar como a tela mostra. <paramref name="Parado"/>: a frase do que está parado (nulo: anda).</summary>
public sealed record DocumentoNaTela(Guid DocumentoId, string Protocolo, Guid PacienteId, string Paciente, string? Telefone, TipoDoDocumentoParaEntregar Tipo, string Descricao,
    Guid? ProfissionalId, string? Profissional, SituacaoDoDocumento Situacao, DateOnly? PrometidoPara, string? Observacao, DateTimeOffset PedidoEm, string PedidoPor,
    DateTimeOffset? NaClinicaEm, DateTimeOffset? AvisadoEm, string? AvisadoPor, MeioDeContato? MeioDoAviso, DateTimeOffset? EntregueEm, string? EntreguePor,
    FormaDeEntrega? Forma, QuemRetirou? Quem, string? RetiradoPor, string? DocumentoDeQuemRetirou, string? EnviadoPara, string? Parado, string? MotivoDoCancelamento);

/// <summary>
/// As contagens do que pede ação, para o sino (só número; nunca o assunto). Cada número só vem para quem cuida dele (os
/// outros recebem zero).
/// </summary>
public sealed record AvisosDasPendencias(int RecadosParaMim, int RecadosAtrasados, int RecadosParaDarRetorno, int RetornosVencendo, int DocumentosParados,
    int DocumentosPedidosAMim);

/// <summary>O que está pendente com UM paciente (a ficha e a chegada mostram): recados abertos, retornos a marcar, documentos a retirar.</summary>
public sealed record PendenciasDoPaciente(IReadOnlyList<RecadoNaTela> Recados, IReadOnlyList<RetornoNaTela> Retornos, IReadOnlyList<DocumentoNaTela> Documentos)
{
    public bool Vazia => Recados.Count == 0 && Retornos.Count == 0 && Documentos.Count == 0;
}

/// <summary>Um profissional que pode receber recado ou documento (com usuário ligado ou não: sem usuário, a recepção entrega em mãos).</summary>
public sealed record ProfissionalDestinatario(Guid ProfissionalId, string Nome, string? Especialidade, bool TemUsuario);

/// <summary>Um prazo de retorno do cadastro, como a tela de configuração mostra.</summary>
public sealed record PrazoDeRetornoNaTela(Guid PrazoId, Guid TipoDeAtendimentoId, string Tipo, Guid? ConvenioId, string Convenio, int Dias, DateTimeOffset DefinidoEm, string DefinidoPor);

/// <summary>O pedido de retorno ou de encaminhamento. <paramref name="PedidoPorProfissionalId"/>: só quando a recepção registra em nome de um profissional.</summary>
public sealed record PedidoDeRetorno(Guid PacienteId, Guid? ComProfissionalId, string? Especialidade, int EmDias, string? Orientacao, Guid? AgendamentoDeOrigemId = null,
    Guid? PedidoPorProfissionalId = null);

public sealed record DadosDoPrazoDeRetorno(Guid TipoDeAtendimentoId, Guid? ConvenioId, int Dias);

/// <summary>O que o profissional ligado a quem entrou vê de si: o nome dele e os pacientes que ele atendeu ou vai atender (para pedir retorno).</summary>
public sealed record PacienteDoProfissional(Guid PacienteId, string Nome, Guid? AgendamentoId, DateOnly Data);

/// <summary>
/// Recados, retornos devidos e documentos para entregar: o que circula entre a recepção, os profissionais e o paciente. Cada ato
/// confere a permissão e grava com a trilha no mesmo salvamento; cada leitura entrega só o que a pessoa pode ver (o profissional,
/// só o dele; o recado de saúde, só a quem anotou e ao profissional).
/// </summary>
public interface IServicoDasPendencias
{
    Task<IReadOnlyList<RecadoNaTela>> RecadosAsync(bool soOsMeus, CancellationToken ct = default);

    /// <summary>O livro de recados com o filtro (destino, urgência, situação, prazo, profissional, texto).</summary>
    Task<ListaFiltrada<RecadoNaTela>> RecadosAsync(bool soOsMeus, FiltroDosRecados filtro, CancellationToken ct = default);

    Task<Resultado<Guid>> AnotarRecadoAsync(DadosDoRecado dados, CancellationToken ct = default);

    Task<Resultado> ResponderRecadoAsync(Guid recadoId, string? resposta, CancellationToken ct = default);

    Task<Resultado> RegistrarRetornoDoRecadoAsync(Guid recadoId, MeioDeContato meio, bool falou, string? resumo, CancellationToken ct = default);

    Task<Resultado> ResolverRecadoAsync(Guid recadoId, string? desfecho, CancellationToken ct = default);

    Task<IReadOnlyList<RetornoNaTela>> RetornosAsync(bool soOsMeus, CancellationToken ct = default);

    Task<Resultado<Guid>> PedirRetornoAsync(PedidoDeRetorno pedido, CancellationToken ct = default);

    Task<Resultado> RegistrarContatoDoRetornoAsync(Guid retornoId, MeioDeContato meio, string? resumo, CancellationToken ct = default);

    Task<Resultado> DispensarRetornoAsync(Guid retornoId, string? motivo, CancellationToken ct = default);

    Task<IReadOnlyList<PrazoDeRetornoNaTela>> PrazosDeRetornoAsync(CancellationToken ct = default);

    Task<Resultado<Guid>> DefinirPrazoDeRetornoAsync(DadosDoPrazoDeRetorno dados, CancellationToken ct = default);

    Task<Resultado> DesativarPrazoDeRetornoAsync(Guid prazoId, CancellationToken ct = default);

    Task<IReadOnlyList<DocumentoNaTela>> DocumentosAsync(bool soOsMeus, CancellationToken ct = default);

    Task<Resultado<DocumentoNaTela>> ProtocolarDocumentoAsync(DadosDoDocumento dados, CancellationToken ct = default);

    Task<Resultado> DocumentoNaClinicaAsync(Guid documentoId, CancellationToken ct = default);

    Task<Resultado> AvisarDocumentoAsync(Guid documentoId, MeioDeContato meio, CancellationToken ct = default);

    Task<Resultado> EntregarDocumentoAsync(Guid documentoId, DadosDaEntrega dados, CancellationToken ct = default);

    Task<Resultado> CancelarDocumentoAsync(Guid documentoId, string? motivo, CancellationToken ct = default);

    Task<AvisosDasPendencias> AvisosAsync(CancellationToken ct = default);

    Task<PendenciasDoPaciente> DoPacienteAsync(Guid pacienteId, CancellationToken ct = default);

    Task<IReadOnlyList<ProfissionalDestinatario>> ProfissionaisAsync(CancellationToken ct = default);

    /// <summary>Os pacientes do profissional ligado a quem entrou (atendidos nos últimos 30 dias e marcados nos próximos 7).</summary>
    Task<IReadOnlyList<PacienteDoProfissional>> MeusPacientesAsync(CancellationToken ct = default);
}
