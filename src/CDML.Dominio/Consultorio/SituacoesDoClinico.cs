namespace CDML.Dominio.Consultorio;

public enum TipoDeProblema
{
    Alergia = 1,
    Problema = 2,
}

public enum GravidadeDaAlergia
{
    Leve = 1,
    Moderada = 2,
    Grave = 3,
}

/// <summary>Ativo vale para o alerta; resolvido e registrado por engano saem dele, sem apagar.</summary>
public enum SituacaoDoProblema
{
    Ativo = 1,
    Resolvido = 2,
    RegistradoPorEngano = 3,
}

/// <summary>Que papel é, na central de documentos.</summary>
public enum TipoNaCentral
{
    Receita = 1,
    Atestado = 2,
    PedidoDeExame = 3,
    DeclaracaoDeComparecimento = 4,
    Laudo = 5,
    Encaminhamento = 6,
    TermoDeConsentimento = 7,
    ReceitaDeControleEspecial = 8,
}

public enum SituacaoNaCentral
{
    Valido = 1,
    Cancelado = 2,
}

/// <summary>Onde o prontuário foi lido (LGPD).</summary>
public enum OndeFoiLido
{
    Atendimento = 1,
    Historico = 2,
    Documento = 3,
    Anexo = 4,
    AlergiasEProblemas = 5,
    /// <summary>Da antiga triagem, que saiu do sistema (dono, 22/11/2026): fica só para ler os registros de acesso antigos.</summary>
    Triagem = 6,

    /// <summary>A cópia do prontuário gerada para o paciente (LGPD, art. 18).</summary>
    CopiaDoProntuario = 7,
}
