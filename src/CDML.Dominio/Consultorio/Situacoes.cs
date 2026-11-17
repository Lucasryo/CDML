namespace CDML.Dominio.Consultorio;

/// <summary>
/// O caminho do atendimento no consultório: aguardando (o paciente chegou) → chamado (painel da TV) → em atendimento →
/// finalizado. Finalizado não volta: a correção da evolução entra como adendo.
/// </summary>
public enum SituacaoDoAtendimentoClinico
{
    Aguardando = 1,
    Chamado = 2,
    EmAtendimento = 3,
    Finalizado = 4,
}

/// <summary>O que é o arquivo anexado à ficha do paciente.</summary>
public enum TipoDeAnexo
{
    ResultadoDeExame = 1,
    Laudo = 2,
    Imagem = 3,
    Receita = 4,
    Documento = 5,
    Outro = 9,
}

/// <summary>Os rótulos de tela dos enums do consultório, num lugar só.</summary>
public static class RotulosDoConsultorio
{
    public static string Rotulo(SituacaoDoAtendimentoClinico s) => s switch
    {
        SituacaoDoAtendimentoClinico.Aguardando => "Aguardando",
        SituacaoDoAtendimentoClinico.Chamado => "Chamado",
        SituacaoDoAtendimentoClinico.EmAtendimento => "Em atendimento",
        SituacaoDoAtendimentoClinico.Finalizado => "Finalizado",
        _ => "—",
    };

    public static string Rotulo(TipoDeAnexo t) => t switch
    {
        TipoDeAnexo.ResultadoDeExame => "Resultado de exame",
        TipoDeAnexo.Laudo => "Laudo",
        TipoDeAnexo.Imagem => "Imagem",
        TipoDeAnexo.Receita => "Receita",
        TipoDeAnexo.Documento => "Documento",
        _ => "Outro",
    };
}
