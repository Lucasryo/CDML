using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>
/// O que a equipe faz na régua: registrar promessa e pausa, registrar pedido para não receber
/// mensagens, marcar tarefas de WhatsApp, resolver avisos, reenviar e-mails e mandar uma mensagem
/// fora da régua. Toda ação grava com trilha no mesmo salvamento; quem assina é quem fez login.
/// </summary>
public sealed class AcoesDaEquipe(
    IRepositorioDaCobranca repositorio,
    ILeituraDeTitulosParaCobranca titulos,
    IDadosDaClinicaParaCobranca dadosDaClinica,
    MontadorDeEnvios montador,
    ExecutorDaRegua executor,
    IEnvioDeEmail email,
    ICalendarioDeDiasUteis calendario,
    IUsuarioAtual usuario,
    IRelogio relogio,
    IModoDoEmail? modoDoEmail = null)
{
    private const string SoEmArquivoNaoReenvia = "O e-mail está em modo arquivo (homologação): reenviar só gravaria outro arquivo, nada sairia ao paciente. Reenvie quando o e-mail for ligado de verdade.";

    private bool SoEmArquivo => modoDoEmail is { EntregaDeVerdade: false };

    public Task<ResultadoDaCobranca> RegistrarPromessaAsync(Guid devedorId, DateOnly ate, string? observacao, CancellationToken ct = default) =>
        RegistrarPausaAsync(devedorId, MotivoDaPausa.PromessaDePagamento, ate, observacao, ct);

    public Task<ResultadoDaCobranca> RegistrarPausaAPedidoAsync(Guid devedorId, DateOnly ate, string? observacao, CancellationToken ct = default) =>
        RegistrarPausaAsync(devedorId, MotivoDaPausa.PedidoDoPaciente, ate, observacao, ct);

    /// <summary>O paciente contestou a cobrança: a régua para até a data, para alguém analisar (CDC art. 42, parágrafo único).</summary>
    public Task<ResultadoDaCobranca> RegistrarContestacaoAsync(Guid devedorId, DateOnly analisarAte, string? observacao, CancellationToken ct = default) =>
        RegistrarPausaAsync(devedorId, MotivoDaPausa.Contestacao, analisarAte, observacao, ct);

    public async Task<ResultadoDaCobranca> EncerrarPausaAsync(Guid pausaId, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.RegistrarPromessa))
        {
            return ResultadoDaCobranca.SemPermissao("encerrar pausas da régua");
        }

        var pausa = await repositorio.ObterPausaAsync(pausaId, ct);
        if (pausa is null)
        {
            return ResultadoDaCobranca.Falha("Pausa não encontrada. Recarregue a página.");
        }

        try
        {
            pausa.Encerrar(relogio.Agora, usuario.Nome);
        }
        catch (RegraDaCobrancaException ex)
        {
            return ResultadoDaCobranca.Falha(ex.Message);
        }

        Trilha.Registrar(repositorio, relogio, usuario, "Pausa encerrada", pausa.Id, $"{RotulosDaCobranca.Motivo(pausa.Motivo)} até {ValoresDaMensagem.Data(pausa.Ate)} encerrada antes da data.");
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso("Pausa encerrada. A régua volta a correr para este devedor.", pausa.Id);
    }

    /// <summary>Opt-out: a régua para de falar com o devedor; cada etapa vira tarefa para a equipe.</summary>
    public async Task<ResultadoDaCobranca> RegistrarRecusaDeContatoAsync(Guid devedorId, string? observacao, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.RegistrarPromessa))
        {
            return ResultadoDaCobranca.SemPermissao("registrar o pedido do paciente");
        }

        if (await repositorio.RecusaAtivaAsync(devedorId, ct) is not null)
        {
            return ResultadoDaCobranca.Falha("Este pedido já está registrado.");
        }

        var recusa = new RecusaDeContato(Guid.NewGuid(), devedorId, observacao, relogio.Agora, usuario.Id, usuario.Nome);
        repositorio.Adicionar(recusa);
        var cancelados = await CancelarMensagensEmAbertoAsync(devedorId, "O paciente pediu para não receber mensagens.", ct);
        Trilha.Registrar(repositorio, relogio, usuario, "Pedido para não receber mensagens", devedorId,
            $"Registrado. {cancelados} mensagem(ns) ainda não enviada(s) cancelada(s). {recusa.Observacao}".Trim());
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso("Pronto. A régua não manda mais mensagens a esta pessoa; as etapas viram tarefas da equipe.", recusa.Id);
    }

    public async Task<ResultadoDaCobranca> RetirarRecusaDeContatoAsync(Guid devedorId, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.RegistrarPromessa))
        {
            return ResultadoDaCobranca.SemPermissao("alterar o pedido do paciente");
        }

        var recusa = await repositorio.RecusaAtivaAsync(devedorId, ct);
        if (recusa is null)
        {
            return ResultadoDaCobranca.Falha("Não há pedido para não receber mensagens registrado para esta pessoa.");
        }

        recusa.Retirar(relogio.Agora, usuario.Nome);
        Trilha.Registrar(repositorio, relogio, usuario, "Pedido para não receber mensagens retirado", devedorId, "A régua volta a falar com esta pessoa, nos canais autorizados.");
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso("A régua volta a falar com esta pessoa, nos canais autorizados.", recusa.Id);
    }

    public Task<ResultadoDaCobranca> MarcarWhatsAppEnviadoAsync(Guid envioId, string? observacao, CancellationToken ct = default) =>
        ConcluirAsync(envioId, "Tarefa de WhatsApp enviada", (e, agora) => e.MarcarFeitoPelaEquipe(agora, usuario.Nome, observacao), "Marcado como enviado.", ct);

    public Task<ResultadoDaCobranca> MarcarWhatsAppNaoConseguiuAsync(Guid envioId, string motivo, CancellationToken ct = default) =>
        ConcluirAsync(envioId, "Tarefa de WhatsApp não enviada", (e, agora) => e.MarcarEquipeNaoConseguiu(agora, usuario.Nome, motivo), "Registrado. Confira o telefone no cadastro.", ct);

    public Task<ResultadoDaCobranca> ResolverAvisoAsync(Guid envioId, string? observacao, CancellationToken ct = default) =>
        ConcluirAsync(envioId, "Aviso resolvido", (e, agora) => e.ResolverAviso(agora, usuario.Nome, observacao), "Aviso resolvido.", ct);

    /// <summary>
    /// Reenvia um e-mail recusado, sem confirmação ou não configurado, por decisão de quem clicou.
    /// Confere se as parcelas continuam em aberto e usa o e-mail atual do cadastro.
    /// </summary>
    public async Task<ResultadoDaCobranca> ReenviarEmailAsync(Guid envioId, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.EnviarManual))
        {
            return ResultadoDaCobranca.SemPermissao("reenviar mensagens");
        }

        var envio = await repositorio.ObterEnvioAsync(envioId, ct);
        if (envio is null)
        {
            return ResultadoDaCobranca.Falha("Envio não encontrado. Recarregue a página.");
        }

        if (envio.Situacao is (SituacaoDoEnvio.NaoConfigurado or SituacaoDoEnvio.GravadoEmArquivo) && !email.Configurado)
        {
            return ResultadoDaCobranca.Falha("O e-mail ainda não está configurado nesta instalação. Peça ao responsável técnico para ligá-lo.");
        }

        if (envio.Situacao == SituacaoDoEnvio.GravadoEmArquivo && SoEmArquivo)
        {
            return ResultadoDaCobranca.Falha(SoEmArquivoNaoReenvia);
        }

        var resultado = await PrepararReenvioAsync(envio, ct);
        if (!resultado.Ok)
        {
            return resultado;
        }

        Trilha.Registrar(repositorio, relogio, usuario, "E-mail reenviado", envio.Id, $"Reenvio para {envio.NomeDoDevedor}.");
        await repositorio.SalvarAsync(ct);
        return await EntregarSePossivelAsync(envio, ct);
    }

    /// <summary>Depois de ligar o e-mail: devolve à fila os e-mails que ficaram como "não configurado".</summary>
    public async Task<ResultadoDaCobranca> ReenviarNaoConfiguradosAsync(CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.EnviarManual))
        {
            return ResultadoDaCobranca.SemPermissao("reenviar mensagens");
        }

        if (!email.Configurado)
        {
            return ResultadoDaCobranca.Falha("O e-mail ainda não está configurado nesta instalação. Peça ao responsável técnico para ligá-lo.");
        }

        if (SoEmArquivo)
        {
            return ResultadoDaCobranca.Falha(SoEmArquivoNaoReenvia);
        }

        var pendentes = (await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.NaoConfigurado, CanalDeCobranca.Email, 1000, ct))
            .Concat(await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.GravadoEmArquivo, CanalDeCobranca.Email, 1000, ct)).ToList();
        var devolvidos = 0;
        foreach (var envio in pendentes)
        {
            if ((await PrepararReenvioAsync(envio, ct)).Ok)
            {
                devolvidos++;
            }
        }

        Trilha.Registrar(repositorio, relogio, usuario, "E-mails não configurados devolvidos à fila", null,
            $"{devolvidos} de {pendentes.Count} voltaram à fila; os demais não estão mais em aberto.");
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso($"{devolvidos} e-mail(s) voltaram à fila e saem no próximo horário de envio.");
    }

    /// <summary>
    /// Manda agora, fora da régua, a mensagem de uma etapa para um devedor, com todas as parcelas
    /// dele vencidas ou vencendo hoje. Respeita pedido para parar, autorização, pausa e o limite de
    /// uma mensagem por dia.
    /// </summary>
    public async Task<ResultadoDaCobranca> EnviarAgoraAsync(Guid devedorId, Guid etapaIdDoModelo, CancellationToken ct = default)
    {
        if (!usuario.Pode(PermissoesDaCobranca.EnviarManual))
        {
            return ResultadoDaCobranca.SemPermissao("enviar mensagens de cobrança");
        }

        var hoje = relogio.Hoje;
        var regua = await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct);
        var etapa = regua.Etapas.FirstOrDefault(e => e.Id == etapaIdDoModelo);
        if (etapa is null)
        {
            return ResultadoDaCobranca.Falha("Escolha uma das mensagens da régua.");
        }

        var parcelas = (await titulos.ParcelasEmAbertoAsync(hoje, ct))
            .Where(p => p.DevedorId == devedorId && p.Situacao == SituacaoDaParcela.EmAberto && p.SaldoEmAberto > 0)
            .ToList();
        if (parcelas.Count == 0)
        {
            return ResultadoDaCobranca.Falha("Esta pessoa não tem parcela vencida ou vencendo hoje.");
        }

        if (parcelas[0].Origem == OrigemDoTitulo.Convenio)
        {
            return ResultadoDaCobranca.Falha("Convênio não recebe mensagem da régua: o faturamento cobra pelo canal da operadora.");
        }

        var pausa = (await repositorio.PausasDoDevedorAsync(devedorId, ct)).FirstOrDefault(p => p.AtivaEm(hoje));
        if (pausa is not null)
        {
            return ResultadoDaCobranca.Falha($"A cobrança desta pessoa está pausada até {ValoresDaMensagem.Data(pausa.Ate)} ({RotulosDaCobranca.Motivo(pausa.Motivo).ToLowerInvariant()}). Encerre a pausa antes, se for o caso.");
        }

        var recusou = await repositorio.RecusaAtivaAsync(devedorId, ct) is not null;
        var (canal, destino, motivo) = PlanejadorDaRegua.EscolherCanal(etapa.Canal, parcelas[0], recusou);
        if (canal == CanalDeCobranca.AvisoInterno && etapa.Canal != CanalDeCobranca.AvisoInterno)
        {
            return ResultadoDaCobranca.Falha(motivo ?? "Não há canal autorizado para falar com esta pessoa.");
        }

        var limite = canal == CanalDeCobranca.AvisoInterno
            ? null
            : PlanejadorDaRegua.MotivoDoLimite(devedorId, hoje, await repositorio.MensagensAoPacienteAsync(hoje.AddDays(-6), hoje, ct), regua.MaximoPorSemana);
        if (limite is not null)
        {
            return ResultadoDaCobranca.Falha(limite + " Para não incomodar, a régua segura a próxima mensagem.");
        }

        var planejado = new EnvioPlanejado(devedorId, parcelas[0].NomeDoDevedor, OrigemDoTitulo.Particular, canal, etapa, destino, motivo, null,
            parcelas.Select(p => new ItemPlanejado(p, null, PlanejadorDaRegua.DiasEmAtraso(p, hoje, calendario.EhDiaUtil))).OrderBy(i => i.Parcela.Vencimento).ToList());
        var envio = montador.Montar(planejado, await dadosDaClinica.ObterAsync(ct), hoje, relogio.Agora, usuario.Nome);
        repositorio.Adicionar(envio);
        Trilha.Registrar(repositorio, relogio, usuario, "Envio manual", envio.Id,
            $"{RotulosDaCobranca.Canal(canal)} para {envio.NomeDoDevedor}, {ValoresDaMensagem.Dinheiro(envio.Valor)}, modelo \"{etapa.Nome}\".");
        await repositorio.SalvarAsync(ct);

        return canal switch
        {
            CanalDeCobranca.Email => await EntregarSePossivelAsync(envio, ct),
            CanalDeCobranca.TarefaWhatsApp => ResultadoDaCobranca.Sucesso("Mensagem pronta na lista de WhatsApp da equipe.", envio.Id),
            _ => ResultadoDaCobranca.Sucesso("Aviso criado no painel da equipe.", envio.Id)
        };
    }

    private async Task<ResultadoDaCobranca> RegistrarPausaAsync(Guid devedorId, MotivoDaPausa motivo, DateOnly ate, string? observacao, CancellationToken ct)
    {
        if (!usuario.Pode(PermissoesDaCobranca.RegistrarPromessa))
        {
            return ResultadoDaCobranca.SemPermissao("registrar promessa ou pausa");
        }

        PausaDaCobranca pausa;
        try
        {
            pausa = new PausaDaCobranca(Guid.NewGuid(), devedorId, motivo, ate, observacao, relogio.Hoje, relogio.Agora, usuario.Id, usuario.Nome);
        }
        catch (RegraDaCobrancaException ex)
        {
            return ResultadoDaCobranca.Falha(ex.Message);
        }

        repositorio.Adicionar(pausa);
        var cancelados = await CancelarMensagensEmAbertoAsync(devedorId, $"{RotulosDaCobranca.Motivo(motivo)} até {ValoresDaMensagem.Data(ate)}.", ct);
        Trilha.Registrar(repositorio, relogio, usuario, RotulosDaCobranca.Motivo(motivo), devedorId,
            $"Régua pausada até {ValoresDaMensagem.Data(ate)}. {cancelados} mensagem(ns) ainda não enviada(s) cancelada(s). {pausa.Observacao}".Trim());
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso($"Régua pausada para esta pessoa até {ValoresDaMensagem.Data(ate)}. Se não houver pagamento, ela volta sozinha no dia seguinte.", pausa.Id);
    }

    /// <summary>Cancela o que ainda não falou com o paciente (fila de e-mail e tarefas de WhatsApp). Não salva.</summary>
    private async Task<int> CancelarMensagensEmAbertoAsync(Guid devedorId, string motivo, CancellationToken ct)
    {
        var cancelados = 0;
        foreach (var envio in (await repositorio.EnviosDoDevedorAsync(devedorId, ct))
            .Where(e => e.Situacao is SituacaoDoEnvio.Pendente or SituacaoDoEnvio.AguardandoEquipe or SituacaoDoEnvio.NaoConfigurado))
        {
            if (envio.Cancelar(relogio.Agora, motivo))
            {
                cancelados++;
            }
        }

        return cancelados;
    }

    private async Task<ResultadoDaCobranca> PrepararReenvioAsync(EnvioDeCobranca envio, CancellationToken ct)
    {
        var parcelas = envio.Itens.Select(i => i.ParcelaId).ToList();
        var situacoes = await titulos.SituacaoDasParcelasAsync(parcelas, ct);
        if (situacoes.Any(s => s.Situacao != SituacaoDaParcela.EmAberto || s.SaldoEmAberto <= 0))
        {
            envio.Cancelar(relogio.Agora, "A parcela não está mais em aberto; não há o que reenviar.");
            return ResultadoDaCobranca.Falha("A parcela não está mais em aberto (paga, cancelada ou em acordo). O envio foi cancelado.");
        }

        var contato = (await titulos.ParcelasEmAbertoAsync(relogio.Hoje.AddDays(Regua.MenorDia * -1), ct))
            .FirstOrDefault(p => p.DevedorId == envio.DevedorId);
        if (contato is not null && (!contato.AutorizaEmail || contato.PediuParaNaoReceber || await repositorio.RecusaAtivaAsync(envio.DevedorId, ct) is not null))
        {
            return ResultadoDaCobranca.Falha("Esta pessoa não autoriza mais e-mail de cobrança ou pediu para não receber mensagens.");
        }

        var novoEmail = contato?.Email;
        if (envio.Situacao == SituacaoDoEnvio.Recusado && !PlanejadorDaRegua.EmailValido(novoEmail))
        {
            return ResultadoDaCobranca.Falha("O e-mail do cadastro continua inválido ou vazio. Corrija o cadastro antes de reenviar.");
        }

        try
        {
            envio.PrepararReenvio(PlanejadorDaRegua.EmailValido(novoEmail) ? novoEmail : null, relogio.Agora, usuario.Nome);
        }
        catch (RegraDaCobrancaException ex)
        {
            return ResultadoDaCobranca.Falha(ex.Message);
        }

        return ResultadoDaCobranca.Sucesso("Na fila.", envio.Id);
    }

    private async Task<ResultadoDaCobranca> EntregarSePossivelAsync(EnvioDeCobranca envio, CancellationToken ct)
    {
        var regua = await ExecutorDaRegua.ReguaDaInstalacaoAsync(repositorio, relogio, ct);
        if (!calendario.EhDiaUtil(relogio.Hoje) || !regua.DentroDoHorario(TimeOnly.FromDateTime(relogio.Agora.DateTime)))
        {
            return ResultadoDaCobranca.Sucesso("E-mail na fila. Sai no próximo horário de envio, em dia útil.", envio.Id);
        }

        var desfecho = await executor.EntregarAsync(envio, ct);
        return desfecho switch
        {
            DesfechoDaTentativa.Sucesso when envio.Situacao == SituacaoDoEnvio.GravadoEmArquivo =>
                ResultadoDaCobranca.Sucesso("Gravado em arquivo (homologação): nada foi enviado ao paciente.", envio.Id),
            DesfechoDaTentativa.Sucesso => ResultadoDaCobranca.Sucesso("E-mail enviado.", envio.Id),
            DesfechoDaTentativa.NaoConfigurado => ResultadoDaCobranca.Falha("O e-mail não está configurado nesta instalação; ficou registrado como não enviado."),
            DesfechoDaTentativa.Recusado => ResultadoDaCobranca.Falha("O provedor recusou o e-mail. Confira o endereço no cadastro."),
            DesfechoDaTentativa.NaoSeSabe => ResultadoDaCobranca.Falha("Não houve confirmação do provedor. Pode ter saído: confira antes de reenviar."),
            _ => ResultadoDaCobranca.Falha("A parcela não está mais em aberto; o envio foi cancelado.")
        };
    }

    private async Task<ResultadoDaCobranca> ConcluirAsync(Guid envioId, string acao, Action<EnvioDeCobranca, DateTimeOffset> concluir, string mensagem, CancellationToken ct)
    {
        if (!usuario.Pode(PermissoesDaCobranca.EnviarManual))
        {
            return ResultadoDaCobranca.SemPermissao("concluir tarefas da cobrança");
        }

        var envio = await repositorio.ObterEnvioAsync(envioId, ct);
        if (envio is null)
        {
            return ResultadoDaCobranca.Falha("Tarefa não encontrada. Recarregue a página.");
        }

        try
        {
            concluir(envio, relogio.Agora);
        }
        catch (RegraDaCobrancaException ex)
        {
            return ResultadoDaCobranca.Falha(ex.Message);
        }

        Trilha.Registrar(repositorio, relogio, usuario, acao, envio.Id, $"{envio.NomeDoDevedor}: {RotulosDaCobranca.Situacao(envio.Situacao)}. {envio.Observacao}".Trim());
        await repositorio.SalvarAsync(ct);
        return ResultadoDaCobranca.Sucesso(mensagem, envio.Id);
    }
}
