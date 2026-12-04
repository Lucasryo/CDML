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
}
