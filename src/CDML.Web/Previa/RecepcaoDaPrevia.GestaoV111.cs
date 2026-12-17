using CDML.Aplicacao.Analise.Metas;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recursos;

namespace CDML.Web.Previa;

/// <summary>v111 na prévia (Metas da clínica e Quem chamar de volta): os serviços de verdade sobre os dados fictícios em memória.</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IMetasDaClinica MetasDaClinicaV111(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDasMetasDaClinica(dados, usuario, relogio, Relatorios(sp), sp.GetService<IServicoDeRecursos>(), _calendario);
    }

    public IQuemChamarDeVolta QuemChamarV111(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ServicoDeQuemChamar(dados, usuario, relogio, new ServicoDaRetencao(dados, usuario, relogio, _calendario, new WhatsAppDaPrevia.EnvioDaPrevia()),
            sp.GetService<IServicoDeRecursos>());
    }
}
