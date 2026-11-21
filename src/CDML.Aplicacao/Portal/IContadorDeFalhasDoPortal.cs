using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// Conta uma senha errada do portal NO BANCO, de forma atômica (pentest 20/11: tentativas em paralelo não bloqueavam).
/// Grava na hora e devolve o acesso com os valores do banco. Verdadeiro se ESTA falha bloqueou. Sem ele (prévia em
/// memória), o serviço conta no próprio objeto.
/// </summary>
public interface IContadorDeFalhasDoPortal
{
    Task<bool> RegistrarFalhaAsync(AcessoDoPaciente acesso, DateTimeOffset agora, CancellationToken ct = default);
}
