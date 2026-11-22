using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

public sealed record LinhaDeUsuario(
    Guid Id, string Nome, string Email, Guid PerfilId, string Perfil, bool SegundoFatorCadastrado,
    bool SenhaProvisoria, DateTimeOffset? UltimaEntradaEm, bool Ativo, DateTimeOffset? BloqueadoAte);

/// <param name="OQueVe">A frase da tela: o que quem usa este perfil vê (<see cref="PerfisDoSistema.OQueVe"/>).</param>
public sealed record LinhaDePerfil(Guid Id, string Nome, bool TodasAsPermissoes, PerfilDePartida Partida, IReadOnlyList<string> Permissoes, string OQueVe);

public sealed record AcessosDoUsuario(Guid UsuarioId, string Nome, Guid PerfilId, IReadOnlySet<string> DoPerfil, IReadOnlySet<string> Efetivas, bool PerfilTemTodas);

public sealed record LinhaDoHistorico(DateTimeOffset Quando, TipoDeEventoDeAcesso Tipo, string Email, string? Autor, string Detalhe);

/// <summary>
/// O que o gestor faz na tela "Usuários e acessos". Cada método confere a permissão (a segunda
/// barreira: a tela já esconde o botão, mas o serviço recusa de qualquer jeito), grava o evento
/// no mesmo salvamento e avisa o cache para a mudança valer na próxima tela da pessoa.
/// </summary>
public sealed class ServicoDeUsuarios(
    IRepositorioDeAcesso repositorio,
    IUsuarioAtual usuarioAtual,
    IHashDeSenha hash,
    IRelogio relogio,
    CatalogoDePermissoes catalogo,
    IAvisoDeMudancaDeAcesso aviso)
{
    /// <summary>Tudo se grava em UTC (o PostgreSQL recusa outro fuso); a hora de Brasília é só para mostrar.</summary>
    private DateTimeOffset Agora => relogio.Agora.ToUniversalTime();

    public const string FraseSemPermissao = "Você não tem permissão para gerenciar acessos. Peça ao gestor da clínica.";
    /// <summary>Administrar acessos não se dá a outro perfil nem a uma pessoa (decisão do dono, 15/11/2026).</summary>
    public const string FraseSoDoMaster = "Administrar usuários, perfis e permissões é só do perfil Master. Para esta pessoa administrar acessos, troque o perfil dela para Master.";

    public static readonly TimeSpan ValidadeDaSenhaProvisoria = TimeSpan.FromHours(72);
    public static readonly TimeSpan ValidadeDoCodigoAvulso = TimeSpan.FromHours(24);

    public bool PodeGerenciar => usuarioAtual.Pode(PermissoesDoAcesso.Gerenciar);

    public async Task<IReadOnlyList<LinhaDeUsuario>> ListarAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDoAcesso.Gerenciar);
        var perfis = (await repositorio.PerfisAsync(ct)).ToDictionary(p => p.Id);
        return (await repositorio.UsuariosAsync(ct))
            .OrderByDescending(u => u.Ativo).ThenBy(u => u.Nome, StringComparer.CurrentCulture)
            .Select(u => new LinhaDeUsuario(u.Id, u.Nome, u.Email, u.PerfilId, perfis.TryGetValue(u.PerfilId, out var p) ? p.Nome : "—",
                u.SegundoFatorCadastrado, u.SenhaEhProvisoria, u.UltimaEntradaEm, u.Ativo, u.EstaBloqueado(Agora) ? u.BloqueadoAte : null))
            .ToList();
    }

    /// <summary>
    /// Quantas pessoas ativas entram no sistema além do Master: só o número, sem nome nem e-mail, para o passo "Usuários" da
    /// primeira configuração fechar também para quem não administra acessos (o Gerente). Pede só alguém logado.
    /// </summary>
    public async Task<int> PessoasDaEquipeAtivasAsync(CancellationToken ct = default)
    {
        if (usuarioAtual.Id is null) throw new AcessoNegadoException(FraseSemPermissao);
        var master = (await repositorio.PerfisAsync(ct)).Where(p => p.TodasAsPermissoes).Select(p => p.Id).ToHashSet();
        return (await repositorio.UsuariosAsync(ct)).Count(u => u.Ativo && !master.Contains(u.PerfilId));
    }

    public async Task<IReadOnlyList<LinhaDePerfil>> PerfisAsync(CancellationToken ct = default)
    {
        Exigir(PermissoesDoAcesso.Gerenciar);
        // O Master primeiro; depois os de partida, na ordem do sistema (Gerente, Financeiro…); por fim os da clínica, por nome.
        return (await repositorio.PerfisAsync(ct))
            .OrderByDescending(p => p.TodasAsPermissoes)
            .ThenBy(p => OrdemDaPartida(p.Partida))
            .ThenBy(p => p.Nome, StringComparer.CurrentCulture)
            .Select(p => new LinhaDePerfil(p.Id, p.Nome, p.TodasAsPermissoes, p.Partida, p.TodasAsPermissoes ? catalogo.Codigos.ToList() : NoCatalogo(p.Permissoes),
                PerfisDoSistema.OQueVe(p.Partida, p.TodasAsPermissoes)))
            .ToList();
    }

    /// <summary>Cria a pessoa com uma senha provisória (72 h), mostrada UMA vez ao gestor. Segundo fator: cadastrado por ela na primeira entrada.</summary>
    public async Task<ResultadoDeAcesso> CriarAsync(string nome, string email, Guid perfilId, CancellationToken ct = default)
    {
        if (!PodeGerenciar)
        {
            return ResultadoDeAcesso.Recusa(FraseSemPermissao);
        }

        var emailNormalizado = Usuario.NormalizarEmail(email);
        if (string.IsNullOrWhiteSpace(nome))
        {
            return ResultadoDeAcesso.Recusa("Escreva o nome da pessoa.");
        }

        if (!EmailParece(emailNormalizado))
        {
            return ResultadoDeAcesso.Recusa("Escreva um e-mail válido, como nome@clinica.com.br.");
        }

        if (await repositorio.UsuarioPorEmailAsync(emailNormalizado, ct) is not null)
        {
            return ResultadoDeAcesso.Recusa("Já existe um usuário com esse e-mail.");
        }

        var perfil = await repositorio.PerfilAsync(perfilId, ct);
        if (perfil is null)
        {
            return ResultadoDeAcesso.Recusa("Escolha um perfil.");
        }

        var agora = Agora;
        var provisoria = Segredos.SenhaProvisoria();
        var usuario = new Usuario(nome, emailNormalizado, perfil.Id, hash.Calcular(provisoria), agora, agora + ValidadeDaSenhaProvisoria);
        repositorio.Acrescentar(usuario);
        Registrar(usuario, TipoDeEventoDeAcesso.UsuarioCriado, $"Criado com o perfil {perfil.Nome}; senha provisória de 72 h.");
        await repositorio.SalvarAsync(ct);
        return ResultadoDeAcesso.Feito(provisoria);
    }

    /// <summary>
    /// Só as permissões que existem hoje. Um perfil gravado antes de uma função sair do sistema (a triagem e os exames em parceria,
    /// 22/11/2026) ainda guarda o código antigo: a tela não o mostra, e salvar o perfil não o recusa como "desconhecida".
    /// </summary>
    private List<string> NoCatalogo(IEnumerable<string> codigos) => codigos.Where(catalogo.Existe).ToList();

    public async Task<AcessosDoUsuario?> AcessosAsync(Guid usuarioId, CancellationToken ct = default)
    {
        Exigir(PermissoesDoAcesso.Gerenciar);
        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        var perfil = usuario is null ? null : await repositorio.PerfilAsync(usuario.PerfilId, ct);
        if (usuario is null || perfil is null)
        {
            return null;
        }

        var doPerfil = new HashSet<string>(perfil.TodasAsPermissoes ? catalogo.Codigos : NoCatalogo(perfil.Permissoes), StringComparer.Ordinal);
        return new AcessosDoUsuario(usuario.Id, usuario.Nome, perfil.Id, doPerfil,
            new HashSet<string>(NoCatalogo(usuario.PermissoesEfetivas(perfil, catalogo.Codigos)), StringComparer.Ordinal), perfil.TodasAsPermissoes);
    }

    /// <summary>
    /// Define o perfil e o conjunto EXATO de permissões que a pessoa terá (o que a tela marcou).
    /// O serviço guarda só a diferença para o perfil: se o perfil mudar depois, a pessoa acompanha.
    /// </summary>
    public async Task<ResultadoDeAcesso> DefinirAcessosAsync(Guid usuarioId, Guid perfilId, IEnumerable<string> marcadas, CancellationToken ct = default)
    {
        if (!PodeGerenciar)
        {
            return ResultadoDeAcesso.Recusa(FraseSemPermissao);
        }

        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        var perfil = await repositorio.PerfilAsync(perfilId, ct);
        if (usuario is null || perfil is null)
        {
            return ResultadoDeAcesso.Recusa("Usuário ou perfil não encontrado. Recarregue a tela.");
        }

        var desejadas = new HashSet<string>(marcadas, StringComparer.Ordinal);
        var desconhecidas = desejadas.Where(p => !catalogo.Existe(p)).ToList();
        if (desconhecidas.Count > 0)
        {
            return ResultadoDeAcesso.Recusa("Permissão desconhecida: " + string.Join(", ", desconhecidas) + ". Recarregue a tela.");
        }

        var doPerfil = new HashSet<string>(perfil.TodasAsPermissoes ? catalogo.Codigos : NoCatalogo(perfil.Permissoes), StringComparer.Ordinal);
        var extras = desejadas.Except(doPerfil).ToList();
        var retiradas = perfil.TodasAsPermissoes ? [] : doPerfil.Except(desejadas).ToList();

        if (!perfil.TodasAsPermissoes && extras.Where(ClassificacaoDasPermissoes.SoDoMaster).Except(usuario.PermissoesExtras, StringComparer.Ordinal).Any())
        {
            return ResultadoDeAcesso.Recusa(FraseSoDoMaster);
        }

        var teraGerenciar = perfil.TodasAsPermissoes || desejadas.Contains(PermissoesDoAcesso.Gerenciar);
        if (!teraGerenciar && await FicariaSemGestorAsync(usuario.Id, ct))
        {
            return ResultadoDeAcesso.Recusa("A clínica ficaria sem ninguém que gerencie acessos. Dê essa permissão a outra pessoa antes.");
        }

        var antes = $"{CDML.Aplicacao.Financeiro.Plural.Contagem(usuario.PermissoesExtras.Count, "extra", "extras")}, {CDML.Aplicacao.Financeiro.Plural.Contagem(usuario.PermissoesRetiradas.Count, "retirada", "retiradas")}";
        var perfilAntes = usuario.PerfilId;
        usuario.DefinirAcessos(perfil.Id, extras, retiradas);
        Registrar(usuario, TipoDeEventoDeAcesso.AcessosAlterados,
            $"Perfil {(perfilAntes == perfil.Id ? "mantido" : "trocado")}: {perfil.Nome}. Antes: {antes}. " +
            $"Agora: extras [{string.Join(", ", extras.Order(StringComparer.Ordinal))}], retiradas [{string.Join(", ", retiradas.Order(StringComparer.Ordinal))}].");
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return ResultadoDeAcesso.Feito();
    }

    /// <summary>Muda as permissões de um perfil (vale para todos que o usam). O Master não se muda: ele tem todas.</summary>
    public async Task<ResultadoDeAcesso> DefinirPermissoesDoPerfilAsync(Guid perfilId, IEnumerable<string> permissoes, CancellationToken ct = default)
    {
        if (!PodeGerenciar)
        {
            return ResultadoDeAcesso.Recusa(FraseSemPermissao);
        }

        var perfil = await repositorio.PerfilAsync(perfilId, ct);
        if (perfil is null)
        {
            return ResultadoDeAcesso.Recusa("Perfil não encontrado. Recarregue a tela.");
        }

        if (perfil.TodasAsPermissoes)
        {
            return ResultadoDeAcesso.Recusa($"O perfil {perfil.Nome} tem todas as permissões e não se altera.");
        }

        var lista = permissoes.Distinct(StringComparer.Ordinal).ToList();
        var desconhecidas = lista.Where(p => !catalogo.Existe(p)).ToList();
        if (desconhecidas.Count > 0)
        {
            return ResultadoDeAcesso.Recusa("Permissão desconhecida: " + string.Join(", ", desconhecidas) + ". Recarregue a tela.");
        }

        if (lista.Where(ClassificacaoDasPermissoes.SoDoMaster).Except(perfil.Permissoes, StringComparer.Ordinal).Any())
        {
            return ResultadoDeAcesso.Recusa(FraseSoDoMaster);
        }

        if (!lista.Contains(PermissoesDoAcesso.Gerenciar) && perfil.Permissoes.Contains(PermissoesDoAcesso.Gerenciar))
        {
            var usuarios = await repositorio.UsuariosAsync(ct);
            var outrosComGerenciar = await ContarComGerenciarAsync(usuarios.Where(u => u.PerfilId != perfil.Id), ct)
                + usuarios.Count(u => u.Ativo && u.PerfilId == perfil.Id && u.PermissoesExtras.Contains(PermissoesDoAcesso.Gerenciar));
            if (outrosComGerenciar == 0)
            {
                return ResultadoDeAcesso.Recusa("A clínica ficaria sem ninguém que gerencie acessos. Dê essa permissão a outra pessoa antes.");
            }
        }

        perfil.DefinirPermissoes(lista);
        repositorio.Registrar(new EventoDeAcesso(Agora, TipoDeEventoDeAcesso.PerfilAlterado, null, string.Empty, usuarioAtual.Id,
            $"Perfil {perfil.Nome}: [{string.Join(", ", perfil.Permissoes)}].", null));
        await repositorio.SalvarAsync(ct);
        aviso.MudouTudo();
        return ResultadoDeAcesso.Feito();
    }

    public async Task<ResultadoDeAcesso> DesativarAsync(Guid usuarioId, CancellationToken ct = default)
    {
        if (!PodeGerenciar)
        {
            return ResultadoDeAcesso.Recusa(FraseSemPermissao);
        }

        if (usuarioId == usuarioAtual.Id)
        {
            return ResultadoDeAcesso.Recusa("Você não pode desativar o seu próprio acesso.");
        }

        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        if (usuario is null || !usuario.Ativo)
        {
            return ResultadoDeAcesso.Recusa("Usuário não encontrado ou já desativado. Recarregue a tela.");
        }

        if (await FicariaSemGestorAsync(usuario.Id, ct))
        {
            return ResultadoDeAcesso.Recusa("A clínica ficaria sem ninguém que gerencie acessos. Dê essa permissão a outra pessoa antes.");
        }

        usuario.Desativar();
        Registrar(usuario, TipoDeEventoDeAcesso.UsuarioDesativado, "Acesso desativado; sessões abertas derrubadas.");
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return ResultadoDeAcesso.Feito();
    }

    public Task<ResultadoDeAcesso> ReativarAsync(Guid usuarioId, CancellationToken ct = default) =>
        AlterarAsync(usuarioId, u => u.Reativar(), TipoDeEventoDeAcesso.UsuarioReativado, "Acesso reativado.", ct);

    public Task<ResultadoDeAcesso> DesbloquearAsync(Guid usuarioId, CancellationToken ct = default) =>
        AlterarAsync(usuarioId, u => u.Desbloquear(), TipoDeEventoDeAcesso.Desbloqueado, "Desbloqueado pelo gestor.", ct);

    /// <summary>Senha provisória nova (72 h), mostrada UMA vez ao gestor. Derruba as sessões abertas da pessoa.</summary>
    public async Task<ResultadoDeAcesso> RedefinirSenhaAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var provisoria = Segredos.SenhaProvisoria();
        var calculada = hash.Calcular(provisoria);
        var resultado = await AlterarAsync(usuarioId, u => u.DefinirSenhaProvisoria(calculada, Agora + ValidadeDaSenhaProvisoria),
            TipoDeEventoDeAcesso.SenhaProvisoriaDefinida, "Senha provisória de 72 h definida pelo gestor.", ct);
        return resultado.Ok ? ResultadoDeAcesso.Feito(provisoria) : resultado;
    }

    /// <summary>
    /// "Perdi o celular": um código de recuperação avulso (24 h, uso único), mostrado UMA vez ao
    /// gestor, que o passa à pessoa por um canal de confiança. Com ele, ela entra e cadastra o aplicativo de novo.
    /// </summary>
    public async Task<ResultadoDeAcesso> EmitirCodigoDeRecuperacaoAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var codigo = Segredos.CodigoDeRecuperacao();
        var agora = Agora;
        var resultado = await AlterarAsync(usuarioId,
            u => repositorio.Acrescentar(new CodigoDeRecuperacao(u.Id, Segredos.Resumo(codigo), agora, agora + ValidadeDoCodigoAvulso, emitidoPeloGestor: true)),
            TipoDeEventoDeAcesso.CodigoDeRecuperacaoEmitido, "Código de recuperação avulso (24 h) emitido pelo gestor.", ct);
        return resultado.Ok ? ResultadoDeAcesso.Feito(codigo) : resultado;
    }

    public async Task<IReadOnlyList<LinhaDoHistorico>> HistoricoAsync(int maximo = 200, Guid? usuarioId = null, CancellationToken ct = default)
    {
        Exigir(PermissoesDoAcesso.VerHistorico);
        var nomes = (await repositorio.UsuariosAsync(ct)).ToDictionary(u => u.Id, u => u.Nome);
        return (await repositorio.EventosAsync(maximo, usuarioId, ct))
            .Select(e => new LinhaDoHistorico(e.Quando, e.Tipo, e.Email, e.AutorId is { } a && nomes.TryGetValue(a, out var n) ? n : null, e.Detalhe))
            .ToList();
    }

    private async Task<ResultadoDeAcesso> AlterarAsync(Guid usuarioId, Action<Usuario> alterar, TipoDeEventoDeAcesso tipo, string detalhe, CancellationToken ct)
    {
        if (!PodeGerenciar)
        {
            return ResultadoDeAcesso.Recusa(FraseSemPermissao);
        }

        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        if (usuario is null)
        {
            return ResultadoDeAcesso.Recusa("Usuário não encontrado. Recarregue a tela.");
        }

        alterar(usuario);
        Registrar(usuario, tipo, detalhe);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return ResultadoDeAcesso.Feito();
    }

    /// <summary>Verdadeiro se, tirando esta pessoa, nenhum usuário ativo ficaria podendo gerenciar acessos.</summary>
    private async Task<bool> FicariaSemGestorAsync(Guid saindo, CancellationToken ct) =>
        await ContarComGerenciarAsync((await repositorio.UsuariosAsync(ct)).Where(u => u.Id != saindo), ct) == 0;

    private async Task<int> ContarComGerenciarAsync(IEnumerable<Usuario> usuarios, CancellationToken ct)
    {
        var perfis = (await repositorio.PerfisAsync(ct)).ToDictionary(p => p.Id);
        return usuarios.Count(u => u.Ativo && perfis.TryGetValue(u.PerfilId, out var p) &&
                                    u.PermissoesEfetivas(p, catalogo.Codigos).Contains(PermissoesDoAcesso.Gerenciar));
    }

    private static int OrdemDaPartida(PerfilDePartida partida)
    {
        for (var i = 0; i < PerfisDoSistema.DePartida.Count; i++)
        {
            if (PerfisDoSistema.DePartida[i].Partida == partida)
            {
                return i;
            }
        }

        return int.MaxValue;
    }

    private void Exigir(string permissao)
    {
        if (!usuarioAtual.Pode(permissao))
        {
            throw new AcessoNegadoException(FraseSemPermissao);
        }
    }

    private void Registrar(Usuario usuario, TipoDeEventoDeAcesso tipo, string detalhe) =>
        repositorio.Registrar(new EventoDeAcesso(Agora, tipo, usuario.Id, usuario.Email, usuarioAtual.Id, detalhe, null));

    private static bool EmailParece(string email) =>
        email.Length is >= 5 and <= 200 && email.IndexOf('@', StringComparison.Ordinal) is > 0 and var arroba &&
        email.IndexOf('.', arroba) > arroba + 1 && !email.EndsWith('.') && !email.Contains(' ', StringComparison.Ordinal);
}

/// <summary>Leitura recusada por falta de permissão. A tela a pega e mostra a frase.</summary>
public sealed class AcessoNegadoException(string mensagem) : Exception(mensagem);
