using CDML.Dominio.Recursos;

namespace CDML.Aplicacao.Recursos;

/// <summary>Uma resposta de "O que a clínica usa?": o nome, a frase curta e os recursos que ela liga ou desliga juntos.</summary>
public sealed record UsoDaClinica(string Id, string Nome, string Frase, IReadOnlyList<string> Chaves)
{
    /// <summary>A chave que diz se a pergunta foi respondida (a primeira: quem respondeu gravou a regra dela no ambiente).</summary>
    public string Principal => Chaves[0];
}

/// <summary>
/// "O que a clínica usa?" (v88, dono 28/11/2026: menu de ~55 para ~30 itens): o 1º passo do guia da configuração. Cada resposta
/// liga ou desliga, no ambiente desta instalação, os Recursos que já existem (Configuração › Recursos); o que fica desligado some
/// do menu e do Ctrl K pela regra de sempre (RotasDosRecursos). Nenhum recurso novo: só o agrupamento que a pergunta faz.
/// </summary>
public static class OQueAClinicaUsa
{
    public const string Motivo = "O que a clínica usa? (primeira configuração)";

    public static readonly IReadOnlyList<UsoDaClinica> Usos =
    [
        new("convenio", "Convênio", "Guias TISS, autorizações, lotes e glosas.",
            [CatalogoDeRecursos.Guias, CatalogoDeRecursos.PainelDoFaturamento, CatalogoDeRecursos.Autorizacoes, CatalogoDeRecursos.AuditoriaELotes,
             CatalogoDeRecursos.GlosasERecursos, CatalogoDeRecursos.ConveniosEPrecos]),
        new("pacotes", "Pacotes", "Venda de pacotes de sessões no particular.", [CatalogoDeRecursos.Pacotes]),
        new("whatsapp", "WhatsApp", "Confirmação do dia e conversas com o paciente.", [CatalogoDeRecursos.Crm, CatalogoDeRecursos.CrmWhatsApp]),
        new("portal", "Portal do paciente", "O paciente vê consultas e documentos pelo celular.", [CatalogoDeRecursos.PortalDoPaciente]),
        new("exames-de-imagem", "Exames de imagem", "Importar o DICOM e imprimir em folha A4.", [CatalogoDeRecursos.ExamesDeImagem]),
        new("estoque", "Estoque", "Materiais e medicamentos, com entrada e saída.", [CatalogoDeRecursos.Estoque]),
        new("dmed", "DMED", "A declaração anual de serviços médicos.", [CatalogoDeRecursos.Dmed]),
    ];

    /// <summary>Respondida quando o ambiente tem a regra de ao menos uma das chaves principais (quem respondeu gravou todas).</summary>
    public static bool Respondida(IEnumerable<string> chavesComRegraNoAmbiente)
    {
        ArgumentNullException.ThrowIfNull(chavesComRegraNoAmbiente);
        var comRegra = chavesComRegraNoAmbiente.ToHashSet(StringComparer.Ordinal);
        return Usos.Any(u => comRegra.Contains(u.Principal));
    }

    /// <summary>As mudanças que a resposta grava: cada chave do uso, ligada ou desligada, explícita no ambiente (marca a resposta).</summary>
    public static IReadOnlyList<MudancaPedida> Mudancas(IReadOnlyDictionary<string, bool> respostas, string ambiente)
    {
        ArgumentNullException.ThrowIfNull(respostas);
        return [.. Usos.Where(u => respostas.ContainsKey(u.Id))
            .SelectMany(u => u.Chaves.Select(c => new MudancaPedida(c, EscopoDoRecurso.Ambiente, ambiente, respostas[u.Id], Motivo)))];
    }
}
