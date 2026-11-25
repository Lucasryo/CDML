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
}
