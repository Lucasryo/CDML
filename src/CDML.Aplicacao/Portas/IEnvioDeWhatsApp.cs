using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Portas;

/// <summary>Como este servidor fala com o WhatsApp. Muda na configuração do servidor (WhatsApp__Modo), não em tela.</summary>
public enum ModoDoEnvioDeWhatsApp
{
    /// <summary>Padrão. Nada é enviado nem gravado; a porta responde NaoConfigurado.</summary>
    Desligado,

    /// <summary>Homologação: cada mensagem vira um arquivo (o pedido que iria à Meta, sem o token). Ninguém recebe nada.</summary>
    Arquivo,

    /// <summary>Envio de verdade pela Cloud API da Meta (WhatsApp Business Platform).</summary>
    CloudApi
}

/// <summary>O que vai no modelo: o mínimo (LGPD). Nunca especialidade, procedimento, convênio ou qualquer dado de saúde.</summary>
public sealed record HorarioNaMensagem(string PrimeiroNome, string Clinica, string Profissional, DateOnly Data, TimeOnly Hora);

/// <param name="Para">O celular só com algarismos, com o 55 ("5511987654321"); o adaptador põe o "+".</param>
/// <param name="ChaveDeIdempotencia">A chave da mensagem no sistema. Vai à Meta em biz_opaque_callback_data e volta nos status:
/// é assim que um "não sei" se resolve sem reenviar. A Cloud API não tem cabeçalho de idempotência: por isso o adaptador
/// NUNCA repete sozinho um envio sem resposta.</param>
public sealed record PedidoDeWhatsApp(string Para, HorarioNaMensagem Horario, string ChaveDeIdempotencia);

/// <summary>O que vai no convite de retenção: só o primeiro nome e o nome da clínica (LGPD: nada de profissional, procedimento ou data).</summary>
public sealed record ConviteNaMensagem(string PrimeiroNome, string Clinica);

/// <summary>O convite de retenção (modelo de marketing). Mesmas regras do pedido de horário: chave única, nunca repetido sozinho.</summary>
public sealed record PedidoDeConviteDeWhatsApp(string Para, ModeloDaRetencao Modelo, ConviteNaMensagem Convite, string ChaveDeIdempotencia);

/// <summary>A resposta da Meta em três (mais "não configurado"). <paramref name="SoEmArquivo"/>: modo arquivo, nada saiu.</summary>
public sealed record RespostaDoWhatsApp(DesfechoExterno Desfecho, string? IdNaMeta, string? Motivo, bool SoEmArquivo = false);

/// <summary>
/// Envio de mensagens por modelo aprovado (template) pela Cloud API do WhatsApp. Só modelos: a clínica escreve primeiro, fora
/// da janela de 24 h de atendimento, e fora dela a Meta só aceita modelo aprovado. Cada finalidade tem o seu método e o seu
/// modelo; nenhum texto livre sai daqui.
/// <para>Respostas: <see cref="DesfechoExterno.Sucesso"/> (a Meta aceitou e devolveu o id; aceitar não é entregar),
/// <see cref="DesfechoExterno.Recusado"/> (a Meta respondeu com erro: o motivo vem no texto), <see cref="DesfechoExterno.NaoSeSabe"/>
/// (rede, tempo esgotado, erro desconhecido ou indisponibilidade: pode ter saído; nunca vira "recusado" e nunca é repetido
/// sozinho) e <see cref="DesfechoExterno.NaoConfigurado"/> (nada foi tentado).</para>
/// </summary>
public interface IEnvioDeWhatsApp
{
    ModoDoEnvioDeWhatsApp Modo { get; }

    /// <summary>Tem o necessário para tentar no modo escolhido (no modo arquivo: a pasta; no real: token e número).</summary>
    bool Configurado { get; }

    /// <summary>O que falta configurar no servidor, uma frase por item. Nunca mostra token nem segredo.</summary>
    IReadOnlyList<string> Pendencias { get; }

    /// <summary>O número da clínica no WhatsApp, como a clínica quer exibir (WhatsApp__NumeroExibido); nulo se não informado.</summary>
    string? NumeroExibido { get; }

    /// <summary>O nome do modelo de cada finalidade, como cadastrado na Meta (padrão do sistema ou o do servidor).</summary>
    string NomeDoModelo(FinalidadeDaMensagem finalidade);

    /// <summary>A confirmação do horário, com os botões "Confirmo", "Preciso remarcar" e "Preciso cancelar".</summary>
    Task<RespostaDoWhatsApp> EnviarConfirmacaoAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default);

    /// <summary>A oferta de um horário que abriu (lista de espera), com os botões "Quero o horário" e "Não posso".</summary>
    Task<RespostaDoWhatsApp> EnviarOfertaDeVagaAsync(PedidoDeWhatsApp pedido, CancellationToken ct = default);

    /// <summary>O nome, na Meta, do modelo de convite de retenção (padrão do sistema ou o do servidor).</summary>
    string NomeDoModeloDeRetencao(ModeloDaRetencao modelo);

    /// <summary>O convite de retenção (categoria marketing), com os botões "Quero agendar", "Agora não" e "Parar de receber".</summary>
    Task<RespostaDoWhatsApp> EnviarConviteDeRetencaoAsync(PedidoDeConviteDeWhatsApp pedido, CancellationToken ct = default);
}

/// <summary>Um status de mensagem que a Meta mandou ao webhook ("sent", "delivered", "read", "failed").</summary>
/// <param name="ChaveDoNegocio">O biz_opaque_callback_data que foi no envio: a nossa chave de idempotência.</param>
/// <param name="Motivo">Em "failed": o título e o detalhe do erro, como a Meta mandou.</param>
public sealed record StatusDoWhatsApp(string IdNaMeta, string Status, DateTimeOffset Quando, string? ChaveDoNegocio, string? Motivo);

/// <summary>Uma mensagem do paciente que a Meta mandou ao webhook.</summary>
/// <param name="De">O número de quem mandou (só algarismos, como a Meta informa; pode faltar se o usuário só tem nome de usuário).</param>
/// <param name="EmRespostaA">O id da NOSSA mensagem que ele respondeu (context.id), quando há.</param>
public sealed record RecebidaDoWhatsApp(string IdNaMeta, string De, DateTimeOffset Quando, TipoDaMensagemRecebida Tipo, string? Texto, string? EmRespostaA);

/// <summary>O que um POST do webhook trouxe, já com a assinatura conferida.</summary>
public sealed record LoteDoWebhookDoWhatsApp(IReadOnlyList<StatusDoWhatsApp> Status, IReadOnlyList<RecebidaDoWhatsApp> Recebidas)
{
    public static LoteDoWebhookDoWhatsApp Vazio { get; } = new([], []);
}
