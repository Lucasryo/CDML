using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao.WhatsApp;

/// <summary>
/// O envio de uma mensagem, igual para a confirmação, a oferta de vaga e o teste. A ordem é a garantia:
/// <list type="number">
/// <item>grava a mensagem "preparada" com a chave única ANTES de chamar a Meta (duas máquinas, ou um duplo clique, param aqui:
/// a segunda gravação é recusada pelo banco e nada é enviado duas vezes);</item>
/// <item>chama a Meta uma vez (o adaptador nunca repete sozinho);</item>
/// <item>grava a resposta e a trilha juntas: aceita, recusada (com o motivo da Meta), sem confirmação (não se sabe) ou só em arquivo.</item>
/// </list>
/// Se o sistema cair entre 1 e 3, a mensagem fica "preparada" e a tarefa a marca "sem confirmação" depois de
/// <see cref="PrazoDoEnvio"/>, sem reenviar. Um status da Meta que chegue depois (pela chave) diz o que houve.
/// </summary>
internal sealed class EntregaDoWhatsApp(IDadosDoFinanceiro dados, IEnvioDeWhatsApp envio, IRelogio relogio)
{
    public static readonly TimeSpan PrazoDoEnvio = TimeSpan.FromMinutes(15);

    /// <summary>Devolve a mensagem com a situação final; nulo quando outra gravação já tinha a mesma chave (nada foi enviado).</summary>
    public Task<MensagemDeWhatsApp?> EnviarAsync(MensagemDeWhatsApp mensagem, PedidoDeWhatsApp pedido, Autor autor, string acaoNaTrilha, string entidade,
        Guid? entidadeId, string descricao, CancellationToken ct) =>
        EnviarAsync(mensagem, c => mensagem.Finalidade == FinalidadeDaMensagem.OfertaDeVaga ? envio.EnviarOfertaDeVagaAsync(pedido, c) : envio.EnviarConfirmacaoAsync(pedido, c),
            autor, acaoNaTrilha, entidade, entidadeId, descricao, ct);

    /// <summary>
    /// O mesmo envio, com a chamada à Meta escolhida por quem pede (o convite de retenção tem pedido próprio). O que já estiver
    /// acrescentado na porta de dados (o convite) vai na MESMA gravação da mensagem preparada: ou os dois, ou nenhum.
    /// </summary>
    public async Task<MensagemDeWhatsApp?> EnviarAsync(MensagemDeWhatsApp mensagem, Func<CancellationToken, Task<RespostaDoWhatsApp>> chamar, Autor autor,
        string acaoNaTrilha, string entidade, Guid? entidadeId, string descricao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chamar);
        dados.Adicionar(mensagem);
        try
        {
            await dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (RegistroRepetidoException)
        {
            dados.Descartar();
            return null;
        }

        RespostaDoWhatsApp resposta;
        try
        {
            resposta = await chamar(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // O desligamento do servidor no meio: a mensagem fica "preparada" e a tarefa a dá como "sem confirmação" depois.
            throw;
        }
#pragma warning disable CA1031 // Qualquer falha no meio do envio é "não sei": pode ter saído. Nunca vira "recusado".
        catch (Exception)
#pragma warning restore CA1031
        {
            resposta = new RespostaDoWhatsApp(DesfechoExterno.NaoSeSabe, null, "Erro inesperado no envio; não dá para saber se a mensagem saiu.");
        }

        var agora = relogio.Agora;
        for (var tentativa = 1; ; tentativa++)
        {
            // O salvar esquece o que rastreava: relê a linha (com o que o webhook já tenha mudado) e aplica a resposta por cima.
            mensagem = await dados.PrimeiroAsync(dados.Consultar<MensagemDeWhatsApp>().Where(x => x.Id == mensagem.Id), ct).ConfigureAwait(false)
                ?? throw new InvalidOperationException("A mensagem sumiu entre o envio e a gravação.");
            Aplicar(mensagem, resposta, agora);
            dados.Adicionar(RegistroDeAuditoria.Novo($"{acaoNaTrilha}.{Sufixo(mensagem.Situacao)}", entidade, entidadeId,
                Limitar($"{descricao} para {mensagem.TelefoneMascarado}: {MensagemDeWhatsApp.Rotulo(mensagem.Situacao)}"
                    + (mensagem.Motivo is { } m && mensagem.Situacao != SituacaoDaMensagem.GravadaEmArquivo ? $" ({m})" : string.Empty)), null, autor, agora));
            try
            {
                await dados.SalvarAsync(ct).ConfigureAwait(false);
                return mensagem;
            }
            catch (GravacaoConcorrenteException) when (tentativa < 3)
            {
                // O webhook (um "sent" que chegou antes da resposta) mexeu na mesma linha: a volta relê e aplica de novo.
                dados.Descartar();
            }
        }
    }

    public static void Aplicar(MensagemDeWhatsApp mensagem, RespostaDoWhatsApp resposta, DateTimeOffset agora)
    {
        switch (resposta.Desfecho)
        {
            case DesfechoExterno.Sucesso when resposta.SoEmArquivo:
                mensagem.RegistrarGravadaEmArquivo(resposta.IdNaMeta, agora);
                break;
            case DesfechoExterno.Sucesso:
                mensagem.RegistrarAceite(resposta.IdNaMeta, agora);
                break;
            case DesfechoExterno.Recusado:
                mensagem.RegistrarRecusa("A Meta recusou: " + (resposta.Motivo ?? "sem motivo informado."), agora);
                break;
            case DesfechoExterno.NaoConfigurado:
                mensagem.RegistrarRecusa("Nada foi tentado: o WhatsApp não está configurado neste servidor.", agora);
                break;
            default:
                mensagem.RegistrarSemConfirmacao(resposta.Motivo ?? "Sem resposta da Meta: a mensagem pode ter saído. O sistema não reenvia sozinho.");
                break;
        }
    }

    public static string Sufixo(SituacaoDaMensagem s) => s switch
    {
        SituacaoDaMensagem.Enviada or SituacaoDaMensagem.Entregue or SituacaoDaMensagem.Lida => "enviada",
        SituacaoDaMensagem.GravadaEmArquivo => "arquivo",
        SituacaoDaMensagem.Falhou => "recusada",
        _ => "naosesabe",
    };

    private static string Limitar(string texto) => texto.Length <= 500 ? texto : texto[..499] + "…";
}
