using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>Leitura e gravação do acesso. Uma implementação (EF), e um salvamento por ato: o evento da trilha vai junto.</summary>
public interface IRepositorioDeAcesso
{
    Task<Usuario?> UsuarioPorEmailAsync(string emailNormalizado, CancellationToken ct = default);

    Task<Usuario?> UsuarioAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Usuario>> UsuariosAsync(CancellationToken ct = default);

    Task<bool> ExisteUsuarioAsync(CancellationToken ct = default);

    Task<Perfil?> PerfilAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Perfil>> PerfisAsync(CancellationToken ct = default);

    Task<IReadOnlyList<CodigoDeRecuperacao>> CodigosDeRecuperacaoAsync(Guid usuarioId, CancellationToken ct = default);

    Task<PedidoDeRedefinicao?> PedidoDeRedefinicaoAsync(string hashDoToken, CancellationToken ct = default);

    Task<PedidoDeRedefinicao?> UltimoPedidoDeRedefinicaoAsync(Guid usuarioId, CancellationToken ct = default);

    /// <summary>Os pedidos de redefinição ainda não usados do usuário (para invalidar todos quando a senha muda).</summary>
    Task<IReadOnlyList<PedidoDeRedefinicao>> PedidosDeRedefinicaoAbertosAsync(Guid usuarioId, CancellationToken ct = default);

    Task<IReadOnlySet<string>> PermissoesConhecidasAsync(CancellationToken ct = default);

    Task<IReadOnlyList<EventoDeAcesso>> EventosAsync(int maximo, Guid? usuarioId, CancellationToken ct = default);

    void Acrescentar(Usuario usuario);

    void Acrescentar(Perfil perfil);

    void Acrescentar(CodigoDeRecuperacao codigo);

    void Acrescentar(PedidoDeRedefinicao pedido);

    void Acrescentar(PermissaoConhecida permissao);

    /// <summary>Tira um perfil que ninguém usa. Só a preparação do acesso chama, quando um perfil de partida sai do sistema.</summary>
    void Remover(Perfil perfil);

    /// <summary>
    /// Conta uma senha ou código errado NO BANCO, de forma atômica (pentest 20/11: tentativas em paralelo liam o mesmo contador
    /// e o bloqueio não chegava). Na quinta seguida, bloqueia. Grava na hora, fora do salvamento do ato, e devolve o usuário
    /// rastreado com os valores do banco. Verdadeiro se ESTA falha bloqueou.
    /// </summary>
    Task<bool> RegistrarFalhaAsync(Usuario usuario, DateTimeOffset agora, CancellationToken ct = default);

    /// <summary>Põe o evento no MESMO salvamento do ato. Não grava sozinho.</summary>
    void Registrar(EventoDeAcesso evento);

    Task SalvarAsync(CancellationToken ct = default);
}

public enum ConferenciaDeSenha
{
    Errada,
    Certa,

    /// <summary>Certa, mas calculada com parâmetros antigos: recalcule e grave o hash novo.</summary>
    CertaPrecisaRecalcular
}

/// <summary>Hash de senha. Implementação: PBKDF2-HMAC-SHA256 (ver docs/decisoes/acesso-01-senha-e-segundo-fator.md).</summary>
public interface IHashDeSenha
{
    string Calcular(string senha);

    ConferenciaDeSenha Conferir(string senha, string hashGravado);

    /// <summary>Gasta o mesmo tempo de uma conferência de verdade: e-mail inexistente não responde mais rápido.</summary>
    void ConferirEmVao(string senha);
}

/// <summary>Cifra o segredo do segundo fator antes de ir para o banco. As chaves ficam fora do banco.</summary>
public interface IProtecaoDeSegredos
{
    string Cifrar(byte[] segredo);

    byte[] Decifrar(string cifrado);
}

/// <summary>Avisa quem guarda as permissões em memória que algo mudou (a mudança vale na próxima tela).</summary>
public interface IAvisoDeMudancaDeAcesso
{
    void Mudou(Guid usuarioId);

    void MudouTudo();
}
