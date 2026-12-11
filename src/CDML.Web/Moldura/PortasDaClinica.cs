namespace CDML.Web.Moldura;

/// <summary>
/// As portas juntadas da Clínica (ADENDO v88, dono, 28/11/2026: "Tudo até segunda", o menu de ~55 para ~30 itens). Cada tela
/// continua na rota dela; a porta põe as abas-link em cima e o menu mostra um item só (PortasJuntas.cs, do Chefe). Um arquivo por
/// área: só a Clínica edita este.
/// </summary>
public static class PortasDaClinica
{
    public static readonly GrupoDeVisoes ContatoComPacientes = new("contato", "Contato com pacientes",
    [
        new("rodada", "Rodada do dia", "recepcao/rodada"),
        new("conversas", "Conversas", "recepcao/conversas"),
        new("retencao", "Pacientes para voltar", "recepcao/retencao"),
    ]);

    public static readonly GrupoDeVisoes RecepcaoDoDia = new("recepcao-do-dia", "Recepção do dia",
    [
        new("lista", "Lista do dia", "recepcao"),
        new("a-fazer", "A fazer", CDML.Dominio.Recursos.RecursosDoAFazer.Rota),   // v115: a fila de ações sugeridas (docs/decisoes/acoes-sugeridas.md)
        new("mesa", "Mesa do dia", "recepcao/mesa"),
        new("salas", "Salas e painel", "recepcao/salas"),
    ]);

    /// <summary>Os pedidos do portal saem do menu e ficam na Agenda (a aba leva o contador dos que esperam a recepção).</summary>
    public static readonly GrupoDeVisoes Agenda = new("agenda", "Agenda",
    [
        new("agenda", "Agenda", "recepcao/agenda"),
        new("pedidos", "Pedidos do portal", "recepcao/pedidos-do-portal"),
    ]);

    /// <summary>Meu dia e Minha agenda (a semana do profissional): rótulos com o nome das telas, porque a Minha agenda já tem a troca Dia / Semana dentro.</summary>
    public static readonly GrupoDeVisoes MeuDia = new("meu-dia", "Meu dia",
    [
        new("dia", "Meu dia", "consultorio"),
        new("semana", "Minha agenda", "minha-agenda"),
    ]);

    public static readonly GrupoDeVisoes Documentos = new("documentos", "Documentos",
    [
        new("emitir", "Documentos", "consultorio/documentos"),
        new("emitidos", "Documentos emitidos", "consultorio/documentos/emitidos"), // v118: a Recepção abre e imprime (VerEImprimirDocumentos)
        new("conferir", "Conferir documento", "consultorio/conferir"),
    ]);

    /// <summary>Equipe: cada pessoa uma vez (profissionais e quem só tem acesso), com o guia do profissional; os perfis e o histórico em Acessos.</summary>
    public static readonly GrupoDeVisoes Equipe = new("equipe", "Equipe",
    [
        new("pessoas", "Pessoas", "configuracao/equipe"),
        new("acessos", "Acessos e perfis", "acessos"),
    ]);

    public static IReadOnlyList<GrupoDeVisoes> Todos { get; } = [ContatoComPacientes, RecepcaoDoDia, Agenda, MeuDia, Documentos, Equipe];
}
