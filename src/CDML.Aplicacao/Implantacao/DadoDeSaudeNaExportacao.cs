using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Implantacao;

/// <summary>
/// "Dado de saúde só no consultório" (LGPD, dado sensível) nas exportações que saem fora dele. O prontuário inteiro já fica de
/// fora (<see cref="ServicoDaExportacaoCompleta.Fora"/>); esta regra cuida do que é de saúde e mora em outra tabela:
/// <list type="bullet">
/// <item>o recado "sobre saúde": o assunto vira <see cref="RegrasDosRecados.AssuntoReservado"/> e o texto sai vazio, como na
/// tela de quem não é o autor nem o profissional (<see cref="RegrasDosRecados.LeOConteudo"/>); o texto dos andamentos dele
/// também;</item>
/// <item>a trilha das ações clínicas (consultório, sala de procedimentos e a antiga triagem, cujas linhas de antes de 22/11/2026 continuam no banco): a ação, a data e o registro ficam; o
/// resumo e o motivo, que trazem procedimento e alergia, saem trocados.</item>
/// </list>
/// A exportação completa (Financeiro.Exportar) mascara; os dados do paciente (Recepção) tiram as linhas, porque a cópia do
/// prontuário é entregue pelo profissional.
/// </summary>
public static class DadoDeSaudeNaExportacao
{
    /// <summary>Os prefixos das ações da trilha que são do atendimento clínico.</summary>
    public static readonly string[] AcoesClinicas = ["consultorio.", "triagem.", "sala."];

    /// <summary>O texto no lugar do resumo e do motivo de uma ação clínica.</summary>
    public const string Reservado = "Reservado ao prontuário";

    public static bool AcaoClinica(string? acao) =>
        acao is not null && AcoesClinicas.Any(p => acao.StartsWith(p, StringComparison.Ordinal));

    /// <summary>Os Ids dos recados sobre saúde, para achar os andamentos deles.</summary>
    public static HashSet<Guid> RecadosDeSaude(IReadOnlyDictionary<Type, IReadOnlyList<object>> tabelas)
    {
        ArgumentNullException.ThrowIfNull(tabelas);
        return tabelas.TryGetValue(typeof(Recado), out var recados)
            ? recados.OfType<Recado>().Where(r => r.SobreSaude).Select(r => r.Id).ToHashSet()
            : [];
    }

    /// <summary>O valor da coluna como sai na exportação completa: o mesmo, ou trocado quando é dado de saúde.</summary>
    public static object? Mascarar(object linha, string coluna, object? valor, IReadOnlySet<Guid> recadosDeSaude)
    {
        ArgumentNullException.ThrowIfNull(recadosDeSaude);
        return linha switch
        {
            Recado { SobreSaude: true } when coluna == nameof(Recado.Assunto) => RegrasDosRecados.AssuntoReservado,
            Recado { SobreSaude: true } when coluna == nameof(Recado.Texto) => null,
            AndamentoDoRecado a when coluna == nameof(AndamentoDoRecado.Texto) && recadosDeSaude.Contains(a.RecadoId) => null,
            RegistroDeAuditoria r when AcaoClinica(r.Acao) && coluna == nameof(RegistroDeAuditoria.Resumo) => Reservado,
            RegistroDeAuditoria r when AcaoClinica(r.Acao) && coluna == nameof(RegistroDeAuditoria.Motivo) && valor is not null => Reservado,
            _ => valor,
        };
    }

    /// <summary>
    /// As tabelas sem as linhas de saúde (recado sobre saúde, os andamentos dele e a trilha clínica). Tabela que fica vazia sai.
    /// </summary>
    public static IReadOnlyDictionary<Type, IReadOnlyList<object>> SemDadoDeSaude(IReadOnlyDictionary<Type, IReadOnlyList<object>> tabelas)
    {
        ArgumentNullException.ThrowIfNull(tabelas);
        var deSaude = RecadosDeSaude(tabelas);
        var resultado = new Dictionary<Type, IReadOnlyList<object>>();
        foreach (var (tipo, linhas) in tabelas)
        {
            var ficam = linhas.Where(l => l switch
            {
                Recado r => !r.SobreSaude,
                AndamentoDoRecado a => !deSaude.Contains(a.RecadoId),
                RegistroDeAuditoria r => !AcaoClinica(r.Acao),
                _ => true,
            }).ToList();
            if (ficam.Count > 0) resultado[tipo] = ficam;
        }

        return resultado;
    }
}
