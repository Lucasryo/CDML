namespace CDML.Aplicacao.Portas;

/// <summary>Os casos de uso do assistente da consulta.</summary>
public enum CasoDoAssistente
{
    /// <summary>Propor a evolução em S/O/A/P a partir do rascunho (digitado ou ditado).</summary>
    OrganizarEmSoap = 1,

    /// <summary>Listar possíveis interações, conflitos com alergia e omissões para o médico CONFERIR.</summary>
    PontosDeAtencao = 2,
}

/// <summary>
/// O que sai do servidor para o serviço de fora. Tudo aqui JÁ passou pelo pseudonimizador: nome, CPF, telefone, e-mail, endereço e
/// números de documento viraram marcadores ([NOME_1], [CPF_1]…). Nenhum identificador do paciente (nem o id interno) vai junto.
/// </summary>
public sealed record PedidoAoAssistente(
    CasoDoAssistente Caso,
    string Rascunho,
    IReadOnlyList<string> Alergias,
    IReadOnlyList<string> Problemas,
    IReadOnlyList<string> Medicamentos);

/// <summary>A evolução proposta em quatro partes. O médico aceita, edita ou descarta.</summary>
public sealed record SoapProposto(string Subjetivo, string Objetivo, string Avaliacao, string Plano);

/// <summary>Um ponto para o médico conferir. Tipo: "interacao", "alergia", "omissao" ou "outro".</summary>
public sealed record PontoProposto(string Tipo, string Texto);

/// <summary>
/// A resposta, com os desfechos de <see cref="DesfechoExterno"/>: deu certo, a outra parte recusou, não sei (rede, tempo, resposta
/// ilegível) e não configurado. Nunca é gravada no prontuário por si: vira proposta na tela.
/// </summary>
public sealed record RespostaDoAssistente(DesfechoExterno Desfecho, SoapProposto? Soap, IReadOnlyList<PontoProposto> Pontos, string? Mensagem)
{
    public static RespostaDoAssistente Falha(DesfechoExterno desfecho, string mensagem) => new(desfecho, null, [], mensagem);
}

/// <summary>
/// O assistente clínico de fora (um modelo de linguagem). Adaptadores em CDML.Integracoes/Assistente: desligado (o padrão), falso
/// (testes e prévia, sem rede) e o da Anthropic. Sem repetição automática: quem tenta de novo é o médico, com um clique.
/// </summary>
public interface IAssistenteClinico
{
    /// <summary>Falso quando a instalação não tem o adaptador ligado (modo desligado ou sem chave): a tela nem mostra as ações.</summary>
    bool Configurado { get; }

    /// <summary>Quem responde, para a trilha ("Anthropic · claude-haiku-5-5", "Assistente de demonstração").</summary>
    string Fornecedor { get; }

    Task<RespostaDoAssistente> PedirAsync(PedidoAoAssistente pedido, CancellationToken ct = default);
}
