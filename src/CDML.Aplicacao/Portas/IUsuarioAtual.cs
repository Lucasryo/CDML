namespace CDML.Aplicacao.Portas;

/// <summary>
/// Quem fez login nesta sessão. Toda ação com dinheiro registra este usuário na trilha, nunca o
/// nome da máquina. Implementado pela frente de entrada (identidade); nos testes, um falso.
/// </summary>
public interface IUsuarioAtual
{
    /// <summary>Nulo quando ninguém está autenticado (tarefa em segundo plano, por exemplo).</summary>
    Guid? Id { get; }

    string Nome { get; }

    /// <summary>A permissão vem do cadastro de acessos que o gestor define; o nome é uma constante do módulo dono.</summary>
    bool Pode(string permissao);
}
