using System.Globalization;
using System.Text;

namespace CDML.Aplicacao.Implantacao.Amplimed;

/// <summary>A contagem de uma entidade: o que se leu de lá, o que entrou, o que já estava (rodada anterior) e o que foi recusado.</summary>
public sealed class ContagemDaEntidade
{
    public int Lidos { get; set; }
    public int Importados { get; set; }
    public int JaImportados { get; set; }
    public int Recusados { get; set; }
}

/// <summary>Uma linha de lá que não entrou (ou entrou com ressalva): a tabela, o id de lá e o motivo. NUNCA nome nem documento.</summary>
public sealed record OcorrenciaDaImportacao(string Tabela, string IdDeOrigem, string Motivo);

/// <summary>
/// O relatório da importação (dono, 23/11/2026): as contagens por entidade, o que foi recusado e o motivo, as ressalvas (entrou,
/// mas com algo a conferir), o que ficou de fora de propósito e o que existe no financeiro de lá. Só ids de lá e motivos: nenhum
/// nome, CPF, e-mail ou telefone (os motivos passam por <see cref="RegrasDaAmplimed.Redigir"/>).
/// </summary>
public sealed class RelatorioDaImportacao
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public bool Ensaio { get; set; }

    public DateTimeOffset Inicio { get; set; }

    public DateTimeOffset Fim { get; set; }

    /// <summary>Por entidade daqui ("Pacientes", "Agendamentos"...), na ordem em que a importação passa.</summary>
    public SortedDictionary<int, (string Entidade, ContagemDaEntidade Contagem)> Entidades { get; } = [];

    public List<OcorrenciaDaImportacao> Recusas { get; } = [];

    /// <summary>As quebras das contagens (agendamentos por situação, documentos por tipo, adendos, profissionais), na ordem do grupo.</summary>
    public List<(string Grupo, string Item, int Quantidade)> Quebras { get; } = [];

    public List<OcorrenciaDaImportacao> Ressalvas { get; } = [];

    /// <summary>O que ficou de fora de propósito e por quê ("pacsimg: as imagens não vieram").</summary>
    public List<string> DeFora { get; } = [];

    /// <summary>As tabelas do financeiro de lá e quantas linhas têm (nada disso foi importado).</summary>
    public List<string> Financeiro { get; } = [];

    /// <summary>Os profissionais que entraram incompletos (sem conselho ou número): o codu de lá, para o dono completar.</summary>
    public List<string> ProfissionaisACompletar { get; } = [];

    public ContagemDaEntidade De(int ordem, string entidade)
    {
        if (!Entidades.TryGetValue(ordem, out var e))
        {
            e = (entidade, new ContagemDaEntidade());
            Entidades[ordem] = e;
        }

        return e.Contagem;
    }

    public void Recusar(ContagemDaEntidade contagem, string tabela, string? id, string motivo)
    {
        ArgumentNullException.ThrowIfNull(contagem);
        contagem.Recusados++;
        Recusas.Add(new OcorrenciaDaImportacao(tabela, id ?? "?", motivo));
    }

    public void Ressalvar(string tabela, string? id, string motivo) => Ressalvas.Add(new OcorrenciaDaImportacao(tabela, id ?? "?", motivo));

    /// <summary>O relatório em Markdown, para o arquivo de --relatorio.</summary>
    public string ParaTexto()
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# Importação da Amplimed — {(Ensaio ? "ENSAIO (nada foi gravado)" : "GRAVADA")}");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Início {Inicio.ToString("dd/MM/yyyy HH:mm:ss zzz", PtBr)} · fim {Fim.ToString("dd/MM/yyyy HH:mm:ss zzz", PtBr)}");
        sb.AppendLine();
        sb.AppendLine("Este relatório só leva o id de lá e o motivo: nenhum nome, CPF, e-mail ou telefone.");
        sb.AppendLine();
        sb.AppendLine("## Contagens");
        sb.AppendLine();
        sb.AppendLine("| Entidade | Lidos | Importados | Já estavam | Recusados |");
        sb.AppendLine("|---|---:|---:|---:|---:|");
        foreach (var (_, (nome, c)) in Entidades)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {nome} | {c.Lidos} | {c.Importados} | {c.JaImportados} | {c.Recusados} |");
        }

        if (Quebras.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Quebras");
            sb.AppendLine();
            sb.AppendLine("| Grupo | Item | Quantidade |");
            sb.AppendLine("|---|---|---:|");
            foreach (var (grupo, item, quantidade) in Quebras)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"| {grupo} | {item} | {quantidade} |");
            }
        }

        Secao(sb, "Recusados (não entraram)", Recusas);
        Secao(sb, "Ressalvas (entraram; confira)", Ressalvas);
        if (ProfissionaisACompletar.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Profissionais a completar em Cadastros");
            sb.AppendLine();
            sb.AppendLine("Entraram DESATIVADOS, com \"A INFORMAR\" no conselho, no número, na UF ou no CBO. Complete e ative em Configuração > Profissionais da clínica.");
            sb.AppendLine();
            foreach (var p in ProfissionaisACompletar)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"- usuarios.codu {p}");
            }
        }

        Lista(sb, "Fora da importação (de propósito)", DeFora);
        Lista(sb, "Financeiro de lá (NÃO importado)", Financeiro);
        return sb.ToString();
    }

    private static void Secao(StringBuilder sb, string titulo, List<OcorrenciaDaImportacao> itens)
    {
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"## {titulo}: {itens.Count}");
        if (itens.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        foreach (var g in itens.GroupBy(i => (i.Tabela, i.Motivo)).OrderBy(g => g.Key.Tabela, StringComparer.Ordinal).ThenByDescending(g => g.Count()))
        {
            var ids = g.Select(i => i.IdDeOrigem).ToList();
            var lista = string.Join(", ", ids.Take(200)) + (ids.Count > 200 ? $" (e mais {ids.Count - 200})" : string.Empty);
            sb.AppendLine(CultureInfo.InvariantCulture, $"- **{g.Key.Tabela}** · {g.Key.Motivo} · {ids.Count} · ids: {lista}");
        }
    }

    private static void Lista(StringBuilder sb, string titulo, List<string> itens)
    {
        if (itens.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"## {titulo}");
        sb.AppendLine();
        foreach (var i in itens)
        {
            sb.AppendLine(CultureInfo.InvariantCulture, $"- {i}");
        }
    }

    /// <summary>Uma linha para a trilha e para a tela ("Pacientes 3.870 (recusados 2) · ...").</summary>
    public string Resumo() =>
        string.Join(" · ", Entidades.Values.Select(e => $"{e.Entidade} {e.Contagem.Importados}" +
            (e.Contagem.JaImportados > 0 ? $" (já estavam {e.Contagem.JaImportados})" : string.Empty) +
            (e.Contagem.Recusados > 0 ? $" (recusados {e.Contagem.Recusados})" : string.Empty)));
}
