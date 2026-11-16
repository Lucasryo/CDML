using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Faturamento;

namespace CDML.Aplicacao.Recepcao;

// O exame em parceria, feito via convênio (docs/decisoes/especialidades-e-exames.md, seção 11): a recepção registra o pedido e
// ele nasce junto com o rascunho da guia SP/SADT para o convênio parceiro. Como o resto da recepção, nenhum contrato traz valor.

/// <summary>
/// O formulário do pedido. A carteirinha vem do cadastro (a recepção confere; número novo vira a carteirinha do paciente no mesmo
/// salvamento). A senha é opcional: o paciente que já trouxe o pedido autorizado; sem ela, a guia segue para a fila de
/// Autorizações do faturamento quando o convênio exige. <paramref name="AcompanharResultado"/>: protocola o resultado em
/// "Documentos para entregar", aguardando chegar, com o dia prometido.
/// </summary>
public sealed record DadosDoPedidoEmParceria(
    Guid? PacienteId,
    Guid? ExameId,
    Guid? ConvenioId,
    DateOnly? DataDoExame,
    string? NumeroDaCarteirinha,
    DateOnly? ValidadeDaCarteirinha,
    string? Senha = null,
    DateOnly? ValidadeDaSenha = null,
    bool AcompanharResultado = false,
    DateOnly? ResultadoPrometidoPara = null);

/// <summary>O que o sistema sabe antes de pedir (regra de UX 3): a carteirinha do cadastro para aquele convênio e se ele exige autorização.</summary>
public sealed record PrevisaoDoPedidoEmParceria(string? NumeroDaCarteirinha, DateOnly? ValidadeDaCarteirinha, bool ExigeAutorizacao);

/// <summary>O que o pedido gravou: o número da guia, se ela aguarda autorização e o protocolo do resultado (quando acompanhado).</summary>
public sealed record PedidoEmParceriaFeito(Guid PedidoId, long NumeroDaGuia, bool AguardaAutorizacao, string? ProtocoloDoResultado);

/// <summary>Um pedido como a recepção vê: a guia pelo número e pela situação (rascunho, pronta, baixada…), nunca pelo valor.</summary>
public sealed record PedidoEmParceriaNaTela(
    Guid PedidoId,
    Guid PacienteId,
    string Paciente,
    string Exame,
    string Convenio,
    DateOnly DataDoExame,
    Guid GuiaId,
    long NumeroDaGuia,
    SituacaoDaGuia SituacaoDaGuia,
    bool AguardaAutorizacao,
    string? ProtocoloDoResultado,
    DateTimeOffset CriadoEm,
    string CriadoPor);

public interface IServicoDosExamesEmParceria
{
    /// <summary>Recepcao.Ver. Os pedidos dos últimos <see cref="ServicoDosExamesEmParceria.DiasDaLista"/> dias, do mais novo ao mais antigo.</summary>
    Task<IReadOnlyList<PedidoEmParceriaNaTela>> ListarAsync(CancellationToken ct = default);

    /// <summary>Recepcao.Ver. A carteirinha do cadastro e se o convênio exige autorização para o código do exame. Não grava nada.</summary>
    Task<PrevisaoDoPedidoEmParceria> PreverAsync(Guid pacienteId, Guid exameId, Guid convenioId, CancellationToken ct = default);

    /// <summary>
    /// Recepcao.PedirExameEmParceria. Confere tudo antes de gravar e grava num salvamento só: o pedido, o rascunho da guia SP/SADT
    /// para o convênio (pelo caso de uso do faturamento), a carteirinha conferida, o protocolo do resultado (se pedido) e a trilha.
    /// Recusa o que o faturamento recusaria (convênio pausado) com a frase dele: nada fica pela metade.
    /// </summary>
    Task<Resultado<PedidoEmParceriaFeito>> PedirAsync(DadosDoPedidoEmParceria dados, CancellationToken ct = default);
}
