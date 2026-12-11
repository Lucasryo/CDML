using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;

namespace CDML.Aplicacao.Recepcao
{
    /// <summary>
    /// v118 (revisão da Qualidade sobre a decisão do dono de 10/12): quem só corrige a forma (a recepção) mexe no recebimento de hoje,
    /// com o caixa aberto. Outro dia ou caixa fechado fica com quem devolve ou estorna.
    /// </summary>
    public static class QuemCorrigeAForma
    {
        public const string SoODeHoje = "Seu perfil corrige só recebimento de hoje, com o caixa aberto: peça ao financeiro, dizendo a forma certa.";

        public static bool EmQualquerDia(IUsuarioAtual usuario) => usuario.Pode(P.Estornar) || usuario.Pode(P.DevolverAoPaciente);
    }

    public sealed partial class ServicoDoBalcao
    {
        private async Task<bool> ForaDoAlcanceAsync(RecebimentoNoBalcao r, CancellationToken ct)
        {
            if (QuemCorrigeAForma.EmQualquerDia(Usuario)) return false;
            if (r.Data != Hoje) return true;
            var sessao = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId), ct).ConfigureAwait(false);
            return sessao is { Aberta: false };
        }
    }
}
