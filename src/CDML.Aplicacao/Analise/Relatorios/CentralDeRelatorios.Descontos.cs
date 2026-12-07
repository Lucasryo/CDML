using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Analise.Relatorios;

/// <summary>
/// v117 (TOP 5, item 2): "Descontos e ajustes" do período, para o dono e o gerente. Só leitura. Junta o que mexeu no preço:
/// o desconto do balcão, o valor cobrado fora da tabela e o ajuste no valor de uma conta (Ajustar valor, troca, glosa...).
/// Diz quem fez, quanto, para quem e por quê. Recebimento devolvido por inteiro não entra (o desconto dele não valeu).
/// </summary>
public sealed partial class CentralDeRelatorios
{
    /// <summary>Uma linha da lista: um desconto, um fora da tabela ou um ajuste. <see cref="Diferenca"/> negativa = cobrou menos.</summary>
    internal sealed record LinhaDoDesconto(DateOnly Data, string Tipo, string Quem, string ParaQuem, string? Referente, decimal? Tabela, decimal? Cobrado,
        decimal Diferenca, string? Motivo);

    private async Task<Montado> DescontosEAjustesAsync(PedidoDeRelatorio p, CancellationToken ct)
    {
        var recebimentos = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>()
            .Where(r => r.Data >= p.Inicio && r.Data <= p.Fim && r.EstornadoEm == null && (r.Desconto > 0 || r.ValorDaTabela == null || r.ValorDaTabela != r.Valor))
            .Select(r => new { r.Data, r.PacienteId, r.Referente, r.ValorDaTabela, r.Valor, r.Desconto, r.Motivo, r.RecebidoPorNome }), ct).ConfigureAwait(false);
        var ajustes = await Dados.ListarAsync(Dados.Ler<AjusteDeValorDoTitulo>()
            .Where(a => a.Data >= p.Inicio && a.Data <= p.Fim && a.Origem != OrigemDoBalcao)
            .Join(Dados.Ler<Titulo>(), a => a.TituloId, t => t.Id, (a, t) => new { a.Data, a.Valor, a.Origem, a.Motivo, a.FeitoPorNome, t.ContraparteId, t.Descricao }), ct)
            .ConfigureAwait(false);
        var nomes = await NomesDosPacientesAsync(recebimentos.Select(r => r.PacienteId).Concat(ajustes.Select(a => a.ContraparteId)), ct).ConfigureAwait(false);

        var linhas = new List<LinhaDoDesconto>();
        foreach (var r in recebimentos)
        {
            var paciente = nomes.GetValueOrDefault(r.PacienteId, "Paciente");
            if (r.ValorDaTabela is null)
            {
                linhas.Add(new LinhaDoDesconto(r.Data, TipoSemPreco, Nome(r.RecebidoPorNome), paciente, r.Referente, null, r.Valor, 0m, r.Motivo));
            }
            else if (r.ValorDaTabela != r.Valor)
            {
                linhas.Add(new LinhaDoDesconto(r.Data, TipoForaDaTabela, Nome(r.RecebidoPorNome), paciente, r.Referente, r.ValorDaTabela, r.Valor,
                    r.Valor - r.ValorDaTabela.Value, r.Motivo));
            }

            if (r.Desconto > 0)
            {
                linhas.Add(new LinhaDoDesconto(r.Data, TipoDesconto, Nome(r.RecebidoPorNome), paciente, r.Referente, r.Valor, r.Valor - r.Desconto, -r.Desconto, r.Motivo));
            }
        }

