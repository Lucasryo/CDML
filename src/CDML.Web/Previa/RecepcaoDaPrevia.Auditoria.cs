using CDML.Aplicacao.Gestao;

namespace CDML.Web.Previa;

/// <summary>A auditoria na prévia: o serviço de verdade sobre a trilha fictícia em memória (o que se faz na prévia aparece ali).</summary>
public sealed partial class RecepcaoDaPrevia
{
    public IConsultasDaAuditoria Auditoria(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ConsultasDaAuditoria(dados, usuario, relogio);
    }
}
