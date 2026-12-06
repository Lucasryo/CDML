using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Recepcao;

/// <summary>v114 (dono, 05/12/2026): o balcão recebe também a conta parcelada pelo financeiro, uma parcela de cada vez, na ordem.</summary>
public static class ParcelaNaVez
{
    /// <summary>A primeira parcela em aberto; paga a conta, a primeira.</summary>
    public static Parcela De(Titulo titulo)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        return titulo.Parcelas.OrderBy(p => p.Numero).FirstOrDefault(p => p.Saldo > 0) ?? titulo.Parcelas[0];
    }

    /// <summary>Conta parcelada com saldo: um recebimento já feito não a deixa "paga".</summary>
    public static bool FaltaParcela(Titulo titulo)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        return titulo.CanceladoEm is null && titulo.Parcelas.Count > 1 && titulo.Parcelas.Sum(p => p.Saldo) > 0;
    }
}