        linhas.AddRange(ajustes.Select(a => new LinhaDoDesconto(a.Data, $"Ajuste: {a.Origem}", Nome(a.FeitoPorNome), nomes.GetValueOrDefault(a.ContraparteId, "Sem nome"),
            a.Descricao, null, null, a.Valor, a.Motivo)));
        var (numeros, tabelas, avisos) = MontarDescontos(linhas);
        return new Montado(numeros, tabelas, avisos);
    }

    internal const string TipoDesconto = "Desconto";
    internal const string TipoForaDaTabela = "Fora da tabela";
    internal const string TipoSemPreco = "Sem preço na tabela";

    /// <summary>
    /// A origem do ajuste que o balcão grava na conta prevista quando cobra fora da tabela (ServicoDoBalcao, "Balcão"). O mesmo fato
    /// já vem do recebimento como "Fora da tabela": contar os dois o dobraria (revisão da Clínica, v117).
    /// </summary>
    internal const string OrigemDoBalcao = "Balcão";

    private static bool EhAjuste(LinhaDoDesconto l) => l.Tipo is not (TipoDesconto or TipoForaDaTabela or TipoSemPreco);

    private static string Nome(string? nome) => string.IsNullOrWhiteSpace(nome) ? "Sem nome" : nome.Trim();

    /// <summary>A conta do relatório, sem banco: os números de cima, por pessoa e a lista (do mais recente ao mais antigo).</summary>
    internal static (IReadOnlyList<NumeroDoRelatorio> Numeros, IReadOnlyList<TabelaDoRelatorio> Tabelas, IReadOnlyList<string> Avisos) MontarDescontos(IReadOnlyList<LinhaDoDesconto> linhas)
    {
        var descontos = linhas.Where(l => l.Tipo == TipoDesconto).ToList();
        var fora = linhas.Where(l => l.Tipo == TipoForaDaTabela).ToList();
        var ajustes = linhas.Where(EhAjuste).ToList();
        var semPreco = linhas.Count(l => l.Tipo == TipoSemPreco);
        var numeros = new List<NumeroDoRelatorio>
        {
            new("Descontos dados", -descontos.Sum(l => l.Diferenca), TipoDaColuna.Dinheiro, Vezes(descontos.Count)),
            new("Fora da tabela", fora.Sum(l => l.Diferenca), TipoDaColuna.Dinheiro, $"{Vezes(fora.Count)}; negativo = cobrou menos que a tabela"),
            new("Ajustes no valor", ajustes.Sum(l => l.Diferenca), TipoDaColuna.Dinheiro, $"{Vezes(ajustes.Count)}; negativo = a conta diminuiu"),
        };
        if (semPreco > 0)
        {
            numeros.Add(new("Sem preço na tabela", semPreco, TipoDaColuna.Inteiro, "recebimentos de atendimento sem preço cadastrado: o valor foi digitado"));
        }


        var porPessoa = linhas.GroupBy(l => l.Quem)
            .Select(g => (Quem: g.Key, D: g.Where(l => l.Tipo == TipoDesconto).ToList(), F: g.Where(l => l.Tipo == TipoForaDaTabela).ToList(),
                A: g.Where(EhAjuste).ToList()))
            .Where(x => x.D.Count + x.F.Count + x.A.Count > 0)
            .OrderByDescending(x => x.D.Count + x.F.Count + x.A.Count).ThenBy(x => x.Quem, StringComparer.Create(PtBr, true))
            .Select(x => Linha(x.Quem, x.D.Count, -x.D.Sum(l => l.Diferenca), x.F.Count, x.F.Sum(l => l.Diferenca), x.A.Count, x.A.Sum(l => l.Diferenca)))
            .Cast<IReadOnlyList<object?>>().ToList();
        var colunasPessoa = Colunas(("Quem lançou", TipoDaColuna.Texto), ("Descontos", TipoDaColuna.Inteiro), ("Valor dos descontos", TipoDaColuna.Dinheiro),
            ("Fora da tabela", TipoDaColuna.Inteiro), ("Diferença da tabela", TipoDaColuna.Dinheiro), ("Ajustes", TipoDaColuna.Inteiro), ("Valor dos ajustes", TipoDaColuna.Dinheiro));
        var totalPessoa = Linha("Total", descontos.Count, -descontos.Sum(l => l.Diferenca), fora.Count, fora.Sum(l => l.Diferenca), ajustes.Count, ajustes.Sum(l => l.Diferenca));

        var lista = linhas.OrderByDescending(l => l.Data).ThenBy(l => l.ParaQuem, StringComparer.Create(PtBr, true))
            .Select(l => Linha(l.Data, l.Tipo, l.ParaQuem, l.Referente, l.Tabela, l.Cobrado, l.Diferenca, l.Quem, string.IsNullOrWhiteSpace(l.Motivo) ? "Sem motivo" : l.Motivo))
            .Cast<IReadOnlyList<object?>>().ToList();
        var colunasLista = Colunas(("Dia", TipoDaColuna.Data), ("O quê", TipoDaColuna.Texto), ("Paciente ou convênio", TipoDaColuna.Texto), ("Atendimento", TipoDaColuna.Texto),
            ("Tabela", TipoDaColuna.Dinheiro), ("Cobrado", TipoDaColuna.Dinheiro), ("Diferença", TipoDaColuna.Dinheiro), ("Quem lançou", TipoDaColuna.Texto), ("Motivo", TipoDaColuna.Texto));

        var tabelas = new List<TabelaDoRelatorio>
        {
            new("Por pessoa", colunasPessoa, porPessoa, porPessoa.Count > 0 ? totalPessoa : null, "Ninguém deu desconto nem ajustou valor no período."),
            new("Um a um", colunasLista, lista, null, "Nenhum desconto, valor fora da tabela ou ajuste no período."),
        };
        IReadOnlyList<string> avisos =
        [
            "Desconto e fora da tabela vêm dos recebimentos do balcão; recebimento devolvido por inteiro não entra.",
            "Ajuste é a mudança no valor de uma conta (Ajustar valor, troca de atendimento ou de forma, glosa, recurso), com a origem ao lado.",
        ];
        return (numeros, tabelas, avisos);

        static string Vezes(int n) => n == 1 ? "1 vez" : $"{n} vezes";
    }
}
