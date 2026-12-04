namespace CDML.Dominio.Recursos;

/// <summary>
/// v111, a escrita no consultório (evolução e documentos): a conferência por regras antes de assinar, os atalhos de texto do
/// médico e a busca dentro do prontuário do paciente. Cada um liga e desliga sozinho em Configuração › Recursos.
/// </summary>
public sealed class RecursosDaEscrita : IRecursosDaArea
{
    public const string ConferirAntesDeAssinar = "conferir-antes-de-assinar";
    public const string AtalhosDeTexto = "atalhos-de-texto";
    public const string BuscarNoProntuario = "buscar-no-prontuario";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(ConferirAntesDeAssinar, "Conferir antes de assinar",
            "Ao finalizar a evolução ou emitir um documento, aponta lado trocado, medida sem unidade, data errada e modelo sem preencher. Só avisa.",
            "Consultório", "Consultório › Atendimento › Finalizar e Documentos › Novo documento", NovoDesde: "v111"),
        new(AtalhosDeTexto, "Atalhos de texto",
            "O profissional cria atalhos (como ;normal) que viram um texto pronto ao digitar ou ditar na evolução e no documento.",
            "Consultório", "Consultório › Meus modelos › Atalhos", NovoDesde: "v111"),
        new(BuscarNoProntuario, "Buscar no prontuário",
            "Procura uma palavra em todas as evoluções e documentos do paciente, para quem pode ler o prontuário.",
            "Consultório", "Ficha do paciente › Linha do tempo e Atendimento › Linha do tempo", NovoDesde: "v111"),
    ];
}
