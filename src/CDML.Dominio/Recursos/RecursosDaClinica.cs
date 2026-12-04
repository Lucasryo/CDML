namespace CDML.Dominio.Recursos;

/// <summary>Os recursos da área Clínica (recepção, agenda, consultório, equipe), no catálogo que a clínica liga e desliga.</summary>
public sealed class RecursosDaClinica : IRecursosDaArea
{
    /// <summary>v111: o aviso "Possível duplicado" da Equipe e o "Juntar profissionais" do Master.</summary>
    public const string JuntarProfissionais = "juntar-profissionais";

    /// <summary>v111: "Corrigir atendimento…" na linha e "Marcar o dia como atendido…" na Recepção do dia.</summary>
    public const string CorrecoesDoGerente = "correcoes-do-gerente";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(CorrecoesDoGerente, "Correções do gerente na Recepção",
            "O gerente corrige, com motivo: chegada fora do prazo, falta de outro dia, atendimento feito fora do sistema (um ou o dia do profissional) e convênio ou particular depois da chegada.",
            "Recepção", "Recepção › Recepção do dia › detalhe do paciente › Corrigir atendimento", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.RecepcaoDoDia),
        new(JuntarProfissionais, "Juntar profissionais duplicados",
            "A Equipe avisa quando dois cadastros parecem a mesma pessoa, e o Master junta os dois num só. A procura por parecidos ao cadastrar fica sempre ligada.",
            "Equipe", "Configuração › Equipe › Possível duplicado", NovoDesde: "v111"),
    ];
}
