using CDML.Aplicacao.Acesso;
using Microsoft.AspNetCore.DataProtection;

namespace CDML.Web.Entrada.Sessao;

/// <summary>
/// Cifra o segredo do aplicativo autenticador com a proteção de dados do ASP.NET Core. As chaves
/// ficam numa pasta fora do banco (Acesso__PastaDasChaves): quem copiar só o banco não lê os segredos.
/// A pasta acompanha a reserva (ver docs/implantacao.md), senão a troca de máquina perde o segundo fator.
/// </summary>
public sealed class ProtecaoDeSegredos(IDataProtectionProvider provedor) : IProtecaoDeSegredos
{
    private readonly IDataProtector _protetor = provedor.CreateProtector("CDML.Acesso.SegundoFator.v1");

    public string Cifrar(byte[] segredo) => Convert.ToBase64String(_protetor.Protect(segredo));

    public byte[] Decifrar(string cifrado) => _protetor.Unprotect(Convert.FromBase64String(cifrado));
}
