namespace CDML.Dominio.Acesso;

/// <summary>As permissões do próprio módulo de acesso.</summary>
public static class PermissoesDoAcesso
{
    [Permissao("Usuários e acessos", "gerenciar",
        Descricao = "Criar usuários, definir perfis e permissões, desbloquear e emitir código de recuperação.")]
    public const string Gerenciar = "Acessos.Gerenciar";

    [Permissao("Usuários e acessos", "ver histórico",
        Descricao = "Ler a trilha de entradas e de alterações de acesso.")]
    public const string VerHistorico = "Acessos.VerHistorico";

    [Permissao("Usuários e acessos", "configurar recursos",
        Descricao = "Ligar e desligar recursos do sistema por ambiente, perfil ou usuário, sem publicar de novo (Configuração › Recursos).")]
    public const string ConfigurarRecursos = "Acessos.Recursos";
}
