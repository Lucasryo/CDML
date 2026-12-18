using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Gestao;

/// <summary>As permissões da gestão (Master e Gerente).</summary>
public static class PermissoesDaGestao
{
    /// <summary>
    /// A auditoria (dono, 25/11/2026): a linha do tempo de todas as ações do sistema, das leituras do prontuário e das entradas,
    /// saídas e trocas de senha, com filtros e exportação. Só leitura; não mostra conteúdo clínico. Nasce no Gerente (o Master tem
    /// todas); a clínica dá a outro perfil se quiser.
    /// </summary>
    [Permissao("Gestão", "ver a auditoria", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Consultar e exportar a auditoria: quem fez o quê e quando (agenda, financeiro, estornos, cadastros), quem leu o prontuário e quem entrou, saiu ou trocou a senha. Não mostra o conteúdo clínico.")]
    public const string VerAuditoria = "Gestao.VerAuditoria";

    /// <summary>
    /// v113: a situação do sistema (sessões abertas, tempo de resposta por tela, fila do banco) e a caixa de erros. Não mostra dado
    /// de paciente nem o que alguém digitou. Nasce só no Master (que tem todas); nenhum outro perfil a recebe de partida, e a clínica dá a outro se quiser.
    /// </summary>
    [Permissao("Gestão", "ver a situação do sistema",
        Descricao = "Ver como o sistema está agora (quem está usando, quanto demora, fila do banco) e a caixa de erros, e marcar um erro como resolvido. Não mostra dado de paciente.")]
    public const string VerSituacao = "Gestao.VerSituacao";

    /// <summary>
    /// v122: a porta "Resultado e projeção" (o resultado do mês ao lado do anterior e a projeção de caixa de 30, 60 e 90 dias). Só
    /// leitura; as leituras de origem pedem também Financeiro.Ver (a permissão nova nunca abre dinheiro a quem não o vê). Nasce no
    /// Gerente (o Master tem todas).
    /// </summary>
    [Permissao("Gestão", "ver o resultado e a projeção", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Ver o resultado do mês (recebido, repasses, contas pagas e o que sobrou) ao lado do mês anterior e a projeção de caixa dos próximos 30, 60 e 90 dias. Só leitura.")]
    public const string VerResultado = "Gestao.VerResultado";

    /// <summary>
    /// v122: a porta "Produção e agenda" (produção por profissional, ocupação, faltas e cancelamentos, e o ranking dos
    /// atendimentos). Só leitura; pede também Financeiro.Ver, como acima. Nasce no Gerente.
    /// </summary>
    [Permissao("Gestão", "ver a produção e a agenda", PerfisDePartida = PerfilDePartida.Gerente,
        Descricao = "Ver a produção de cada profissional (atendimentos, faturado, recebido, repasse e o que fica na clínica), a ocupação da agenda, as faltas e os cancelamentos e o ranking dos atendimentos. Só leitura.")]
    public const string VerProducao = "Gestao.VerProducao";
}
