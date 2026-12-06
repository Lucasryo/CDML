namespace CDML.Dominio.Recursos;

/// <summary>Os recursos que o Design e UX liga e desliga em Configuração › O que a clínica usa (v111, v113).</summary>
public sealed class RecursosDoDesign : IRecursosDaArea
{
    public const string PergunteAoCdml = "pergunte-ao-cdml";
    public const string TrocaSuaveDeTelas = "troca-suave-de-telas";
    public const string MenusPorCima = "menus-por-cima-de-tudo";
    public const string MinimoNaLista = "minimo-direto-na-lista";
    public const string ListasLeves = "listas-longas-leves";

    /// <summary>v114: ao agendar e ao encaixar, "Vai por" nasce sem nada marcado e a recepção escolhe. Piloto: nasce desligado.</summary>
    public const string EscolherPorOndeVai = "escolher-por-onde-vai";

    public IReadOnlyList<DefinicaoDeRecurso> Recursos =>
    [
        new(PergunteAoCdml, "Pergunte ao CDML",
            "No Ctrl K, a pessoa digita como fala (\"quanto recebi ontem\", \"quem faltou hoje\") e recebe o número e o botão da tela já filtrada. Também liga a agenda por frase (marcar, encaixar, remarcar, desmarcar): abre o pop-out da Agenda já preenchido, para conferir antes de gravar. Regras fixas no próprio sistema: não usa serviço de fora nem inteligência artificial, e só responde o que o perfil pode ver. Desligado, o Ctrl K volta a ser só busca.",
            "Equipe", "Ctrl K, em todas as telas", NovoDesde: "v111"),
        new(TrocaSuaveDeTelas, "Troca suave entre telas",
            "Ao ir de uma tela para outra, a tela dissolve em vez de piscar. Quem pediu ao computador para reduzir movimento não vê diferença: a tela troca na hora.",
            "Equipe", "Em todas as telas", NovoDesde: "v113"),
        new(MenusPorCima, "Menus e dicas por cima de tudo",
            "O menu \"…\" da linha, a dica e a janela pequena que não cabe no lugar abrem por cima de tudo, presos ao botão: a tabela não corta e nada passa na frente. Desligado, abrem como antes.",
            "Equipe", "Em todas as telas", NovoDesde: "v113"),
        new(MinimoNaLista, "Mudar o estoque mínimo direto na lista",
            "No Estoque, o mínimo de cada item muda na própria linha: clicar no número, digitar e Enter. Desligado, muda-se na janela do item, no botão Mínimo, como antes.",
            "Financeiro", "Financeiro › Estoque", NovoDesde: "v113"),
        new(ListasLeves, "Listas longas mais leves",
            "Lista com mais de 150 linhas desenha só as que estão à vista, e a tela não pesa ao rolar. Na impressão saem todas. Desligado, a lista desenha todas as linhas de uma vez, como antes.",
            "Equipe", "Em todas as listas longas", NovoDesde: "v113"),
        new(EscolherPorOndeVai, "Escolher por onde vai ao marcar",
            "Ao agendar e ao encaixar, o campo \"Vai por\" (Particular, assistência ou convênio) nasce sem nada marcado e o passo só segue depois da escolha; quem já veio por uma assistência ou convênio continua com ela sugerida. Desligado, nasce em Particular, como antes.",
            "Recepção", "Recepção › Agendar e Encaixe", LigadoPorPadrao: false, NovoDesde: "v114"),
    ];
}
