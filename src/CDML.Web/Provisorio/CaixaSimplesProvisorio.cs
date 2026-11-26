// PROVISÓRIO (Design, 26/11/2026): só o valor do RDO na Central de relatórios (TipoDeRelatorio.Rdo = 8, CONTRATOS.md) enquanto o
// ramo financeiro/caixa-simples não o traz. SAI ao juntar o RDO do Financeiro (troque RdoProvisorio.Rdo por TipoDeRelatorio.Rdo).
namespace CDML.Web.Provisorio;

public static class RdoProvisorio
{
    public static readonly CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio Rdo = (CDML.Aplicacao.Analise.Relatorios.TipoDeRelatorio)8;
}
