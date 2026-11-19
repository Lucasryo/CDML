using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Portal;

namespace CDML.Aplicacao.Portal;

/// <summary>
/// Segurança (decisão do dono, 19/11/2026): paciente desativado ou mesclado PERDE o acesso ao portal. O acesso fica inativo
/// (e o carimbo muda, o que derruba a sessão aberta na próxima conferência) no MESMO salvamento da desativação ou da mescla.
/// O cadastro que fica na mescla não herda a senha do outro: o acesso é do paciente que sai e não é movido.
/// </summary>
public static class PortalSaiComOCadastro
{
    /// <summary>Desliga o acesso ao portal do paciente, se houver um ativo. Não salva: quem chama salva junto com o próprio ato.</summary>
    public static async Task<bool> DesligarAsync(IDadosDoFinanceiro dados, Guid pacienteId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dados);
        var acesso = await dados.PrimeiroAsync(dados.Consultar<AcessoDoPaciente>().Where(a => a.PacienteId == pacienteId && a.Ativo), ct).ConfigureAwait(false);
        if (acesso is null)
        {
            return false;
        }

        acesso.Desativar();
        return true;
    }
}
