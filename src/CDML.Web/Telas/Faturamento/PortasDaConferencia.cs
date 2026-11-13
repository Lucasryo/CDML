namespace CDML.Web.Telas.Faturamento;

/// <summary>A porta (botão) que resolve uma pendência no lugar (ux-texto-f1.md §1, "Pendências da conferência").</summary>
public enum PortaDaPendencia
{
    Nenhuma,
    TrocarConvenio,
    CorrigirData,
    Carteirinha,
    Autorizacao,
    IncluirPreco,
    MudarParaSpSadt,
    TipoDaConsulta,
    TipoDeAtendimento,
    Profissional
}

/// <summary>Um item da conferência viva: ok (✓ com o fato conferido) ou falta (a frase do motor e a porta).</summary>
public sealed record ItemDaConferencia(string Chave, bool Ok, string Texto, PortaDaPendencia Porta, string? RotuloDaPorta);

/// <summary>
/// Liga a frase da conferência (do motor, Conferencia.Pendencias) à porta que a resolve, e completa a lista com o que já está
/// conferido. Não decide nada: a lista do que falta é a do motor; aqui só se escolhe o botão e o texto do ✓.
/// </summary>
public static class PortasDaConferencia
{
    public static (PortaDaPendencia Porta, string? Rotulo, string Grupo) Porta(string pendencia)
    {
        ArgumentNullException.ThrowIfNull(pendencia);
        var p = pendencia.ToLowerInvariant();
        if (p.StartsWith("o convênio está", StringComparison.Ordinal)) return (PortaDaPendencia.TrocarConvenio, "Trocar convênio", "convenio");
        if (p.StartsWith("a data do atendimento", StringComparison.Ordinal)) return (PortaDaPendencia.CorrigirData, "Corrigir data", "data");
        if (p.StartsWith("informe a carteirinha", StringComparison.Ordinal)) return (PortaDaPendencia.Carteirinha, "Informar", "carteirinha");
        if (p.StartsWith("a carteirinha venceu", StringComparison.Ordinal)) return (PortaDaPendencia.Carteirinha, "Atualizar", "carteirinha");
        if (p.StartsWith("o convênio exige autorização", StringComparison.Ordinal)) return (PortaDaPendencia.Autorizacao, "Informar senha e data", "autorizacao");
        if (p.StartsWith("a senha da autorização venceu", StringComparison.Ordinal)) return (PortaDaPendencia.Autorizacao, "Atualizar senha", "autorizacao");
        if (p.StartsWith("informe a data da autorização", StringComparison.Ordinal)) return (PortaDaPendencia.Autorizacao, "Informar data", "autorizacao");
        if (p.StartsWith("sem preço na tabela", StringComparison.Ordinal)) return (PortaDaPendencia.IncluirPreco, "Incluir preço", "preco");
        if (p.StartsWith("guia de consulta tem um procedimento", StringComparison.Ordinal)) return (PortaDaPendencia.MudarParaSpSadt, "Mudar para SP/SADT", "tipo");
        if (p.StartsWith("diga o tipo da consulta", StringComparison.Ordinal) || p.StartsWith("atendimento do tipo consulta", StringComparison.Ordinal))
            return (PortaDaPendencia.TipoDaConsulta, null, "tipo");
        if (p.StartsWith("diga o tipo de atendimento", StringComparison.Ordinal)) return (PortaDaPendencia.TipoDeAtendimento, "Escolher", "tipo");
        if (p.StartsWith("complete o profissional", StringComparison.Ordinal) || p.StartsWith("conselho", StringComparison.Ordinal) || p.StartsWith("uf do conselho", StringComparison.Ordinal)
            || p.StartsWith("o cbo", StringComparison.Ordinal) || p.StartsWith("o número no conselho", StringComparison.Ordinal))
            return (PortaDaPendencia.Profissional, "Completar profissional", "profissional");
        return (PortaDaPendencia.Nenhuma, null, "outro");
    }

    /// <summary>A frase do motor com a primeira letra maiúscula, como a tela mostra.</summary>
    public static string Frase(string pendencia) =>
        string.IsNullOrEmpty(pendencia) ? string.Empty : char.ToUpperInvariant(pendencia[0]) + pendencia[1..];

    /// <summary>
    /// A lista da conferência viva: as pendências do motor (falta, com a porta) e, para cada grupo sem pendência, o ✓ com o fato
    /// conferido (carteirinha, profissional, preço, convênio e, quando o convênio exige, a autorização).
    /// </summary>
    public static IReadOnlyList<ItemDaConferencia> Itens(IReadOnlyList<string> pendencias, DateOnly? validadeDaCarteirinha, bool exigeAutorizacao)
    {
        ArgumentNullException.ThrowIfNull(pendencias);
        var faltas = pendencias.Select((t, i) => (Texto: t, Porta: Porta(t), Indice: i)).ToList();
        var grupos = faltas.Select(f => f.Porta.Grupo).ToHashSet();
        var itens = new List<ItemDaConferencia>();
        void Ok(string grupo, string texto)
        {
            if (!grupos.Contains(grupo)) itens.Add(new ItemDaConferencia(grupo, true, texto, PortaDaPendencia.Nenhuma, null));
        }

        Ok("carteirinha", validadeDaCarteirinha is { } v ? $"Carteirinha válida até {v:dd/MM/yyyy}" : "Carteirinha informada");
        Ok("profissional", "Profissional completo");
        Ok("preco", "Preço da tabela vigente");
        if (exigeAutorizacao) Ok("autorizacao", "Autorização com senha e data");
        foreach (var f in faltas) itens.Add(new ItemDaConferencia($"{f.Porta.Grupo}-{f.Indice}", false, Frase(f.Texto), f.Porta.Porta, f.Porta.Rotulo));
        Ok("convenio", "Convênio ativo");
        return itens;
    }
}
