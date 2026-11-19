using CDML.Aplicacao.Implantacao;
using CDML.Web.Contratos;

namespace CDML.Web.Ligacoes;

/// <summary>A exportação completa sobre o serviço. Só traduz.</summary>
public sealed class ExportacaoSobreOMotor(IServicoDaExportacaoCompleta servico) : IExportacaoNaTela
{
    public async Task<ExportacaoGerada> GerarAsync(CancellationToken ct = default)
    {
        var r = await servico.GerarAsync(ct);
        return new ExportacaoGerada(Traducao.Acao(r, "Os dados foram baixados: guarde o ZIP num lugar seguro."), r.Sucesso ? r.Valor : null);
    }
}
