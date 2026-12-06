namespace CDML.Dominio.Recepcao;

/// <summary>
/// v114 (decisão do Chefe, 06/12/2026): "Não usar o pacote neste atendimento". Marcado, o pacote do paciente não cobre este
/// horário: a conta nasce pela tabela da forma atual e a sessão não baixa.
/// </summary>
public sealed partial class Agendamento
{
    public bool SemPacote { get; private set; }

    public void UsarOPacote(bool usar) => SemPacote = !usar;
}
