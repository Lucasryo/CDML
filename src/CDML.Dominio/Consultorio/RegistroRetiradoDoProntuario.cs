using System.Globalization;
using System.Text;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Consultorio;

/// <summary>
/// v118 (A7 do "errei, e agora?", decisão em docs/decisoes/registro-no-paciente-errado.md): o registro clínico escrito no
/// paciente errado, lacrado. O prontuário não se apaga: o conteúdo inteiro (queixa, anamnese, sinais, evolução, CID, adendos, fichas
/// e exame por região) fica aqui, em texto, com quem retirou, quando e para onde foi copiado. Nenhuma tela de prontuário lê esta
/// tabela; ela existe para a auditoria e para a justiça.
/// </summary>
public sealed class RegistroRetiradoDoProntuario
{
    private RegistroRetiradoDoProntuario()
    {
        Conteudo = string.Empty;
        PorNome = string.Empty;
        Motivo = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid AtendimentoId { get; private set; }

    /// <summary>O paciente em que o registro foi lançado por engano.</summary>
    public Guid PacienteId { get; private set; }

    public string Conteudo { get; private set; }

    public string Motivo { get; private set; }

    /// <summary>O atendimento do paciente certo que recebeu a cópia; nulo quando não se copiou.</summary>
    public Guid? CopiadoParaAtendimentoId { get; private set; }

    public Guid? PorId { get; private set; }

    public string PorNome { get; private set; }

    public DateTimeOffset Em { get; private set; }

    /// <summary>Lacra o conteúdo ANTES de <see cref="AtendimentoClinico.MarcarNoPacienteErrado"/> limpar o atendimento.</summary>
    public static RegistroRetiradoDoProntuario Lacrar(AtendimentoClinico atendimento, string conteudo, string motivo, Guid? copiadoPara, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(autor);
        return new RegistroRetiradoDoProntuario
        {
            Id = Guid.NewGuid(), AtendimentoId = atendimento.Id, PacienteId = atendimento.PacienteId, Conteudo = conteudo, Motivo = motivo,
            CopiadoParaAtendimentoId = copiadoPara, PorId = autor.Id, PorNome = autor.Nome.Length > 200 ? autor.Nome[..200] : autor.Nome, Em = agora,
        };
    }

    /// <summary>O que vai para o paciente certo: a queixa, a anamnese, a evolução e os adendos, em texto, com o aviso de onde veio.</summary>
    public static string TextoDaCopia(AtendimentoClinico atendimento, IEnumerable<AdendoDaEvolucao> adendos)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        ArgumentNullException.ThrowIfNull(adendos);
        var t = new StringBuilder("Copiado do registro lançado por engano no prontuário de outro paciente:");
        if (atendimento.Queixa is { } q) t.Append("\nQueixa: ").Append(q);
        if (atendimento.Anamnese is { } an) t.Append("\nAnamnese: ").Append(an);
        if (atendimento.Evolucao is { } ev) t.Append("\n\n").Append(ev);
        foreach (var a in adendos.OrderBy(a => a.Em)) t.Append("\n\nAdendo (").Append(a.AutorNome).Append("): ").Append(a.Texto);
        return t.ToString();
    }

    /// <summary>O conteúdo inteiro, em texto, para lacrar: nada do que estava no prontuário se perde.</summary>
    public static string Montar(AtendimentoClinico atendimento, IEnumerable<AdendoDaEvolucao> adendos, IEnumerable<FichaPreenchida> fichas,
        IEnumerable<AchadoPorRegiao> achados, IEnumerable<AdendoAoExamePorRegiao> adendosDoExame)
    {
        ArgumentNullException.ThrowIfNull(atendimento);
        var c = CultureInfo.InvariantCulture;
        var t = new StringBuilder(TextoDaCopia(atendimento, adendos));
        if (atendimento.Cid is { } cid) t.Append("\n\nCID: ").Append(cid);
        var sinais = new[]
        {
            atendimento.PressaoSistolica is { } ps ? $"PA sistólica {ps}" : null, atendimento.PressaoDiastolica is { } pd ? $"PA diastólica {pd}" : null,
            atendimento.FrequenciaCardiaca is { } fc ? $"FC {fc}" : null, atendimento.Temperatura is { } te ? string.Create(c, $"Temperatura {te}") : null,
            atendimento.Saturacao is { } sa ? $"SpO2 {sa}" : null, atendimento.Peso is { } pe ? string.Create(c, $"Peso {pe}") : null,
            atendimento.Altura is { } al ? $"Altura {al}" : null,
        }.Where(x => x is not null).ToList();
        if (sinais.Count > 0) t.Append("\nSinais: ").AppendJoin("; ", sinais);
        foreach (var f in fichas ?? [])
        {
            t.Append("\n\nFicha ").Append(f.ModeloNome).Append(':');
            foreach (var r in f.Respostas.Where(r => !string.IsNullOrWhiteSpace(r.Valor))) t.Append("\n- ").Append(r.Rotulo).Append(": ").Append(r.Valor).Append(r.Unidade is { } u ? " " + u : null);
        }

        foreach (var a in achados ?? []) t.Append("\n\nExame (").Append(a.Regiao).Append("): ").Append(a.Achado).Append(a.Conduta is { } co ? " · Conduta: " + co : null);
        foreach (var a in adendosDoExame ?? []) t.Append("\n\nAdendo ao exame (").Append(a.Regiao).Append(", ").Append(a.RegistradoPorNome).Append("): ").Append(a.Achado)
            .Append(a.Conduta is { } co ? " · Conduta: " + co : null);
        return t.ToString();
    }
}
