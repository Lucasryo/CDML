namespace CDML.Aplicacao.Consultorio.Teleconsulta;

/// <summary>As três respostas de toda integração externa (CLAUDE.md, DX 8).</summary>
public enum RespostaDaSalaDeVideo
{
    /// <summary>A sala está pronta: os links valem.</summary>
    Pronta = 1,

    /// <summary>O servidor de vídeo (ou a configuração) recusou: falta o link, o servidor não aceita, a sala não existe.</summary>
    Recusada = 2,

    /// <summary>Não se sabe (falha de rede, sem resposta). Nunca vira "recusada"; quem pediu tenta de novo pelo botão.</summary>
    NaoSei = 3,
}

/// <summary>
/// O que a sala precisa saber do horário. Nenhum dado do paciente: o nome da sala não pode levar nada dele.
/// </summary>
/// <param name="SalaAberta">A sala que já está aberta para este horário (a mesma serve ao médico e ao paciente); nula: criar uma.</param>
/// <param name="LinkExterno">O link de outra ferramenta, colado pela clínica (só o adaptador "link externo" usa).</param>
/// <param name="NomeDoProfissional">Como o médico aparece na sala (o paciente aparece como "Paciente").</param>
/// <param name="ValidaAte">Até quando o link do médico vale (o fim do horário mais a tolerância); o adaptador com token usa como expiração.</param>
/// <param name="PacienteValidoAte">Até quando o link do paciente vale (minutos depois de gerado, nunca depois de <paramref name="ValidaAte"/>).</param>
public sealed record PedidoDaSala(Guid AgendamentoId, string? SalaAberta, string? LinkExterno, string NomeDoProfissional, DateTimeOffset ValidaAte,
    DateTimeOffset? PacienteValidoAte = null);

/// <summary>A sala pronta: o identificador (guardado no horário para o outro lado entrar na mesma) e os dois links.</summary>
public sealed record SalaDeVideo(string Sala, Uri LinkDoMedico, Uri LinkDoPaciente);

public sealed record ResultadoDaSala(RespostaDaSalaDeVideo Resposta, SalaDeVideo? Sala = null, string? Motivo = null)
{
    public static ResultadoDaSala Pronta(SalaDeVideo sala) => new(RespostaDaSalaDeVideo.Pronta, sala);

    public static ResultadoDaSala Recusada(string motivo) => new(RespostaDaSalaDeVideo.Recusada, null, motivo);

    public static ResultadoDaSala NaoSei(string motivo) => new(RespostaDaSalaDeVideo.NaoSei, null, motivo);
}

/// <summary>
/// v115: a porta da sala de vídeo da teleconsulta (docs/decisoes/teleconsulta.md). Cria (ou reaproveita) e encerra a sala de UM
/// horário e devolve o link do médico e o do paciente. Adaptadores: o Jitsi Meet da clínica (servidor próprio, por variável) e o
/// link externo (a clínica cola o link de outra ferramenta). Sem configuração, <see cref="SemSalaDeVideo"/>: nenhuma chamada a
/// ninguém. Nenhum adaptador grava a consulta.
/// </summary>
public interface ISalaDeVideo
{
    /// <summary>"jitsi", "link-externo" ou "nenhum" (para a tela e a trilha; nunca um endereço).</summary>
    string Adaptador { get; }

    /// <summary>A sala pode ser aberta (o adaptador tem o que precisa). Falso: a tela diz <see cref="Pendencia"/>.</summary>
    bool Configurada { get; }

    /// <summary>A clínica cola o link de outra ferramenta em cada horário.</summary>
    bool PedeLinkExterno { get; }

    /// <summary>O que falta configurar, em português, sem endereço nem segredo; nulo quando nada falta.</summary>
    string? Pendencia { get; }

    Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default);

    Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default);
}

/// <summary>O padrão: nenhum servidor de vídeo configurado. Não chama ninguém e recusa abrir, dizendo o que falta.</summary>
public sealed class SemSalaDeVideo : ISalaDeVideo
{
    public const string Frase = "O servidor de vídeo da clínica não está configurado. Fale com quem cuida do sistema.";

    public string Adaptador => "nenhum";

    public bool Configurada => false;

    public bool PedeLinkExterno => false;

    public string? Pendencia => Frase;

    public Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default) => Task.FromResult(ResultadoDaSala.Recusada(Frase));

    public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.Pronta);
}

/// <summary>
/// A configuração que vale para as regras (não para o adaptador): quantos minutos antes o paciente entra
/// (<c>Teleconsulta__MinutosAntes</c>, padrão 10, de 0 a 60).
/// </summary>
public sealed class ConfiguracaoDaTeleconsulta
{
    public const string Secao = "Teleconsulta";

    public int? MinutosAntes { get; init; }

    public int MinutosAntesValendo => Dominio.Consultorio.Teleconsulta.RegrasDaTeleconsulta.MinutosAntes(MinutosAntes);
}
