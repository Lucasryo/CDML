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
    /// <summary>
    /// O número do antigo perfil de partida Faturamento (aposentado em 15/11/2026: Financeiro e Faturamento são um perfil
    /// só). Pode estar gravado numa instalação anterior; o número não volta a ser usado no enum.
    /// </summary>
    public const PerfilDePartida PartidaDoFaturamentoAntigo = (PerfilDePartida)2;

    /// <summary>Tudo se grava em UTC (o PostgreSQL recusa outro fuso); a hora de Brasília é só para mostrar.</summary>
    private DateTimeOffset Agora => relogio.Agora.ToUniversalTime();

    /// <summary>
    /// Garante o Master e os perfis de partida (<see cref="PerfisDoSistema.DePartida"/>) e entrega aos perfis de partida
    /// as permissões que aparecem pela primeira vez. Permissão já vista não volta: se o Master a tirou de um perfil, ela
    /// continua tirada. Perfil de partida que nasce agora nasce com o que lhe cabe pelo catálogo (o Gerente, com toda a
    /// operação). Permissão nova que herda de outra (<see cref="PermissaoDeclarada.HerdaDe"/>) chega a quem tinha a de
    /// origem. O antigo "Gestor" passa a se chamar Master e o antigo perfil de partida Faturamento se une ao Financeiro,
    /// uma vez, com evento na trilha; os <see cref="PerfisDoSistema.Ajustes"/> se aplicam uma vez. Tudo é idempotente: a
    /// segunda partida não muda nada. Devolve quantas permissões novas foram incorporadas.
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

        var conhecidas = await repositorio.PermissoesConhecidasAsync(ct);
        mudouPerfil |= await UnirFaturamentoAoFinanceiroAsync(perfis, agora, ct);

        var nascidos = new List<string>();
        var existiam = perfis.ToList();   // a herança só vale para o perfil que já existia: o que nasce agora vem do catálogo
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

        var novas = catalogo.Todas.Where(p => !conhecidas.Contains(p.Codigo)).ToList();
        // Herança: só quando a permissão de origem já era conhecida (numa instalação nova as duas chegam juntas e cada
        // perfil recebe o que o catálogo lhe dá), e olhando o perfil como estava ANTES dos ajustes desta partida.
        bool Herda(PermissaoDeclarada p) => p.HerdaDe is { } origem && conhecidas.Contains(origem);
        var usuarios = novas.Any(Herda) ? await repositorio.UsuariosAsync(ct) : [];
        foreach (var permissao in novas)
        {
            foreach (var perfil in perfis.Where(p => !p.TodasAsPermissoes
                         && (PerfisDoSistema.Recebe(p.Partida, permissao)
                             || (Herda(permissao) && existiam.Contains(p) && p.Permissoes.Contains(permissao.HerdaDe!, StringComparer.Ordinal)))))
            {
                perfil.Acrescentar(permissao.Codigo);
            }

            if (Herda(permissao))
            {
                HerdarNasPessoas(usuarios, permissao.HerdaDe!, permissao.Codigo);
            }

            repositorio.Acrescentar(new PermissaoConhecida(permissao.Codigo, agora));
        }

        mudouPerfil |= AplicarAjustes(perfis, conhecidas, novas, agora);

        if (novas.Count > 0)
        {
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PermissoesNovasIncorporadas, null, string.Empty, null,
                ListaDasNovas(novas.Select(p => p.Codigo).ToList()), null));
        }

        await repositorio.SalvarAsync(ct);
        if (novas.Count > 0 || mudouPerfil)
        {
            aviso.MudouTudo();
        }

        return novas.Count;
    }

    /// <summary>
    /// Financeiro e Faturamento são um perfil só (decisão do dono, 15/11/2026). O Financeiro passa a fazer o que o antigo
    /// Faturamento fazia de partida (e o Financeiro agora recebe pelo catálogo). O antigo perfil sai se ninguém o usa; se
    /// alguém usa, fica como perfil da clínica, com as mesmas pessoas e permissões, para o Master decidir (ninguém perde
    /// acesso e ninguém ganha acesso sem o Master ver). Uma vez só: depois disso não há mais perfil com o número antigo.
    /// </summary>
    private async Task<bool> UnirFaturamentoAoFinanceiroAsync(List<Perfil> perfis, DateTimeOffset agora, CancellationToken ct)
    {
        var antigo = perfis.FirstOrDefault(p => p.Partida == PartidaDoFaturamentoAntigo);
        if (antigo is null)
        {
            return false;
        }

        var financeiro = perfis.FirstOrDefault(p => p.Partida == PerfilDePartida.Financeiro);
        var dadas = financeiro is null
            ? []
            : antigo.Permissoes.Where(c => !financeiro.Permissoes.Contains(c, StringComparer.Ordinal)
                && catalogo.Achar(c) is { } declarada && PerfisDoSistema.Recebe(PerfilDePartida.Financeiro, declarada)).ToList();
        foreach (var codigo in dadas)
        {
            financeiro!.Acrescentar(codigo);
        }

        var pessoas = (await repositorio.UsuariosAsync(ct)).Count(u => u.PerfilId == antigo.Id);
        string destino;
        if (pessoas == 0)
        {
            repositorio.Remover(antigo);
            perfis.Remove(antigo);
            destino = $"O perfil \"{antigo.Nome}\" não tinha ninguém e saiu.";
        }
        else
        {
            antigo.DeixarDeSerDePartida();
            destino = $"O perfil \"{antigo.Nome}\" continua, com as mesmas {pessoas} pessoa(s) e permissões, como perfil da clínica: o Master decide se as move para o Financeiro.";
        }

        repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PerfilAlterado, null, string.Empty, null,
            "Financeiro e Faturamento passam a ser um perfil só, o Financeiro (decisão do dono, 15/11/2026). "
            + (dadas.Count > 0 ? "O Financeiro recebe: " + string.Join(", ", dadas) + ". " : string.Empty) + destino, null));
        return true;
    }

    /// <summary>Quem tinha a permissão de origem como extra recebe a nova como extra; quem a tinha retirada fica com a nova retirada.</summary>
    private static void HerdarNasPessoas(IReadOnlyList<Usuario> usuarios, string origem, string nova)
    {
        foreach (var u in usuarios)
        {
            var extra = u.PermissoesExtras.Contains(origem, StringComparer.Ordinal);
            var retirada = u.PermissoesRetiradas.Contains(origem, StringComparer.Ordinal);
            if (extra || retirada)
            {
                u.DefinirAcessos(u.PerfilId, extra ? [.. u.PermissoesExtras, nova] : u.PermissoesExtras, retirada ? [.. u.PermissoesRetiradas, nova] : u.PermissoesRetiradas);
            }
        }
    }

    /// <summary>
    /// Cada ajuste de classificação, uma vez. Instalação em que a permissão é nova (primeira partida) não precisa dele: o
    /// perfil já a recebeu pelo catálogo; só se marca o ajuste como visto.
    /// </summary>
    private bool AplicarAjustes(List<Perfil> perfis, IReadOnlySet<string> conhecidas, IReadOnlyList<PermissaoDeclarada> novas, DateTimeOffset agora)
    {
        var aplicados = new List<string>();
        foreach (var ajuste in PerfisDoSistema.Ajustes.Where(a => !conhecidas.Contains(a.Chave) && catalogo.Existe(a.Permissao)))
        {
            if (!novas.Any(p => p.Codigo == ajuste.Permissao)
                && perfis.FirstOrDefault(p => p.Partida == ajuste.Partida && !p.TodasAsPermissoes) is { } perfil
                && !perfil.Permissoes.Contains(ajuste.Permissao, StringComparer.Ordinal))
            {
                perfil.Acrescentar(ajuste.Permissao);
                aplicados.Add($"{ajuste.Motivo} O perfil \"{perfil.Nome}\" recebe {ajuste.Permissao}.");
            }

            repositorio.Acrescentar(new PermissaoConhecida(ajuste.Chave, agora));
        }

        if (aplicados.Count > 0)
        {
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.PerfilAlterado, null, string.Empty, null, string.Join(" ", aplicados), null));
        }

        return aplicados.Count > 0;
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

    /// <summary>O teto da coluna do detalhe da trilha de acesso.</summary>
    private const int DetalheMaximo = 2000;

    /// <summary>
    /// v114: "Permissões novas: a, b, c." Num banco novo todas são novas e o catálogo cresce a cada rodada: a lista passou do teto da
    /// coluna e travava a partida. Passando, vão as que cabem e "e mais N".
    /// </summary>
    internal static string ListaDasNovas(IReadOnlyList<string> codigos)
    {
        var inteira = "Permissões novas: " + string.Join(", ", codigos) + ".";
        if (inteira.Length <= DetalheMaximo) return inteira;
        var cabem = new List<string>();
        var tamanho = "Permissões novas (".Length + 40;
        foreach (var c in codigos)
        {
            if (tamanho + c.Length + 2 > DetalheMaximo) break;
            cabem.Add(c);
            tamanho += c.Length + 2;
        }

        return $"Permissões novas ({codigos.Count}): {string.Join(", ", cabem)} e mais {codigos.Count - cabem.Count}.";
    }
}
