namespace CDML.Dominio.Recursos;

/// <summary>
/// v111 (Gestão, Análise e Equipe): as quatro funções novas da gestão. Todas nascem ligadas; desligar esconde a função e nada
/// mais muda (as telas onde elas se encaixam seguem como eram).
/// </summary>
public sealed class RecursosDaGestaoV111 : IRecursosDaArea
{
    public const string MetasDaClinica = "metas-da-clinica";
    public const string QuemChamarDeVolta = "quem-chamar-de-volta";
    public const string OQueHaDeNovo = "o-que-ha-de-novo";
    public const string FolhaDeAtalhos = "folha-de-atalhos";

    /// <summary>A rota da visão das metas, dentro da porta Números e relatórios.</summary>
    public const string RotaDasMetas = "metas-da-clinica";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(MetasDaClinica, "Metas da clínica",
            "As metas do mês (ocupação, faltas, ticket médio e receita), da clínica e por profissional, ao lado do que já aconteceu, com o ritmo e uma recomendação. Os números são os do RDO.",
            "Análise", "Gestão › Números e relatórios › Metas", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.Relatorios, Rotas: [RotaDasMetas]),
        new(QuemChamarDeVolta, "Quem chamar de volta primeiro",
            "Em Pacientes para voltar, a ordem sugerida de quem chamar, com o porquê em uma linha e a mensagem pronta para copiar. Nada é enviado sozinho.",
            "Recepção", "Recepção › Pacientes para voltar › Sugeridos", NovoDesde: "v111", DependeDe: CatalogoDeRecursos.Retencao),
        new(OQueHaDeNovo, "O que há de novo",
            "Depois de uma versão nova, um aviso discreto abre a lista das novidades da área de cada pessoa, com o caminho para cada tela.",
            "Equipe", "Aviso no alto da tela e menu da conta › O que há de novo", NovoDesde: "v111"),
        new(FolhaDeAtalhos, "Atalhos de teclado",
            "A tecla ? mostra os atalhos da tela aberta e os de todo o sistema; G e a letra leva à Recepção, à Agenda, aos Pacientes, ao Consultório e ao Financeiro.",
            "Equipe", "Tecla ? em qualquer tela", NovoDesde: "v111"),
    ];
}
