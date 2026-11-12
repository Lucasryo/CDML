using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>As permissões do módulo. O gestor as concede por usuário na tela de acessos.</summary>
public static class PermissoesDaCobranca
{
    /// <summary>Ligar e desligar a régua, mudar etapas, horários e textos.</summary>
    [Permissao("Régua de cobrança", "configurar a régua")]
    public const string ConfigurarRegua = "Cobranca.ConfigurarRegua";

    /// <summary>Registrar promessa de pagamento, pausa a pedido do paciente, contestação e pedido para não receber mensagens.</summary>
    [Permissao("Régua de cobrança", "registrar promessa, pausa e contestação", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string RegistrarPromessa = "Cobranca.RegistrarPromessa";

    /// <summary>Mandar mensagem fora da régua, marcar tarefas de WhatsApp, resolver avisos e reenviar e-mails.</summary>
    [Permissao("Régua de cobrança", "enviar fora da régua e marcar tarefas", PerfisDePartida = PerfilDePartida.Financeiro)]
    public const string EnviarManual = "Cobranca.EnviarManual";

    public static readonly IReadOnlyList<string> Todas = [ConfigurarRegua, RegistrarPromessa, EnviarManual];
}

/// <summary>Resposta de um comando da régua: deu certo ou não, e a frase para a tela.</summary>
public sealed record ResultadoDaCobranca(bool Ok, string Mensagem, Guid? Id = null)
{
    public static ResultadoDaCobranca Sucesso(string mensagem, Guid? id = null) => new(true, mensagem, id);

    public static ResultadoDaCobranca Falha(string mensagem) => new(false, mensagem);

    public static ResultadoDaCobranca SemPermissao(string oQue) =>
        new(false, $"Você não tem permissão para {oQue}. Peça ao gestor da clínica.");
}

/// <summary>Rótulos em português para as telas. A tela diz a verdade: "na fila" não é "enviado".</summary>
public static class RotulosDaCobranca
{
    public static string Canal(CanalDeCobranca canal) => canal switch
    {
        CanalDeCobranca.Email => "E-mail",
        CanalDeCobranca.TarefaWhatsApp => "WhatsApp (equipe)",
        _ => "Aviso interno"
    };

    public static string Situacao(SituacaoDoEnvio situacao) => situacao switch
    {
        SituacaoDoEnvio.Pendente => "Na fila",
        SituacaoDoEnvio.Enviando => "Entregando",
        SituacaoDoEnvio.Enviado => "Enviado",
        SituacaoDoEnvio.Recusado => "Recusado pelo provedor",
        SituacaoDoEnvio.NaoSeSabe => "Sem confirmação",
        SituacaoDoEnvio.NaoConfigurado => "E-mail não configurado",
        SituacaoDoEnvio.GravadoEmArquivo => "Gravado em arquivo (homologação)",
        SituacaoDoEnvio.AguardandoEquipe => "Aguardando a equipe",
        SituacaoDoEnvio.FeitoPelaEquipe => "Enviado pela equipe",
        SituacaoDoEnvio.EquipeNaoConseguiu => "A equipe não conseguiu",
        SituacaoDoEnvio.AvisoAberto => "Aviso aberto",
        SituacaoDoEnvio.AvisoResolvido => "Aviso resolvido",
        _ => "Cancelado"
    };

    public static string Motivo(MotivoDaPausa motivo) => motivo switch
    {
        MotivoDaPausa.PromessaDePagamento => "Promessa de pagamento",
        MotivoDaPausa.Contestacao => "Contestação do paciente",
        _ => "Pedido do paciente"
    };
}

/// <summary>Grava uma linha na trilha. Chamado antes do <see cref="IRepositorioDaCobranca.SalvarAsync"/> do ato: grava junto.</summary>
internal static class Trilha
{
    public const string Sistema = "Régua automática";

    public static void Registrar(IRepositorioDaCobranca repositorio, IRelogio relogio, IUsuarioAtual? usuario, string acao, Guid? alvoId, string detalhe) =>
        repositorio.Adicionar(new RegistroDaTrilhaDeCobranca(
            Guid.NewGuid(),
            relogio.Agora,
            usuario?.Id,
            usuario?.Nome ?? Sistema,
            acao,
            alvoId,
            detalhe));
}
