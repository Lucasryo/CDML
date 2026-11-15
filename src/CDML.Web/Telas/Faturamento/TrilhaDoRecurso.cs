using CDML.Aplicacao.Faturamento;
using CDML.Dominio.Faturamento;
using CDML.Web.Design;

namespace CDML.Web.Telas.Faturamento;

/// <summary>
/// O recurso da glosa em passos, como a tela mostra (docs/decisoes/glosa-e-recurso.md): Glosa recebida → Recurso em preparo →
/// Enviado ao convênio → Resposta do convênio. Só tradução do que o motor devolveu (LinhaDeGlosa e o recurso dela). Nunca
/// "atual" (o único estado que gira): a etapa que é da clínica fica em "espera" com "Precisa de você"; a que é do convênio fica
/// pendente, com o detalhe dizendo que se espera a resposta. Nenhuma etapa diz "enviado" sem a pessoa ter registrado o envio.
/// </summary>
public static class TrilhaDoRecurso
{
    public static readonly IReadOnlyList<string> Etapas = ["Glosa recebida", "Recurso em preparo", "Enviado ao convênio", "Resposta do convênio"];

    /// <summary>Quantos passos já foram (0 a 4): a barra de passos da linha acende até aqui.</summary>
    public static int Feitos(LinhaDeGlosa l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l.Recurso?.Etapa switch
        {
            EtapaDoRecurso.EmPreparo => 2,
            EtapaDoRecurso.Enviado => 3,
            EtapaDoRecurso.Respondido => 4,
            _ => 1,
        };
    }

    /// <summary>A etapa em palavras, para a linha da lista.</summary>
    public static string EmPalavras(LinhaDeGlosa l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return l.Recurso switch
        {
            { Etapa: EtapaDoRecurso.Respondido, Resultado: { } r } => "Respondido: " + RecursoDeGlosa.EmTexto(r),
            { Etapa: EtapaDoRecurso.Enviado } => "Aguardando o convênio",
            { Etapa: EtapaDoRecurso.EmPreparo } => "Recurso em preparo",
            _ when l.Situacao == SituacaoDaGuia.Perda => "Dada como perda, sem recurso",
            _ => "Glosa recebida",
        };
    }

    public static EstadoTrilha Montar(LinhaDeGlosa l, bool podeAgir)
    {
        ArgumentNullException.ThrowIfNull(l);
        var r = l.Recurso;
        var precisa = podeAgir && l.EmRecurso ? TrilhaDaGuia.PrecisaDeVoce : null;
        var glosa = new EtapaDaTrilha("glosa", Etapas[0], EstadoDaEtapa.Feita,
            $"{Formato.Dinheiro(l.ValorGlosado)}{(l.RetornoEm is { } re ? $" · {re:dd/MM}" : string.Empty)}");

        EtapaDaTrilha preparo = r is null
            ? new("preparo", Etapas[1], l.EmRecurso ? EstadoDaEtapa.Espera : EstadoDaEtapa.Pendente,
                l.EmRecurso ? (l.PrazoDoRecurso is { } p ? $"até {p:dd/MM}" : "escreva a justificativa") : "sem recurso", l.EmRecurso ? precisa : null)
            : new("preparo", Etapas[1], EstadoDaEtapa.Feita, $"{r.PreparadoPor} · {r.PreparadoEm:dd/MM}");

        EtapaDaTrilha envio = r switch
        {
            { Etapa: EtapaDoRecurso.EmPreparo } when l.EmRecurso => new("envio", Etapas[2], EstadoDaEtapa.Espera, "recorra no portal e registre o protocolo", precisa),
            { EnviadoEm: { } e } => new("envio", Etapas[2], EstadoDaEtapa.Feita, $"{e:dd/MM} · protocolo {r.Protocolo}"),
            _ => new("envio", Etapas[2], EstadoDaEtapa.Pendente),
        };

        EtapaDaTrilha resposta = r switch
        {
            { Etapa: EtapaDoRecurso.Respondido, Resultado: { } res } => new("resposta", Etapas[3], EstadoDaEtapa.Feita,
                $"{RecursoDeGlosa.EmTexto(res)}{(r.ValorRecuperado > 0 ? $" · {Formato.Dinheiro(r.ValorRecuperado.Value)} de volta ao a receber" : string.Empty)}"),
            { Etapa: EtapaDoRecurso.Enviado } => new("resposta", Etapas[3], EstadoDaEtapa.Pendente, "aguardando o convênio"),
            _ => new("resposta", Etapas[3], EstadoDaEtapa.Pendente),
        };

        return new EstadoTrilha("Recurso", [glosa, preparo, envio, resposta], $"Nº {l.Numero}");
    }
}
