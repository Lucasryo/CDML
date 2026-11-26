using CDML.Dominio.Cadastros;

namespace CDML.Web.Previa;

/// <summary>
/// A prévia sem gaveta (dono, 26/11/2026: a produção abriu sem conta Caixa em dinheiro). O endereço <see cref="Endereco"/> desativa as
/// gavetas da prévia, para a tela e o robô mostrarem o "Cadastrar a gaveta agora" do Abrir o caixa. Só existe na prévia.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    public const string EnderecoSemGaveta = "/previa/sem-gaveta";

    /// <summary>Desativa as gavetas (contas Caixa em dinheiro) da prévia; devolve quantas.</summary>
    public int TirarAsGavetas(IServiceProvider sp)
    {
        var (dados, _, _) = Partes(sp);
        lock (_trava)
        {
            var gavetas = dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa).ToList();
            foreach (var g in gavetas)
            {
                g.Desativar();
            }

            return gavetas.Count;
        }
    }
}
