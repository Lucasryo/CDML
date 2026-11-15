using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>
/// O que a implantação faz uma vez (o primeiro gestor, no perfil Master) e o que toda partida faz (perfis de
/// partida e permissões de módulo novo). Não pede login: é chamado pelo comando de linha e pela
/// partida da aplicação, nunca por tela.
/// </summary>
public sealed class PreparacaoDoAcesso(
    IRepositorioDeAcesso repositorio,
    IHashDeSenha hash,
    IRelogio relogio,
    CatalogoDePermissoes catalogo,
    IAvisoDeMudancaDeAcesso aviso)
{
    /// <summary>Tudo se grava em UTC (o PostgreSQL recusa outro fuso); a hora de Brasília é só para mostrar.</summary>
    private DateTimeOffset Agora => relogio.Agora.ToUniversalTime();

    /// <summary>
    /// Garante o Master e os perfis de partida (Gerente, Financeiro, Faturamento, Recepção, Profissional) e entrega aos
    /// perfis de partida as permissões que aparecem pela primeira vez. Permissão já vista não volta: se o Master a tirou
    /// de um perfil, ela continua tirada. Perfil de partida que nasce agora nasce com o que lhe cabe pelo catálogo (o
    /// Gerente, com toda a operação). O antigo "Gestor" passa a se chamar Master, uma vez, com evento na trilha. Tudo é
    /// idempotente: a segunda partida não muda nada. Devolve quantas permissões novas foram incorporadas.
    /// </summary>
    public async Task<int> PrepararAsync(CancellationToken ct = default)
    {
        var agora = Agora;
        var perfis = (await repositorio.PerfisAsync(ct)).ToList();
        var mudouPerfil = false;
        var master = perfis.FirstOrDefault(p => p.TodasAsPermissoes);
        if (master is null)
        {
            master = new Perfil(NomeLivre(perfis, Perfil.NomeMaster), todasAsPermissoes: true, PerfilDePartida.Nenhum, []);
            repositorio.Acrescentar(master);
            perfis.Add(master);
        }
        else if (master.Nome == Perfil.NomeGestor && !perfis.Any(p => p.Nome == Perfil.NomeMaster))
        {
            master.Renomear(Perfil.NomeMaster);
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PerfilAlterado, null, string.Empty, null,
                "O perfil Gestor passa a se chamar Master (decisão do dono, 15/11/2026). As pessoas e as permissões dele não mudam.", null));
            mudouPerfil = true;
        }

        var nascidos = new List<string>();
        foreach (var (nome, partida) in PerfisDoSistema.DePartida)
        {
            if (!perfis.Any(p => p.Partida == partida))
            {
                var perfil = new Perfil(NomeLivre(perfis, nome), todasAsPermissoes: false, partida, PerfisDoSistema.PermissoesDePartida(partida, catalogo));
                repositorio.Acrescentar(perfil);
                perfis.Add(perfil);
                nascidos.Add(perfil.Nome);
            }
        }

        // Na primeira partida da instalação o Master também é novo: só os perfis que chegam depois viram evento.
        if (nascidos.Count > 0 && await repositorio.ExisteUsuarioAsync(ct))
        {
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PerfilAlterado, null, string.Empty, null,
                "Perfis de partida criados: " + string.Join(", ", nascidos) + ". Ninguém foi movido para eles.", null));
            mudouPerfil = true;
        }

        var conhecidas = await repositorio.PermissoesConhecidasAsync(ct);
        var novas = catalogo.Todas.Where(p => !conhecidas.Contains(p.Codigo)).ToList();
        foreach (var permissao in novas)
        {
            foreach (var perfil in perfis.Where(p => !p.TodasAsPermissoes && PerfisDoSistema.Recebe(p.Partida, permissao)))
            {
                perfil.Acrescentar(permissao.Codigo);
            }

            repositorio.Acrescentar(new PermissaoConhecida(permissao.Codigo, agora));
        }

        if (novas.Count > 0)
        {
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PermissoesNovasIncorporadas, null, string.Empty, null,
                "Permissões novas: " + string.Join(", ", novas.Select(p => p.Codigo)) + ".", null));
        }

        await repositorio.SalvarAsync(ct);
        if (novas.Count > 0 || mudouPerfil)
        {
            aviso.MudouTudo();
        }

        return novas.Count;
    }

    /// <summary>O nome pedido, ou "Nome (padrão)" se a clínica já criou um perfil com esse nome (o nome é único).</summary>
    private static string NomeLivre(List<Perfil> perfis, string nome) =>
        perfis.Any(p => string.Equals(p.Nome, nome, StringComparison.OrdinalIgnoreCase)) ? $"{nome} (padrão)" : nome;

    /// <summary>
    /// Cria o primeiro gestor, só quando ainda não há usuário nenhum. A senha é provisória,
    /// sorteada aqui e devolvida UMA vez para quem roda o comando; vence em 72 h e é trocada na
    /// primeira entrada, quando também se cadastra o aplicativo autenticador (obrigatório).
    /// Nenhuma senha padrão existe no código.
    /// </summary>
    public async Task<ResultadoDeAcesso> CriarPrimeiroGestorAsync(string nome, string email, CancellationToken ct = default)
    {
        await PrepararAsync(ct);
        if (await repositorio.ExisteUsuarioAsync(ct))
        {
            return ResultadoDeAcesso.Recusa("Já existe usuário nesta instalação. O próximo acesso é criado pelo gestor, na tela Usuários e acessos.");
        }

        var emailNormalizado = Usuario.NormalizarEmail(email);
        if (string.IsNullOrWhiteSpace(nome) || !emailNormalizado.Contains('@', StringComparison.Ordinal))
        {
            return ResultadoDeAcesso.Recusa("Informe o nome e um e-mail válido do gestor.");
        }

        var gestor = (await repositorio.PerfisAsync(ct)).First(p => p.TodasAsPermissoes);   // o Master
        var agora = Agora;
        var provisoria = Segredos.SenhaProvisoria();
        var usuario = new Usuario(nome, emailNormalizado, gestor.Id, hash.Calcular(provisoria), agora, agora + ServicoDeUsuarios.ValidadeDaSenhaProvisoria);
        repositorio.Acrescentar(usuario);
        repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PrimeiroGestorCriado, usuario.Id, usuario.Email, null,
            "Primeiro gestor criado pelo comando de implantação; senha provisória de 72 h; segundo fator pendente.", null));
        await repositorio.SalvarAsync(ct);
        return ResultadoDeAcesso.Feito(provisoria);
    }

    /// <summary>
    /// A porta de emergência do servidor (quem tem acesso à máquina): senha provisória nova para
    /// um usuário e, se pedido, o aplicativo autenticador zerado. Serve para quando o único gestor
    /// perdeu senha e celular. Fica na trilha como ato do comando de implantação.
    /// </summary>
    public async Task<ResultadoDeAcesso> SenhaProvisoriaPeloServidorAsync(string email, bool zerarAplicativo, CancellationToken ct = default)
    {
        var usuario = await repositorio.UsuarioPorEmailAsync(Usuario.NormalizarEmail(email), ct);
        if (usuario is null)
        {
            return ResultadoDeAcesso.Recusa("Nenhum usuário com esse e-mail.");
        }

        var agora = Agora;
        var provisoria = Segredos.SenhaProvisoria();
        usuario.DefinirSenhaProvisoria(hash.Calcular(provisoria), agora + ServicoDeUsuarios.ValidadeDaSenhaProvisoria);
        usuario.Reativar();
        if (zerarAplicativo)
        {
            usuario.ZerarSegundoFator();
        }

        repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.SenhaProvisoriaDefinida, usuario.Id, usuario.Email, null,
            "Senha provisória de 72 h pelo comando do servidor" + (zerarAplicativo ? "; aplicativo autenticador zerado." : "."), null));
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return ResultadoDeAcesso.Feito(provisoria);
    }
}
