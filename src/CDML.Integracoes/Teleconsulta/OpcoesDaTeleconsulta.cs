namespace CDML.Integracoes.Teleconsulta;

/// <summary>
/// v115: a configuração "Teleconsulta" do servidor (docs/decisoes/teleconsulta.md; exemplo comentado em deploy/config/teleconsulta.env.exemplo).
/// Sem <see cref="Adaptador"/>, nenhuma sala: o sistema não chama ninguém. A chave do token SÓ por variável de ambiente
/// (<c>Teleconsulta__Jitsi__Segredo</c>), nunca no repositório, na tela ou no log.
/// </summary>
public sealed class OpcoesDaTeleconsulta
{
    public const string Secao = "Teleconsulta";
    public const string AdaptadorJitsi = "jitsi";
    public const string AdaptadorLinkExterno = "link-externo";

    /// <summary>"jitsi" (o servidor Jitsi Meet da clínica) ou "link-externo" (a clínica cola o link de outra ferramenta). Vazio: nenhum.</summary>
    public string? Adaptador { get; set; }

    /// <summary>Quantos minutos antes do horário o paciente já entra (padrão 10; de 0 a 60).</summary>
    public int? MinutosAntes { get; set; }

    public OpcoesDoJitsi Jitsi { get; set; } = new();
}

/// <summary>O servidor Jitsi Meet AUTOHOSPEDADO da clínica.</summary>
public sealed class OpcoesDoJitsi
{
    /// <summary>O endereço https do servidor da clínica (ex.: https://video.clinica.exemplo). Nunca o serviço público sem decisão.</summary>
    public string? Endereco { get; set; }

    /// <summary>O identificador do app no servidor (app_id do prosody), só quando o servidor exige token (JWT).</summary>
    public string? AppId { get; set; }

    /// <summary>A chave do token (app_secret). Nunca vai para log, tela nem mensagem de erro.</summary>
    public string? Segredo { get; set; }

    /// <summary>
    /// O serviço público (meet.jit.si, 8x8.vc) é envio a terceiro de fora da clínica: só com a decisão da direção registrada
    /// (CLAUDE.md, CX 5). Falso (o padrão): o endereço público é recusado.
    /// </summary>
    public bool ServicoPublicoAprovadoPelaDirecao { get; set; }

    /// <summary>
    /// Sem token (AppId e Segredo), qualquer pessoa que descubra o nome da sala entra nela. Por isso o servidor da clínica só é aceito
    /// com token, salvo decisão da direção registrada (docs/decisoes/teleconsulta.md). Falso (o padrão): sem token, a sala é recusada.
    /// </summary>
    public bool SemTokenAprovadoPelaDirecao { get; set; }
}
