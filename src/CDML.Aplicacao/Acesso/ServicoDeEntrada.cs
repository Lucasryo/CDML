using System.Globalization;
using CDML.Aplicacao.Email;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Acesso;

/// <summary>
/// A entrada, passo a passo: senha → (trocar a provisória) → (cadastrar o aplicativo) → código.
/// Cada passo devolve a próxima etapa e grava o evento da trilha no mesmo salvamento. A tela não
/// decide nada: ela leva a pessoa para onde este serviço mandar.
/// </summary>
public sealed class ServicoDeEntrada(
    IRepositorioDeAcesso repositorio,
    IHashDeSenha hash,
    IProtecaoDeSegredos protecao,
    IRelogio relogio,
    IAvisoDeMudancaDeAcesso aviso,
    IEnvioDeEmail email,
    PoliticaDaEntrada? politica = null)
{
    private readonly PoliticaDaEntrada _politica = politica ?? new PoliticaDaEntrada();

    /// <summary>Tudo se grava em UTC (o PostgreSQL recusa outro fuso); a hora de Brasília é só para mostrar.</summary>
    private DateTimeOffset Agora => relogio.Agora.ToUniversalTime();

    /// <summary>
    /// A mesma frase para e-mail desconhecido, senha errada e conta bloqueada (auditoria de 19/11): a tela não confirma quem tem
    /// conta nem quando a senha estava certa durante o bloqueio. Ela já diz o que fazer se a pessoa errou várias vezes.
    /// </summary>
    public const string FraseDeRecusa =
        "E-mail ou senha não conferem. Confira e tente de novo. Depois de 5 tentativas erradas, a entrada espera 5 minutos (ou o gestor desbloqueia).";
    public const string FraseDeCodigoErrado = "O código não confere. Ele muda a cada 30 segundos: use o que aparece agora no aplicativo.";
    public const string FraseDeCodigoDeRecuperacaoErrado = "Esse código de recuperação não confere ou já foi usado.";
    public const string FraseDeContaInativa = "Este acesso está desativado. Fale com o gestor da clínica.";
    public const string FraseDeProvisoriaVencida = "A senha provisória venceu. Peça uma nova ao gestor da clínica.";
    public const string FraseDeEntradaVencida = "A entrada demorou demais. Comece de novo pelo e-mail e senha.";
    public const string Emissor = "CDML";

    public static string FraseDeBloqueio(DateTimeOffset ate) =>
        $"Acesso bloqueado por excesso de tentativas até {ate.ToString("HH:mm", CultureInfo.InvariantCulture)}. Espere ou peça ao gestor para desbloquear.";

    public async Task<ResultadoDaEntrada> ConferirSenhaAsync(string emailDigitado, string senha, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var emailNormalizado = Usuario.NormalizarEmail(emailDigitado);
        var usuario = emailNormalizado.Length == 0 ? null : await repositorio.UsuarioPorEmailAsync(emailNormalizado, ct);

        if (usuario is null)
        {
            hash.ConferirEmVao(senha ?? string.Empty);
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.SenhaRecusada, null, emailNormalizado, null, "E-mail sem cadastro.", origem));
            await repositorio.SalvarAsync(ct);
            return ResultadoDaEntrada.Recusa(FraseDeRecusa);
        }

        if (usuario.EstaBloqueado(agora))
        {
            hash.ConferirEmVao(senha ?? string.Empty);
            Registrar(usuario, TipoDeEventoDeAcesso.EntradaDeContaBloqueada, "Tentativa durante o bloqueio.", origem);
            await repositorio.SalvarAsync(ct);
            return ResultadoDaEntrada.Recusa(FraseDeRecusa);
        }

        var conferencia = hash.Conferir(senha ?? string.Empty, usuario.HashDaSenha);
        if (conferencia == ConferenciaDeSenha.Errada)
        {
            return await FalhouAsync(usuario, TipoDeEventoDeAcesso.SenhaRecusada, "Senha errada.", FraseDeRecusa, origem, ct, revelarBloqueio: false);
        }

        if (conferencia == ConferenciaDeSenha.CertaPrecisaRecalcular)
        {
            usuario.AtualizarHashMantendoSenha(hash.Calcular(senha!));
        }

        if (!usuario.Ativo)
        {
            Registrar(usuario, TipoDeEventoDeAcesso.EntradaDeContaInativa, "Senha certa, acesso desativado.", origem);
            await repositorio.SalvarAsync(ct);
            return ResultadoDaEntrada.Recusa(FraseDeContaInativa);
        }

        if (usuario.SenhaProvisoriaVenceEm is { } vence && vence <= agora)
        {
            Registrar(usuario, TipoDeEventoDeAcesso.SenhaRecusada, "Senha provisória vencida.", origem);
            await repositorio.SalvarAsync(ct);
            return ResultadoDaEntrada.Recusa(FraseDeProvisoriaVencida);
        }

        if (!_politica.SegundoFator && !usuario.SenhaEhProvisoria)
        {
            return await EntrarSemSegundoFatorAsync(usuario, "Senha (a clínica desligou o código do aplicativo).", origem, ct);
        }

        await repositorio.SalvarAsync(ct);
        return new ResultadoDaEntrada(ProximaEtapa(usuario), usuario.Id);
    }

    /// <summary>Troca a senha provisória (a pessoa já provou a provisória no passo anterior).</summary>
    public async Task<ResultadoDaEntrada> TrocarSenhaProvisoriaAsync(Guid usuarioId, string nova, string confirmacao, string? origem, CancellationToken ct = default)
    {
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || !usuario.SenhaEhProvisoria)
        {
            return ResultadoDaEntrada.Recusa(FraseDeEntradaVencida);
        }

        var problema = ConferirNovaSenha(usuario, nova, confirmacao);
        if (problema is not null)
        {
            return new ResultadoDaEntrada(EtapaDaEntrada.TrocarSenha, usuario.Id, problema);
        }

        usuario.TrocarSenha(hash.Calcular(nova));
        Registrar(usuario, TipoDeEventoDeAcesso.SenhaTrocada, "Senha provisória trocada na entrada.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        if (!_politica.SegundoFator)
        {
            return await EntrarSemSegundoFatorAsync(usuario, "Senha nova (a clínica desligou o código do aplicativo).", origem, ct);
        }

        return new ResultadoDaEntrada(ProximaEtapa(usuario), usuario.Id);
    }

    /// <summary>Um segredo novo para o aplicativo. Nada é gravado até a pessoa provar com um código.</summary>
    public async Task<NovoSegundoFator?> NovoSegundoFatorAsync(Guid usuarioId, CancellationToken ct = default)
    {
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || usuario.SenhaEhProvisoria || usuario.SegundoFatorCadastrado)
        {
            return null;
        }

        var segredo = Totp.NovoSegredo();
        return new NovoSegundoFator(Base32.Codificar(segredo), Totp.EnderecoParaAplicativo(Emissor, usuario.Email, segredo));
    }

    /// <summary>O endereço para o aplicativo a partir de um segredo já sorteado (a tela redesenha o QR sem sortear outro).</summary>
    public async Task<NovoSegundoFator?> SegundoFatorPendenteAsync(Guid usuarioId, string segredoBase32, CancellationToken ct = default)
    {
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null)
        {
            return null;
        }

        try
        {
            return new NovoSegundoFator(segredoBase32, Totp.EnderecoParaAplicativo(Emissor, usuario.Email, Base32.Decodificar(segredoBase32)));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Antes de gastar uma tentativa: o código tem 6 números? Nulo se tem; senão, a frase.</summary>
    public static string? ConferirFormatoDoCodigo(string? digitado)
    {
        var quantos = Totp.SoAlgarismos(digitado).Length;
        return quantos switch
        {
            0 => "Digite o código de 6 números que aparece no aplicativo.",
            < Totp.Algarismos => $"Falta{(Totp.Algarismos - quantos == 1 ? "" : "m")} {Totp.Algarismos - quantos} número{(Totp.Algarismos - quantos == 1 ? "" : "s")}. O código muda a cada 30 segundos: use o que aparece agora.",
            > Totp.Algarismos => "O código tem só 6 números. Confira e digite de novo.",
            _ => null,
        };
    }

    /// <summary>
    /// Confere o primeiro código do aplicativo recém-cadastrado. Certo: grava o segredo cifrado,
    /// troca os códigos de recuperação por dez novos (mostrados uma vez) e conclui a entrada.
    /// </summary>
    public async Task<SegundoFatorCadastrado> ConfirmarSegundoFatorAsync(Guid usuarioId, string segredoBase32, string codigo, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || usuario.SenhaEhProvisoria || usuario.SegundoFatorCadastrado)
        {
            return new SegundoFatorCadastrado(ResultadoDaEntrada.Recusa(FraseDeEntradaVencida), []);
        }

        if (usuario.EstaBloqueado(agora))
        {
            return new SegundoFatorCadastrado(ResultadoDaEntrada.Recusa(FraseDeBloqueio(usuario.BloqueadoAte!.Value.ToOffset(relogio.Agora.Offset))), []);
        }

        byte[] segredo;
        try
        {
            segredo = Base32.Decodificar(segredoBase32);
        }
        catch (FormatException)
        {
            return new SegundoFatorCadastrado(ResultadoDaEntrada.Recusa(FraseDeEntradaVencida), []);
        }

        var passo = Totp.Conferir(segredo, codigo, agora, 0);
        if (passo is null)
        {
            var falha = await FalhouAsync(usuario, TipoDeEventoDeAcesso.CodigoRecusado, "Código errado no cadastro do aplicativo.", FraseDeCodigoErrado, origem, ct);
            return new SegundoFatorCadastrado(falha.Etapa == EtapaDaEntrada.Recusada && usuario.EstaBloqueado(agora)
                ? falha
                : falha with { Etapa = EtapaDaEntrada.CadastrarSegundoFator, UsuarioId = usuario.Id }, []);
        }

        usuario.CadastrarSegundoFator(protecao.Cifrar(segredo), passo.Value);
        foreach (var antigo in await repositorio.CodigosDeRecuperacaoAsync(usuario.Id, ct))
        {
            antigo.Invalidar(agora);
        }

        var codigos = Enumerable.Range(0, 10).Select(_ => Segredos.CodigoDeRecuperacao()).ToList();
        foreach (var c in codigos)
        {
            repositorio.Acrescentar(new CodigoDeRecuperacao(usuario.Id, Segredos.Resumo(c), agora, null, emitidoPeloGestor: false));
        }

        usuario.RegistrarEntrada(agora);
        Registrar(usuario, TipoDeEventoDeAcesso.SegundoFatorCadastrado, "Aplicativo autenticador cadastrado; 10 códigos de recuperação novos.", origem);
        Registrar(usuario, TipoDeEventoDeAcesso.Entrou, "Entrada concluída no cadastro do segundo fator.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return new SegundoFatorCadastrado(Concluida(usuario), codigos);
    }

    public async Task<ResultadoDaEntrada> ConferirCodigoAsync(Guid usuarioId, string codigo, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || !usuario.SegundoFatorCadastrado || usuario.SenhaEhProvisoria)
        {
            return ResultadoDaEntrada.Recusa(FraseDeEntradaVencida);
        }

        if (usuario.EstaBloqueado(agora))
        {
            return ResultadoDaEntrada.Recusa(FraseDeBloqueio(usuario.BloqueadoAte!.Value.ToOffset(relogio.Agora.Offset)));
        }

        var segredo = protecao.Decifrar(usuario.SegredoDoSegundoFator!);
        var passo = Totp.Conferir(segredo, codigo, agora, usuario.UltimoPassoAceito);
        if (passo is null)
        {
            var falha = await FalhouAsync(usuario, TipoDeEventoDeAcesso.CodigoRecusado, "Código do aplicativo errado.", FraseDeCodigoErrado, origem, ct);
            return usuario.EstaBloqueado(agora) ? falha : falha with { Etapa = EtapaDaEntrada.PedirCodigo, UsuarioId = usuario.Id };
        }

        usuario.AceitarPasso(passo.Value);
        usuario.RegistrarEntrada(agora);
        Registrar(usuario, TipoDeEventoDeAcesso.Entrou, "Senha e código do aplicativo.", origem);
        await repositorio.SalvarAsync(ct);
        return Concluida(usuario);
    }

    /// <summary>
    /// "Perdi o acesso ao aplicativo": um código de recuperação vale UMA entrada e obriga a
    /// cadastrar o aplicativo de novo (o antigo deixa de valer). Não abre sessão sozinho.
    /// </summary>
    public async Task<ResultadoDaEntrada> UsarCodigoDeRecuperacaoAsync(Guid usuarioId, string codigo, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || usuario.SenhaEhProvisoria)
        {
            return ResultadoDaEntrada.Recusa(FraseDeEntradaVencida);
        }

        if (usuario.EstaBloqueado(agora))
        {
            return ResultadoDaEntrada.Recusa(FraseDeBloqueio(usuario.BloqueadoAte!.Value.ToOffset(relogio.Agora.Offset)));
        }

        var resumo = Segredos.Resumo(codigo);
        var achado = (await repositorio.CodigosDeRecuperacaoAsync(usuario.Id, ct))
            .FirstOrDefault(c => c.Vale(agora) && string.Equals(c.Hash, resumo, StringComparison.Ordinal));
        if (achado is null)
        {
            var falha = await FalhouAsync(usuario, TipoDeEventoDeAcesso.CodigoRecusado, "Código de recuperação errado ou já usado.", FraseDeCodigoDeRecuperacaoErrado, origem, ct);
            return usuario.EstaBloqueado(agora) ? falha : falha with { Etapa = EtapaDaEntrada.PedirCodigo, UsuarioId = usuario.Id };
        }

        achado.Usar(agora);
        usuario.ZerarSegundoFator();
        Registrar(usuario, TipoDeEventoDeAcesso.EntrouComCodigoDeRecuperacao,
            achado.EmitidoPeloGestor ? "Código emitido pelo gestor; aplicativo zerado para novo cadastro." : "Código de recuperação usado; aplicativo zerado para novo cadastro.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return new ResultadoDaEntrada(EtapaDaEntrada.CadastrarSegundoFator, usuario.Id);
    }

    /// <summary>
    /// "Confiar neste computador": a tela já conferiu que o cookie é legítimo e não venceu; aqui se
    /// confere que ele ainda vale para a conta (o carimbo muda com senha, aplicativo e "sair de todas").
    /// </summary>
    public async Task<ResultadoDaEntrada> EntrarEmComputadorConfiavelAsync(Guid usuarioId, Guid carimboDoComputador, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var usuario = await UsuarioEmEntradaAsync(usuarioId, ct);
        if (usuario is null || !usuario.SegundoFatorCadastrado || usuario.SenhaEhProvisoria || usuario.EstaBloqueado(agora) ||
            usuario.CarimboDeSeguranca != carimboDoComputador)
        {
            return new ResultadoDaEntrada(EtapaDaEntrada.PedirCodigo, usuarioId);
        }

        usuario.RegistrarEntrada(agora);
        Registrar(usuario, TipoDeEventoDeAcesso.EntrouEmComputadorConfiavel, "Senha; segundo fator dispensado por computador confiável.", origem);
        await repositorio.SalvarAsync(ct);
        return Concluida(usuario);
    }

    /// <summary>
    /// Sair encerra a sessão NO SERVIDOR (pentest 20/11): sem trocar o carimbo, um cookie copiado antes da saída continuava valendo
    /// até a ociosidade ou as 10 horas. Efeito: as outras sessões da pessoa também caem. Devolve o carimbo de antes e o novo, para
    /// a web manter a confiança DESTE computador (o cookie de confiança é regravado com o carimbo novo); null sem usuário.
    /// </summary>
    public async Task<(Guid Antes, Guid Depois)?> SairAsync(Guid usuarioId, string? origem, CancellationToken ct = default)
    {
        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        if (usuario is null)
        {
            return null;
        }

        var antes = usuario.CarimboDeSeguranca;
        usuario.RenovarCarimbo();
        Registrar(usuario, TipoDeEventoDeAcesso.Saiu, "Saiu.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return (antes, usuario.CarimboDeSeguranca);
    }

    /// <summary>Derruba toda sessão desta pessoa, em todo aparelho, inclusive os computadores confiáveis.</summary>
    public async Task SairDeTodasAsync(Guid usuarioId, string? origem, CancellationToken ct = default)
    {
        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        if (usuario is null)
        {
            return;
        }

        usuario.RenovarCarimbo();
        Registrar(usuario, TipoDeEventoDeAcesso.SaiuDeTodasAsSessoes, "Saiu de todas as sessões.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
    }

    /// <summary>
    /// "Esqueci a senha". A resposta é a mesma exista ou não o e-mail. O endereço enviado vale
    /// 30 minutos e uma vez; um pedido novo dentro de 2 minutos não manda outra mensagem.
    /// </summary>
    public async Task<DesfechoDoPedidoDeRedefinicao> PedirRedefinicaoAsync(string emailDigitado, Func<string, string> enderecoDoToken, string? origem, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(enderecoDoToken);
        if (!email.Configurado)
        {
            return DesfechoDoPedidoDeRedefinicao.EmailNaoConfigurado;
        }

        var agora = Agora;
        var emailNormalizado = Usuario.NormalizarEmail(emailDigitado);
        var usuario = emailNormalizado.Length == 0 ? null : await repositorio.UsuarioPorEmailAsync(emailNormalizado, ct);
        if (usuario is null || !usuario.Ativo)
        {
            repositorio.Registrar(new EventoDeAcesso(agora, TipoDeEventoDeAcesso.RedefinicaoPedida, usuario?.Id, emailNormalizado, null,
                usuario is null ? "E-mail sem cadastro; nada enviado." : "Acesso desativado; nada enviado.", origem));
            await repositorio.SalvarAsync(ct);
            return DesfechoDoPedidoDeRedefinicao.Aceito;
        }

        var ultimo = await repositorio.UltimoPedidoDeRedefinicaoAsync(usuario.Id, ct);
        if (ultimo is not null && ultimo.CriadoEm > agora.AddMinutes(-2))
        {
            return DesfechoDoPedidoDeRedefinicao.Aceito;
        }

        var token = Segredos.Token();
        var pedido = new PedidoDeRedefinicao(usuario.Id, Segredos.ResumoExato(token), agora);
        var endereco = enderecoDoToken(token);
        var resposta = await email.EnviarAsync(MensagemDeRedefinicao(usuario.Nome, usuario.Email, endereco, "redefinicao-" + pedido.Id.ToString("N")), ct);

        if (resposta.Desfecho != DesfechoExterno.Sucesso)
        {
            // Não grava o pedido: um endereço que não chegou não pode ficar valendo.
            Registrar(usuario, TipoDeEventoDeAcesso.RedefinicaoPedida, $"Envio do e-mail não confirmado ({resposta.Desfecho}).", origem);
            await repositorio.SalvarAsync(ct);
            return resposta.Desfecho == DesfechoExterno.NaoConfigurado ? DesfechoDoPedidoDeRedefinicao.EmailNaoConfigurado : DesfechoDoPedidoDeRedefinicao.FalhaNoEnvio;
        }

        repositorio.Acrescentar(pedido);
        Registrar(usuario, TipoDeEventoDeAcesso.RedefinicaoPedida, "Endereço de redefinição enviado por e-mail.", origem);
        await repositorio.SalvarAsync(ct);
        return DesfechoDoPedidoDeRedefinicao.Aceito;
    }

    public async Task<bool> TokenDeRedefinicaoValeAsync(string token, CancellationToken ct = default) =>
        (await repositorio.PedidoDeRedefinicaoAsync(Segredos.ResumoExato(token), ct))?.Vale(Agora) == true;

    /// <summary>Cria a senha nova pelo endereço do e-mail. O segundo fator continua valendo na próxima entrada.</summary>
    public async Task<ResultadoDeAcesso> RedefinirSenhaAsync(string token, string nova, string confirmacao, string? origem, CancellationToken ct = default)
    {
        var agora = Agora;
        var pedido = await repositorio.PedidoDeRedefinicaoAsync(Segredos.ResumoExato(token), ct);
        var usuario = pedido is null ? null : await repositorio.UsuarioAsync(pedido.UsuarioId, ct);
        if (pedido is null || !pedido.Vale(agora) || usuario is null || !usuario.Ativo)
        {
            return ResultadoDeAcesso.Recusa("Este endereço venceu ou já foi usado. Peça outro em \"Esqueci a senha\".");
        }

        var problema = ConferirNovaSenha(usuario, nova, confirmacao);
        if (problema is not null)
        {
            return ResultadoDeAcesso.Recusa(problema);
        }

        pedido.Usar(agora);
        // Segurança (auditoria de 19/11): os outros endereços pedidos antes deixam de valer junto com este.
        foreach (var outro in await repositorio.PedidosDeRedefinicaoAbertosAsync(usuario.Id, ct))
        {
            outro.Usar(agora);
        }

        usuario.TrocarSenha(hash.Calcular(nova));
        usuario.Desbloquear();
        Registrar(usuario, TipoDeEventoDeAcesso.SenhaRedefinida, "Senha nova pelo endereço enviado por e-mail.", origem);
        await repositorio.SalvarAsync(ct);
        aviso.Mudou(usuario.Id);
        return ResultadoDeAcesso.Feito();
    }

    /// <summary>A pessoa está em meio a uma entrada (passo da senha já feito): a conta tem de existir e estar ativa.</summary>
    private async Task<Usuario?> UsuarioEmEntradaAsync(Guid usuarioId, CancellationToken ct)
    {
        var usuario = await repositorio.UsuarioAsync(usuarioId, ct);
        return usuario is { Ativo: true } ? usuario : null;
    }

    private string? ConferirNovaSenha(Usuario usuario, string nova, string confirmacao)
    {
        if (!string.Equals(nova, confirmacao, StringComparison.Ordinal))
        {
            return "As duas senhas não são iguais. Digite a mesma senha nos dois campos.";
        }

        var problema = PoliticaDeSenha.Conferir(nova, usuario.Email);
        if (problema is not null)
        {
            return problema;
        }

        return hash.Conferir(nova, usuario.HashDaSenha) != ConferenciaDeSenha.Errada
            ? "A senha nova precisa ser diferente da atual."
            : null;
    }

    private static EtapaDaEntrada ProximaEtapa(Usuario usuario) =>
        usuario.SenhaEhProvisoria ? EtapaDaEntrada.TrocarSenha
        : !usuario.SegundoFatorCadastrado ? EtapaDaEntrada.CadastrarSegundoFator
        : EtapaDaEntrada.PedirCodigo;

    private static ResultadoDaEntrada Concluida(Usuario usuario) =>
        new(EtapaDaEntrada.Concluida, usuario.Id, Quem: new QuemEntrou(usuario.Id, usuario.Nome, usuario.Email, usuario.CarimboDeSeguranca));

    private async Task<ResultadoDaEntrada> EntrarSemSegundoFatorAsync(Usuario usuario, string detalhe, string? origem, CancellationToken ct)
    {
        usuario.RegistrarEntrada(Agora);
        Registrar(usuario, TipoDeEventoDeAcesso.Entrou, detalhe, origem);
        await repositorio.SalvarAsync(ct);
        return Concluida(usuario);
    }

    /// <param name="revelarBloqueio">Falso no passo da senha: quem ainda não provou a senha recebe a frase única (FraseDeRecusa).</param>
    private async Task<ResultadoDaEntrada> FalhouAsync(Usuario usuario, TipoDeEventoDeAcesso tipo, string detalhe, string frase, string? origem, CancellationToken ct,
        bool revelarBloqueio = true)
    {
        var agora = Agora;
        // Pentest 20/11: conta no banco, de forma atômica; tentativas em paralelo não escapam do bloqueio.
        var bloqueou = _politica.LimiteDeTentativas && await repositorio.RegistrarFalhaAsync(usuario, agora, ct);
        Registrar(usuario, tipo, detalhe, origem);
        if (bloqueou)
        {
            Registrar(usuario, TipoDeEventoDeAcesso.ContaBloqueada, $"{Usuario.TentativasAntesDoBloqueio} tentativas erradas seguidas; bloqueio de {Usuario.DuracaoDoBloqueio.TotalMinutes:0} minutos.", origem);
        }

        await repositorio.SalvarAsync(ct);
        return ResultadoDaEntrada.Recusa(bloqueou && revelarBloqueio ? FraseDeBloqueio(usuario.BloqueadoAte!.Value.ToOffset(relogio.Agora.Offset)) : frase);
    }

    private void Registrar(Usuario usuario, TipoDeEventoDeAcesso tipo, string detalhe, string? origem) =>
        repositorio.Registrar(new EventoDeAcesso(Agora, tipo, usuario.Id, usuario.Email, usuario.Id, detalhe, origem));

    /// <summary>
    /// O e-mail para criar senha nova, na moldura única: o botão (vale uma vez, por 30 minutos), o que fazer se não foi a pessoa e
    /// o aviso de segurança. O logo vem do mesmo domínio do endereço do botão (o próprio sistema).
    /// </summary>
    public static MensagemDeEmail MensagemDeRedefinicao(string nome, string para, string endereco, string chave)
    {
        var raiz = Uri.TryCreate(endereco, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : null;
        var primeiroNome = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? nome;
        var corpo = MolduraDoEmail.Montar(
            new EmailNaMoldura(
                "Crie uma senha nova",
                [$"Olá, {primeiroNome}. Recebemos o pedido para trocar a sua senha do sistema da clínica."],
                Botao: new BotaoDoEmail("Criar senha nova", endereco),
                Notas: ["O botão vale uma vez, por 30 minutos. Não foi você? Ignore: a senha atual continua valendo."],
                Tipo: TipoDeEmail.Senha,
                PreCabecalho: "O endereço vale por 30 minutos e uma vez só.",
                AvisoDeSeguranca: true),
            new RodapeDoEmail(null, null, null, raiz));
        return new MensagemDeEmail(para, "Redefinir a senha do CDML", corpo.Html, corpo.Texto, chave);
    }
}
