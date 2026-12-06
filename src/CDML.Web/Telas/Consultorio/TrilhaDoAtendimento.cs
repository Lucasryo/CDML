using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Design;

namespace CDML.Web.Telas.Consultorio;

/// <summary>
/// A Trilha viva do atendimento (direção v7 §c): Chegou · Chamado · Em atendimento · Evolução · Documentos · Finalizado.
/// "Em atendimento" é a única etapa atual (gira e conta o tempo desde o início); a evolução escrita e os documentos emitidos
/// acendem as etapas seguintes; finalizar acende tudo. Só monta: o que vale é o que o núcleo devolveu.
/// </summary>
public static class TrilhaDoAtendimento
{
    public static EstadoTrilha De(AtendimentoNaTela a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var fim = a.Finalizado;
        var chamado = a.ChamadoEm is { } c
            ? new EtapaDaTrilha("chamado", "Chamado", EstadoDaEtapa.Feita, Formato.Hora(c))
            : new EtapaDaTrilha("chamado", "Chamado", EstadoDaEtapa.Feita, "entrou sem chamada");
        var atendendo = fim
            ? new EtapaDaTrilha("atendimento", "Em atendimento", EstadoDaEtapa.Feita, Duracao(a))
            : new EtapaDaTrilha("atendimento", "Em atendimento", EstadoDaEtapa.Atual, a.IniciadoEm is { } i ? $"desde {Formato.Hora(i)}" : null, InicioDaEtapa: a.IniciadoEm);
        var escrita = !string.IsNullOrWhiteSpace(a.Evolucao);
        var evolucao = new EtapaDaTrilha("evolucao", "Evolução", escrita ? EstadoDaEtapa.Feita : EstadoDaEtapa.Pendente,
            escrita ? (a.EvolucaoAlteradaEm is { } e ? $"salva {Formato.Hora(e)}" : "escrita") : "a escrever");
        var documentos = Documentos(a);
        var docs = new EtapaDaTrilha("documentos", "Documentos", documentos.Count > 0 ? EstadoDaEtapa.Feita : EstadoDaEtapa.Pendente,
            documentos.Count > 0 ? string.Join(" · ", documentos) : "receita, atestado, exame", Subs: null);
        var final = fim
            ? new EtapaDaTrilha("finalizado", "Finalizado", EstadoDaEtapa.Feita, a.FinalizadoEm is { } f ? Formato.Hora(f) : null)
            : new EtapaDaTrilha("finalizado", "Finalizado", EstadoDaEtapa.Pendente, a.Particular ? "o que faltar se recebe na saída" : "a guia vai ao faturamento");
        return new EstadoTrilha("Este atendimento", [new("chegou", "Chegou", EstadoDaEtapa.Feita), chamado, atendendo, evolucao, docs, final],
            $"{a.Tipo} · {(a.Particular ? a.Convenio ?? "Particular" : a.Convenio)}");
    }

    private static List<string> Documentos(AtendimentoNaTela a)
    {
        var d = new List<string>();
        if (a.Prescricoes.Count > 0) d.Add(a.Prescricoes.Count == 1 ? "1 receita" : $"{a.Prescricoes.Count} receitas");
        if (a.Atestados.Count > 0) d.Add(a.Atestados.Count == 1 ? "1 atestado" : $"{a.Atestados.Count} atestados");
        if (a.Exames.Count > 0) d.Add(a.Exames.Count == 1 ? "1 exame" : $"{a.Exames.Count} exames");
        if (a.Anexos.Count > 0) d.Add(a.Anexos.Count == 1 ? "1 arquivo" : $"{a.Anexos.Count} arquivos");
        return d;
    }

    private static string? Duracao(AtendimentoNaTela a) =>
        a.IniciadoEm is { } i && a.FinalizadoEm is { } f ? $"{Math.Max(1, (int)(f - i).TotalMinutes)} min" : null;
}
