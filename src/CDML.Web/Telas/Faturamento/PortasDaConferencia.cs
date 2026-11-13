using CDML.Aplicacao.Faturamento;

namespace CDML.Web.Telas.Faturamento;

/// <summary>A porta (botão) que resolve uma pendência no lugar (ux-texto-f1.md §1, "Pendências da conferência").</summary>
public enum PortaDaPendencia
{
    Nenhuma,
    TrocarConvenio,
    ReativarConvenio,
    CorrigirData,
    Carteirinha,
    Autorizacao,
    IncluirPreco,
    MudarParaSpSadt,
    TipoDaConsulta,
    TipoDeAtendimento,
    Profissional
}

/// <summary>
/// Um item da conferência viva: ok (✓ com o fato conferido) ou falta (a frase do motor e a porta). <see cref="Referencia"/> é a do
/// motor (o código TUSS do item sem preço).
/// </summary>
public sealed record ItemDaConferencia(string Chave, bool Ok, string Texto, PortaDaPendencia Porta, string? RotuloDaPorta, string? Codigo = null, string? Referencia = null);

/// <summary>
/// Liga a pendência estruturada do motor (<see cref="PendenciaDaGuia"/>: código e ação estáveis) à porta que a resolve, e completa
/// a lista com o que já está conferido. Não decide nada nem lê a frase: a lista do que falta é a do motor; aqui só se escolhe o
/// botão pelo <see cref="PendenciaDaGuia.Acao"/> (e pelo código, para o rótulo) e o texto do ✓.
/// </summary>
public static class PortasDaConferencia
{
    public static (PortaDaPendencia Porta, string? Rotulo, string Grupo) Porta(PendenciaDaGuia pendencia)
    {
        ArgumentNullException.ThrowIfNull(pendencia);
        return pendencia.Acao switch
        {
            AcoesDePendencia.ReativarConvenio => (PortaDaPendencia.ReativarConvenio, "Reativar o convênio", "convenio"),
            AcoesDePendencia.TrocarConvenio => (PortaDaPendencia.TrocarConvenio, "Trocar convênio", "convenio"),
            AcoesDePendencia.CorrigirData => (PortaDaPendencia.CorrigirData, "Corrigir data", "data"),
            AcoesDePendencia.CompletarCarteirinha => (PortaDaPendencia.Carteirinha, pendencia.Codigo == CodigosDePendencia.CarteirinhaVencida ? "Atualizar" : "Informar", "carteirinha"),
            AcoesDePendencia.InformarAutorizacao => (PortaDaPendencia.Autorizacao, pendencia.Codigo switch
            {
                CodigosDePendencia.AutorizacaoVencida => "Atualizar senha",
                CodigosDePendencia.DataDaAutorizacaoAusente => "Informar data",
                _ => "Informar senha e data"
            }, "autorizacao"),
            AcoesDePendencia.IncluirPreco => (PortaDaPendencia.IncluirPreco, "Incluir preço", "preco"),
            AcoesDePendencia.EscolherTipoDeConsulta => (PortaDaPendencia.TipoDaConsulta, null, "tipo"),
            AcoesDePendencia.EscolherTipoDeAtendimento => (PortaDaPendencia.TipoDeAtendimento, "Escolher", "tipo"),
            AcoesDePendencia.CompletarProfissional => (PortaDaPendencia.Profissional, "Completar profissional", "profissional"),
            AcoesDePendencia.RevisarItens when pendencia.Codigo == CodigosDePendencia.ConsultaComMaisDeUmItem => (PortaDaPendencia.MudarParaSpSadt, "Mudar para SP/SADT", "tipo"),
            _ => (PortaDaPendencia.Nenhuma, null, "outro")
        };
    }

    /// <summary>A frase do motor com a primeira letra maiúscula, como a tela mostra.</summary>
    public static string Frase(string pendencia) =>
        string.IsNullOrEmpty(pendencia) ? string.Empty : char.ToUpperInvariant(pendencia[0]) + pendencia[1..];

    /// <summary>
    /// A lista da conferência viva: as pendências do motor (falta, com a porta) e, para cada grupo sem pendência, o ✓ com o fato
    /// conferido (carteirinha, profissional, preço, convênio e, quando o convênio exige, a autorização).
    /// </summary>
    public static IReadOnlyList<ItemDaConferencia> Itens(IReadOnlyList<PendenciaDaGuia> pendencias, DateOnly? validadeDaCarteirinha, bool exigeAutorizacao)
    {
        ArgumentNullException.ThrowIfNull(pendencias);
        var faltas = pendencias.Select((p, i) => (Pendencia: p, Porta: Porta(p), Indice: i)).ToList();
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
        foreach (var f in faltas)
            itens.Add(new ItemDaConferencia($"{f.Pendencia.Codigo}-{f.Indice}", false, Frase(f.Pendencia.Texto), f.Porta.Porta, f.Porta.Rotulo, f.Pendencia.Codigo, f.Pendencia.Referencia));
        Ok("convenio", "Convênio ativo");
        return itens;
    }

    /// <summary>
    /// Para onde "Incluir preço" leva: a tabela do convênio em Convênios e preços. O código do procedimento vai em ?procedimento=
    /// (a tela de Convênios ainda não o lê: abre a tabela do convênio sem escolher o procedimento).
    /// </summary>
    public static string EnderecoDoPreco(Guid convenioId, string? codigoTuss) =>
        $"configuracao/convenios?convenio={convenioId}&aba=tabela{(string.IsNullOrWhiteSpace(codigoTuss) ? string.Empty : $"&procedimento={Uri.EscapeDataString(codigoTuss)}")}";

    /// <summary>A página do convênio, onde se reativa o convênio pausado.</summary>
    public static string EnderecoDoConvenio(Guid convenioId) => $"configuracao/convenios?convenio={convenioId}";
}
