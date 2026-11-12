using System.Globalization;
using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// Pacote do mês para o contador: CSV (UTF-8 com BOM, separador ";" e vírgula decimal, que o
/// Excel em português abre direto) de lançamentos, títulos da competência, títulos em aberto no
/// último dia do mês e plano de contas, mais os comprovantes anexados, num ZIP.
/// </summary>
public sealed class ServicoDoPacoteDoContador(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos armazenamento)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDoPacoteDoContador
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public Task<Resultado<ArquivoGerado>> GerarAsync(int ano, int mes, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Exportar, async () =>
        {
            if (mes is < 1 or > 12)
            {
                throw new RegraVioladaException("Mês inválido.", "mes");
            }

            var inicio = new DateOnly(ano, mes, 1);
            var fim = inicio.AddMonths(1).AddDays(-1);
            var sufixo = inicio.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var contas = (await Dados.ListarAsync(Dados.Ler<ContaFinanceira>(), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
            var plano = await Dados.ListarAsync(Dados.Ler<Categoria>(), ct).ConfigureAwait(false);
            var categorias = plano.ToDictionary(c => c.Id, c => $"{c.Codigo} {c.Nome}");
            var contrapartes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Select(c => new { c.Id, c.Nome, c.Documento }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
            var formas = (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>(), ct).ConfigureAwait(false)).ToDictionary(f => f.Id, f => f.Nome);

            var movimentos = await Dados.ListarAsync(Dados.Ler<Movimento>().Where(m => m.Data >= inicio && m.Data <= fim).OrderBy(m => m.Data).ThenBy(m => m.RegistradoEm), ct).ConfigureAwait(false);
            var titulosDosMovimentos = movimentos.Where(m => m.TituloId is not null).Select(m => m.TituloId!.Value).Distinct().ToList();
            var titulosDoMes = await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => t.Competencia == inicio || titulosDosMovimentos.Contains(t.Id)), ct).ConfigureAwait(false);
            var porTitulo = titulosDoMes.ToDictionary(t => t.Id);

            var lancamentos = new StringBuilder();
            Linha(lancamentos, "Data", "Conta", "Tipo", "Descrição", "Contraparte", "Documento da contraparte", "Categoria", "Documento", "Valor", "Principal", "Juros", "Multa", "Desconto", "Estorno de", "Conciliado", "Registrado por", "Registrado em", "Id");
            foreach (var m in movimentos)
            {
                var t = m.TituloId is { } tid ? porTitulo.GetValueOrDefault(tid) : null;
                var cp = m.ContraparteId is { } cid ? contrapartes.GetValueOrDefault(cid) : null;
                var categoria = t is not null ? categorias.GetValueOrDefault(t.CategoriaId) : m.CategoriaId is { } c ? categorias.GetValueOrDefault(c) : null;
                Linha(lancamentos, D(m.Data), contas.GetValueOrDefault(m.ContaFinanceiraId), m.Tipo.ToString(), m.Descricao, cp?.Nome, cp?.Documento, categoria, t?.Documento,
                    V(m.Valor), V(m.ValorPrincipal), V(m.Juros), V(m.Multa), V(m.Desconto), m.EstornoDeId?.ToString(), m.LinhaDoExtratoId is null ? "não" : "sim", m.RegistradoPorNome,
                    m.RegistradoEm.ToString("dd/MM/yyyy HH:mm", PtBr), m.Id.ToString());
            }

            var titulos = new StringBuilder();
            Linha(titulos, "Natureza", "Competência", "Contraparte", "Documento da contraparte", "Descrição", "Documento", "Categoria", "Parcela", "Vencimento", "Valor", "Baixado", "Saldo", "Situação", "Id do título");
            foreach (var t in titulosDoMes.Where(t => t.Competencia == inicio).OrderBy(t => t.Natureza).ThenBy(t => t.Descricao))
            {
                var cp = contrapartes.GetValueOrDefault(t.ContraparteId);
                foreach (var p in t.Parcelas.OrderBy(p => p.Numero))
                {
                    Linha(titulos, t.Natureza == NaturezaDoTitulo.Receber ? "A receber" : "A pagar", inicio.ToString("MM/yyyy", PtBr), cp?.Nome, cp?.Documento, t.Descricao, t.Documento,
                        categorias.GetValueOrDefault(t.CategoriaId), $"{p.Numero}/{t.Parcelas.Count}", D(p.Vencimento), V(p.Valor), V(p.ValorBaixado), V(t.Cancelado ? 0 : p.Saldo),
                        t.Cancelado ? "Cancelado" : p.Saldo <= 0 ? "Quitado" : p.ValorBaixado > 0 ? "Em parte" : "Em aberto", t.Id.ToString());
                }
            }

            // Em aberto no último dia do mês: valor menos o principal baixado até aquela data.
            var emAberto = new StringBuilder();
            Linha(emAberto, "Natureza", "Contraparte", "Documento da contraparte", "Descrição", "Categoria", "Parcela", "Vencimento", "Valor", $"Saldo em {D(fim)}", "Dias de atraso");
            var abertas = await Dados.ListarAsync(
                BaseDeLeitura.Parcelas(Dados).Where(p => !p.Cancelado && p.Competencia <= fim)
                    .Select(p => new { P = p, BaixadoAte = Dados.Ler<Movimento>().Where(m => m.ParcelaId == p.ParcelaId && m.Data <= fim).Sum(m => (decimal?)m.ValorPrincipal) ?? 0m })
                    .Where(x => x.P.Valor - x.BaixadoAte > 0)
                    .OrderBy(x => x.P.Natureza).ThenBy(x => x.P.Vencimento), ct).ConfigureAwait(false);
            foreach (var x in abertas)
            {
                var cp = contrapartes.GetValueOrDefault(x.P.ContraparteId);
                Linha(emAberto, x.P.Natureza == NaturezaDoTitulo.Receber ? "A receber" : "A pagar", x.P.Contraparte, cp?.Documento, x.P.Descricao, x.P.Categoria, $"{x.P.Numero}/{x.P.Total}",
                    D(x.P.Vencimento), V(x.P.Valor), V(x.P.Valor - x.BaixadoAte), Math.Max(0, fim.DayNumber - x.P.Vencimento.DayNumber).ToString(CultureInfo.InvariantCulture));
            }

            var planoCsv = new StringBuilder();
            Linha(planoCsv, "Código", "Nome", "Natureza", "Grupo", "Recebe lançamento", "Ativa");
            foreach (var c in plano.OrderBy(c => string.Join('.', c.Codigo.Split('.').Select(p => p.PadLeft(6, '0'))), StringComparer.Ordinal))
            {
                Linha(planoCsv, c.Codigo, c.Nome, c.Natureza == NaturezaDaCategoria.Receita ? "Receita" : "Despesa", c.PaiId is { } pai ? categorias.GetValueOrDefault(pai) : null,
                    c.AceitaLancamento ? "sim" : "não", c.Ativa ? "sim" : "não");
            }

            var donos = movimentos.Select(m => m.Id).Concat(titulosDoMes.Select(t => t.Id)).ToList();
            var anexos = await Dados.ListarAsync(Dados.Ler<Anexo>().Where(a => donos.Contains(a.DonoId) && (a.Dono == DonoDoAnexo.Titulo || a.Dono == DonoDoAnexo.Movimento)).OrderBy(a => a.AnexadoEm), ct).ConfigureAwait(false);

            using var memoria = new MemoryStream();
            var faltando = new List<string>();
            using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                Escrever(zip, $"lancamentos-{sufixo}.csv", lancamentos.ToString());
                Escrever(zip, $"titulos-competencia-{sufixo}.csv", titulos.ToString());
                Escrever(zip, $"titulos-em-aberto-{fim:yyyy-MM-dd}.csv", emAberto.ToString());
                Escrever(zip, "plano-de-contas.csv", planoCsv.ToString());
                var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var a in anexos)
                {
                    var stream = await armazenamento.AbrirAsync(a.Chave, ct).ConfigureAwait(false);
                    if (stream is null)
                    {
                        faltando.Add(a.NomeOriginal);
                        continue;
                    }

                    await using (stream.ConfigureAwait(false))
                    {
                        var nome = NomeUnico(nomes, $"comprovantes/{a.AnexadoEm:yyyy-MM-dd}-{Limpo(a.NomeOriginal)}");
                        var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
                        await using var destino = entrada.Open();
                        await stream.CopyToAsync(destino, ct).ConfigureAwait(false);
                    }
                }

                Escrever(zip, "LEIA-ME.txt",
                    $"Pacote do contador · {GuardiaoDoPeriodo.NomeDoMes(ano, mes)}\r\nGerado em {Agora:dd/MM/yyyy HH:mm} por {Autor.Nome}.\r\n\r\n" +
                    "lancamentos: movimentos em conta do mês (pela data do dinheiro). Estorno aparece como linha própria, com valor inverso e o Id do original.\r\n" +
                    "titulos-competencia: contas a receber e a pagar cuja competência é o mês (base do resultado).\r\n" +
                    "titulos-em-aberto: saldo de cada parcela no último dia do mês.\r\n" +
                    "plano-de-contas: categorias usadas na classificação.\r\n" +
                    "comprovantes: arquivos anexados aos lançamentos do mês.\r\n" +
                    $"Mês {(await Dados.ExisteAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.Ano == ano && f.Mes == mes && f.ReabertoEm == null), ct).ConfigureAwait(false) ? "FECHADO: os valores não mudam mais." : "ABERTO: os valores ainda podem mudar até o fechamento.")}\r\n" +
                    (faltando.Count > 0 ? $"\r\nComprovantes não encontrados no armazenamento: {string.Join(", ", faltando)}\r\n" : string.Empty));
            }

            Auditar("pacote.gerado", "PacoteDoContador", null, $"Pacote do contador de {GuardiaoDoPeriodo.NomeDoMes(ano, mes)}: {Plural.Contagem(movimentos.Count, "lançamento", "lançamentos")}, {Plural.Contagem(anexos.Count - faltando.Count, "comprovante", "comprovantes")}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ArquivoGerado($"pacote-do-contador-{sufixo}.zip", "application/zip", memoria.ToArray());
        }, ct);

    private static void Escrever(ZipArchive zip, string nome, string conteudo)
    {
        var entrada = zip.CreateEntry(nome, CompressionLevel.Optimal);
        using var s = entrada.Open();
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(conteudo)).ToArray();
        s.Write(bytes);
    }

    private static void Linha(StringBuilder sb, params string?[] campos) =>
        sb.Append(string.Join(';', campos.Select(Celula))).Append("\r\n");

    private static string Celula(string? valor)
    {
        if (string.IsNullOrEmpty(valor))
        {
            return string.Empty;
        }

        // Proteção contra fórmula em planilha (texto que começa com = + - @ vira texto).
        if (valor[0] is '=' or '+' or '@' || (valor[0] == '-' && !decimal.TryParse(valor, NumberStyles.Number, PtBr, out _)))
        {
            valor = "'" + valor;
        }

        return valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;
    }

    private static string D(DateOnly d) => d.ToString("dd/MM/yyyy", PtBr);

    private static string V(decimal v) => v.ToString("0.00", PtBr);

    private static string Limpo(string nome) => new(Path.GetFileName(nome).Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_').ToArray());

    private static string NomeUnico(HashSet<string> usados, string nome)
    {
        var candidato = nome;
        for (var i = 2; !usados.Add(candidato); i++)
        {
            candidato = Path.ChangeExtension(nome, null) + $"-{i}" + Path.GetExtension(nome);
        }

        return candidato;
    }
}
