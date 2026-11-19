using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>
/// Segurança (auditoria de 19/11/2026, ordem do dono): o Master e o Gerente não assinam como profissional de saúde. Quem
/// assina no consultório é o usuário ligado ao profissional pela agenda; sem esta regra, a gestão ligava o próprio usuário
/// (ou trocava a ligação do médico) e emitia receita e atestado com o nome e o conselho dele. Vale na ligação
/// (<c>ServicoDaAgenda.DefinirGradeAsync</c>) e na leitura do profissional logado (<c>BaseDoConsultorio</c>), que cobre
/// ligação antiga já gravada.
/// </summary>
public static class GestaoNaoAssina
{
    public const string Frase =
        "O Master e o Gerente não assinam como profissional de saúde: ligue à agenda o usuário do próprio profissional.";

    public const string FraseDoProprioUsuario =
        "Você não pode ligar o seu próprio usuário a um profissional: peça a quem administra os acessos.";

    public const string FraseDaTroca =
        "Ligar ou trocar o usuário de um profissional é de quem administra os acessos (o Master): quem fica ligado assina como ele.";

    /// <summary>Os usuários da gestão: perfil com todas as permissões (Master) ou perfil de partida Gerente.</summary>
    public static IQueryable<Guid> UsuariosDaGestao(IDadosDoFinanceiro dados)
    {
        ArgumentNullException.ThrowIfNull(dados);
        return from u in dados.Ler<Usuario>()
               join p in dados.Ler<Perfil>() on u.PerfilId equals p.Id
               where p.TodasAsPermissoes || p.Partida == PerfilDePartida.Gerente
               select u.Id;
    }
}
