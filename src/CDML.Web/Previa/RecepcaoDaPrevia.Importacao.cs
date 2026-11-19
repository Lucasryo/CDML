using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;

namespace CDML.Web.Previa;

/// <summary>A importação por planilha na prévia: o serviço de verdade sobre os dados fictícios da prévia.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IImportacaoNaTela Importacao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ImportacaoSobreOMotor(new ImportacaoPorPlanilha(dados, usuario, relogio,
            new ServicoDePacientes(dados, usuario, relogio, _calendario), new ServicoDaTabelaDoParticular(dados, usuario, relogio)));
    }
}
