using CDML.Aplicacao.Portas;
using CDML.Dominio.Acesso;

namespace CDML.Aplicacao.Consultorio.Assistente;

/// <summary>
/// v115, Assistente da consulta: a permissão. Liga junto com o recurso "assistente-da-consulta" (que nasce desligado): o perfil sem a
/// permissão não vê as ações nem com o recurso ligado. Só vale para quem atende (usuário ligado a um profissional, no próprio atendimento).
/// </summary>
public static class PermissoesDoAssistente
{
    [Permissao("Consultório", "usar o assistente da consulta (IA)", PerfisDePartida = PerfilDePartida.Profissional,
        Descricao = "Pedir ao assistente que organize o rascunho da evolução em SOAP e liste pontos para conferir. O texto sai sem identificar o paciente; nada entra no prontuário sem o clique do médico. Só funciona com o recurso ligado pela clínica.")]
    public const string Usar = "Consultorio.UsarAssistente";
}

/// <summary>O que o médico fez com a proposta (vai para a trilha, sem o conteúdo).</summary>
public enum DecisaoDoMedico
{
    Usou = 1,
    Editou = 2,
    Descartou = 3,
}

/// <summary>O pedido da tela: o atendimento, o caso e o rascunho como está no campo agora.</summary>
public sealed record PedidoDoAssistenteNaTela(Guid AtendimentoId, CasoDoAssistente Caso, string? Rascunho);

/// <summary>
/// A proposta, já reidratada (com os nomes e números de volta), pronta para a tela. <paramref name="Texto"/> é o que entra na evolução
/// se o médico clicar em "Usar"; nulo quando não houve resposta. O rascunho do médico nunca é tocado aqui.
/// </summary>
public sealed record PropostaDoAssistente(CasoDoAssistente Caso, DesfechoExterno Desfecho, string? Texto, SoapProposto? Soap, IReadOnlyList<PontoProposto> Pontos, string? Mensagem)
{
    public bool Ok => Desfecho == DesfechoExterno.Sucesso && Texto is not null;

    public static PropostaDoAssistente Falha(CasoDoAssistente caso, DesfechoExterno desfecho, string mensagem) => new(caso, desfecho, null, null, [], mensagem);
}

/// <summary>O que o médico decidiu, para a trilha: o caso, a decisão e o tamanho do texto usado. Nunca o texto.</summary>
public sealed record DecisaoSobreAProposta(Guid AtendimentoId, CasoDoAssistente Caso, DecisaoDoMedico Decisao, int TamanhoDoTexto);

/// <summary>
/// O assistente da consulta para a tela do atendimento. Tudo é proposta: nada aqui grava no prontuário. Quem grava é a própria
/// evolução, quando o médico clica em "Usar" e o texto entra no campo, como se ele tivesse digitado.
/// </summary>
public interface IServicoDoAssistenteDaConsulta
{
    /// <summary>Verdadeiro só com o recurso ligado, a permissão, o adaptador configurado e quem lê o prontuário. Falha na leitura: falso.</summary>
    Task<bool> DisponivelAsync(CancellationToken ct = default);

    Task<PropostaDoAssistente> ProporAsync(PedidoDoAssistenteNaTela pedido, CancellationToken ct = default);

    Task RegistrarDecisaoAsync(DecisaoSobreAProposta decisao, CancellationToken ct = default);
}

/// <summary>
/// De onde o assistente lê, uma leitura por vez (o real liga as consultas do motor; a prévia, os contratos das telas dela) e onde a
/// trilha grava. <see cref="Auditar"/> recebe a ação, o atendimento e o resumo SEM conteúdo clínico.
/// </summary>
public sealed record FontesDoAssistente(
    Func<Guid, CancellationToken, Task<AtendimentoNaTela?>> Atendimento,
    Func<Guid, CancellationToken, Task<IdentificadoresDoPaciente>> Identificadores,
    Func<Guid, CancellationToken, Task<IReadOnlyList<AlergiaOuProblemaNaTela>>> Problemas,
    Func<string, Guid, string, CancellationToken, Task> Auditar);
