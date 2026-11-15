namespace CDML.Aplicacao.Portas;

/// <summary>Um aviso de mudança do dia a um paciente (o profissional vai atrasar, não vem, sai mais cedo).</summary>
public sealed record AvisoDeImprevisto(Guid PacienteId, Guid AgendamentoId, Guid ProfissionalId, DateOnly Data, TimeOnly Inicio, string Mudanca);

/// <summary>As três respostas de quem avisa (DX 8): foi, a outra parte recusou, não se sabe. Falha de rede nunca é "recusado".</summary>
public enum RespostaDoAvisoDeImprevisto
{
    Enviado = 1,
    Recusado = 2,
    NaoSei = 3
}

/// <summary>
/// Avisa o paciente afetado por um imprevisto do profissional por mensagem. Por padrão NÃO envia nada (<see cref="LigadoAsync"/>
/// falso): a recepção liga para o paciente e registra o contato. A ligação ao WhatsApp oficial pede um modelo próprio aprovado
/// pela Meta (o número é o da clínica; o cadastro na Meta é depois, decisão do dono) e a decisão de LGPD registrada. Nada sai
/// sozinho: só quando a pessoa pede, e nunca repetido sem ela pedir de novo.
/// </summary>
public interface IAvisoDeImprevistoAoPaciente
{
    Task<bool> LigadoAsync(CancellationToken ct = default);

    Task<RespostaDoAvisoDeImprevisto> AvisarAsync(AvisoDeImprevisto aviso, CancellationToken ct = default);
}

/// <summary>A porta desligada (o padrão): não envia nada, e a tela não oferece o envio.</summary>
public sealed class AvisoDeImprevistoDesligado : IAvisoDeImprevistoAoPaciente
{
    public Task<bool> LigadoAsync(CancellationToken ct = default) => Task.FromResult(false);

    public Task<RespostaDoAvisoDeImprevisto> AvisarAsync(AvisoDeImprevisto aviso, CancellationToken ct = default) =>
        throw new InvalidOperationException("O aviso por mensagem está desligado: a tela não devia oferecer o envio.");
}
