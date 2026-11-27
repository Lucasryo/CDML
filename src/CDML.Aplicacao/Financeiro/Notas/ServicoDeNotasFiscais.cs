using System.Globalization;
using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Financeiro.Notas;

/// <summary>
/// Importar e exportar notas fiscais (rodada v84). Uma regra num lugar só: a <see cref="LeitorDeNotaFiscal"/> lê; a prévia decide o que
/// cada nota vira; a importação grava cada nota inteira (contraparte, conta, anexos, nota) ou nada dela. A chave da nota é única no banco.
/// </summary>
public sealed class ServicoDeNotasFiscais(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos armazenamento)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeNotasFiscais
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Uma nota da prévia com o que a importação precisa: o XML e o PDF crus, a nota lida do XML ou, só com o PDF, o que o PDF deu
    /// (<paramref name="DoPdf"/>); <paramref name="RegistroDoPdf"/> é a nota que entrou só pelo PDF e que este XML completa.
    /// </summary>
    private sealed record ItemDaPrevia(NotaNaPrevia Nota, NotaLida? Lida, ArquivoDoLote? Xml, ArquivoDoLote? Pdf, NotaDoPdf? DoPdf = null,
        string? ChaveDoPdf = null, Guid? RegistroDoPdf = null, string Clinica = "");

    /// <summary>O que a gravação precisa, venha do XML ou do PDF (com o que a pessoa conferiu na prévia).</summary>
    private sealed record NotaParaGravar(TipoDaNotaImportada Tipo, DirecaoDaNotaImportada Direcao, string Chave, string Numero, string? Serie, DateOnly Emissao,
        decimal Valor, string EmitenteDocumento, string EmitenteNome, string? DestinatarioDocumento, string? DestinatarioNome, string? ContraparteDocumento,
        string ContraparteNome, Guid? ContraparteId, IReadOnlyList<DuplicataDaNota> Parcelas, Guid? CategoriaId, Guid? LigarA, bool SoPdf);

    public Task<Resultado<PreviaDaImportacao>> PreverAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var (itens, avisos) = await MontarAsync(arquivos, ct).ConfigureAwait(false);
            var notas = itens.Select(i => i.Nota).ToList();
            return new PreviaDaImportacao(notas, notas.Count(n => n.Entra), notas.Count(n => !n.Entra), avisos);
        }, ct);

    public Task<Resultado<ResultadoDaImportacao>> ImportarAsync(IReadOnlyList<ArquivoEnviado> arquivos, IReadOnlyList<EscolhaDaNota>? escolhas = null,
        CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Lancar, async () =>
        {
            var (itens, _) = await MontarAsync(arquivos, ct).ConfigureAwait(false);
            var porChave = (escolhas ?? []).GroupBy(e => e.Chave, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
            var importadas = new List<NotaImportada>();
            var recusadas = new List<NotaRecusada>();
            var ignoradas = 0;
            foreach (var item in itens)
            {
                var escolha = porChave.GetValueOrDefault(item.Nota.Referencia);
                if (!item.Nota.Entra || (item.Lida is null && item.DoPdf is null) || escolha is { Importar: false })
                {
                    ignoradas++;
                    continue;
                }

                try
                {
                    importadas.Add(item.RegistroDoPdf is { } registro
                        ? await CompletarComXmlAsync(item, registro, ct).ConfigureAwait(false)
                        : await GravarAsync(item, escolha, ct).ConfigureAwait(false));
                }
                catch (RegraVioladaException e)
                {
                    Dados.Descartar();
                    recusadas.Add(new NotaRecusada(item.Nota.Referencia, e.Message));
                }
                catch (RegistroRepetidoException)
                {
                    // Outra pessoa importou a mesma nota no mesmo instante: a chave única recusou a segunda.
                    Dados.Descartar();
                    ignoradas++;
                }
            }

            return new ResultadoDaImportacao(importadas, ignoradas, recusadas);
        }, ct);

    public async Task<IReadOnlyList<NotaDaConta>> DaContaAsync(Guid tituloId, CancellationToken ct = default)
    {
        ExigirVer();
        var notas = await Dados.ListarAsync(Dados.Ler<NotaFiscalImportada>().Where(n => n.TituloId == tituloId).OrderBy(n => n.Emissao), ct).ConfigureAwait(false);
        return notas.Select(n => new NotaDaConta(n.Id, (TipoDeNota)n.Tipo, n.Numero, n.Chave, n.Emissao, n.Valor, n.XmlAnexoId, n.PdfAnexoId)).ToList();
    }

    // ───────────── A prévia ─────────────

    private async Task<(List<ItemDaPrevia> Itens, List<string> Avisos)> MontarAsync(IReadOnlyList<ArquivoEnviado> arquivos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(arquivos);
        if (arquivos.Count == 0)
        {
            throw new RegraVioladaException("Escolha os arquivos das notas (XML, PDF ou zip).", "arquivos");
        }

        var (lote, recusados) = LeitorDeNotaFiscal.AbrirLote(arquivos);
        var avisos = new List<string>();
        var itens = recusados.Select(r => Ilegivel(r.Arquivo, r.Motivo)).ToList();

        // 1. Os XML: as notas e os eventos de cancelamento do lote.
        var lidas = new List<(ArquivoDoLote Arquivo, NotaLida Nota)>();
        var canceladasNoLote = new HashSet<string>(StringComparer.Ordinal);
        foreach (var arquivo in lote.Where(a => a.Xml))
        {
            var xml = LeitorDeNotaFiscal.Carregar(arquivo.Conteudo, out var motivo);
            if (xml is null)
            {
                itens.Add(Ilegivel(arquivo.Nome, motivo!));
                continue;
            }

            if (LeitorDeNotaFiscal.ChaveCancelada(xml) is { } cancelada)
            {
                canceladasNoLote.Add(cancelada);
                continue;
            }

            if (LeitorDeNotaFiscal.Ler(xml, out motivo) is { } nota)
            {
                lidas.Add((arquivo, nota));
            }
            else
            {
                itens.Add(Ilegivel(arquivo.Nome, motivo!));
            }
        }

        // 2. Os PDF: o texto de cada um (rodada v86: o PDF sozinho também entra). O que não é PDF fica de fora, com o motivo.
        var pdfs = new List<(ArquivoDoLote Arquivo, NotaDoPdf Lido)>();
        foreach (var arquivo in lote.Where(a => a.Pdf))
        {
            if (!LeitorDePdfDaNota.PareceUmPdf(arquivo.Conteudo))
            {
                itens.Add(Ilegivel(arquivo.Nome, "Não é um PDF (ou está corrompido): abra o arquivo e salve de novo como PDF."));
                continue;
            }

            pdfs.Add((arquivo, LeitorDePdfDaNota.Ler(arquivo.Conteudo)));
        }

        // O PDF de um XML: o mesmo nome, a chave no nome, ou a chave (ou número + CNPJ) lida dentro do PDF.
        ArquivoDoLote? PdfDe(ArquivoDoLote xml, NotaLida nota)
        {
            var baseDoXml = Path.GetFileNameWithoutExtension(NomeDoArquivo(xml.Nome));
            var semAcesso = ChaveSemAcesso(nota);
            return pdfs.FirstOrDefault(p => string.Equals(Path.GetFileNameWithoutExtension(NomeDoArquivo(p.Arquivo.Nome)), baseDoXml, StringComparison.OrdinalIgnoreCase)).Arquivo
                ?? (nota.Chave.Length >= 44 ? pdfs.FirstOrDefault(p => DocumentoFiscal.Limpar(p.Arquivo.Nome).Contains(nota.Chave, StringComparison.Ordinal)).Arquivo : null)
                ?? pdfs.FirstOrDefault(p => p.Lido.Chave == nota.Chave || (p.Lido.ChaveDeDuplicidade is { } d && d == semAcesso)).Arquivo;
        }

        // 3. O que o banco já sabe: a clínica, as notas já importadas, as contrapartes e as categorias.
        var configuracao = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var clinica = DocumentoFiscal.Limpar(configuracao.DocumentoDoRecebedor);
        if (clinica.Length is not (11 or 14))
        {
            clinica = string.Empty;
            if (lidas.Count > 0 || pdfs.Count > 0) avisos.Add("Defina o CNPJ da clínica em Configuração › Financeiro: sem ele, toda nota é tratada como compra (conta a pagar).");
        }

        var chaves = lidas.SelectMany(l => new[] { l.Nota.Chave, ChaveSemAcesso(l.Nota) })
            .Concat(pdfs.SelectMany(p => new[] { p.Lido.ChaveDeDuplicidade, ChaveDoArquivo(p.Arquivo) }))
            .OfType<string>().Distinct().ToList();
        var jaImportadas = (await Dados.ListarAsync(Dados.Ler<NotaFiscalImportada>().Where(n => chaves.Contains(n.Chave))
                .Select(n => new NotaJaImportada(n.Id, n.Chave, n.ImportadaEm, n.ImportadaPorNome, n.XmlAnexoId == null, n.TituloId, n.Numero, n.Emissao, n.Valor)), ct)
            .ConfigureAwait(false)).ToDictionary(n => n.Chave, StringComparer.Ordinal);
        var documentos = lidas.SelectMany(l => new[] { l.Nota.EmitenteDocumento, l.Nota.DestinatarioDocumento })
            .Concat(pdfs.SelectMany(p => new[] { p.Lido.EmitenteDocumento, p.Lido.DestinatarioDocumento }))
            .Where(d => !string.IsNullOrEmpty(d)).Distinct().ToList();
        var contrapartes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => c.Documento != null && documentos.Contains(c.Documento)).Select(c => new { c.Id, c.Documento, c.Nome }), ct)
            .ConfigureAwait(false)).GroupBy(c => c.Documento!).ToDictionary(g => g.Key, g => (g.First().Id, g.First().Nome));

        var vistas = new HashSet<string>(StringComparer.Ordinal);
        var pdfsUsados = new HashSet<ArquivoDoLote>();
        foreach (var (arquivo, nota) in lidas.OrderBy(l => l.Nota.Emissao).ThenBy(l => l.Nota.Numero, StringComparer.Ordinal))
        {
            var pdf = PdfDe(arquivo, nota);
            if (pdf is not null) pdfsUsados.Add(pdf);
            var compra = clinica.Length == 0 || nota.DestinatarioDocumento == clinica;
            var emitida = clinica.Length > 0 && nota.EmitenteDocumento == clinica;
            var direcao = emitida ? DirecaoDaNota.Emitida : DirecaoDaNota.Compra;
            var docDaContraparte = emitida ? nota.DestinatarioDocumento : nota.EmitenteDocumento;
            var nomeDaContraparte = emitida ? nota.DestinatarioNome : nota.EmitenteNome;
            (Guid Id, string Nome)? existente = docDaContraparte is { } d && contrapartes.TryGetValue(d, out var cp) ? cp : null;

            NotaNaPrevia Nota(AcaoDaImportacao acao, string? motivo, IReadOnlyList<DuplicataDaNota>? parcelas = null, (Guid Id, string Nome)? categoria = null,
                (Guid Id, string Texto)? conta = null) =>
                new(arquivo.Nome, pdf?.Nome, acao, motivo, (TipoDeNota)nota.Tipo, direcao, nota.Chave, nota.Numero, nota.Serie, nota.Emissao, nota.Valor,
                    docDaContraparte, existente?.Nome ?? nomeDaContraparte, existente?.Id, parcelas ?? [], categoria?.Id, categoria?.Nome, conta?.Id, conta?.Texto);

            if (!vistas.Add(nota.Chave))
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.Ilegivel, "A mesma nota veio duas vezes no lote: entra uma só."), null, null, null));
                continue;
            }

            var ja = jaImportadas.GetValueOrDefault(nota.Chave) ?? (ChaveSemAcesso(nota) is { } semAcesso ? jaImportadas.GetValueOrDefault(semAcesso) : null);
            if (ja is { SoDoPdf: true } && !nota.Cancelada && !canceladasNoLote.Contains(nota.Chave))
            {
                // A nota entrou só pelo PDF: o XML completa os dados e confere com a conta (que não muda sozinha).
                var confere = Diferencas(ja, nota);
                var texto = $"Completa a nota que entrou só pelo PDF em {ja.ImportadaEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy}";
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.LigarAContaExistente,
                        confere.Count == 0 ? "O XML confere com o que foi lançado pelo PDF." : $"O XML não confere com o lançado pelo PDF: {string.Join("; ", confere)}. Confira a conta.",
                        null, null, (ja.TituloId, texto)), nota, arquivo, pdf, RegistroDoPdf: ja.Id));
                continue;
            }

            if (ja is not null)
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.JaImportada, $"Já importada em {ja.ImportadaEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy} por {ja.ImportadaPorNome}."),
                    null, null, null));
                continue;
            }

            if (nota.Cancelada || canceladasNoLote.Contains(nota.Chave))
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.Cancelada, "Nota cancelada: não vira conta."), null, null, null));
                continue;
            }

            if (!compra && !emitida)
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.Ilegivel,
                    $"A nota não é da clínica: nem o emitente ({FormatarDocumento(nota.EmitenteDocumento)}) nem o destinatário ({FormatarDocumento(nota.DestinatarioDocumento)}) é o CNPJ da clínica ({FormatarDocumento(clinica)}, em Configuração › Financeiro)."),
                    null, null, null));
                continue;
            }

            var natureza = emitida ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;
            var categoria = await SugestaoDeCategoria.DaContraparteAsync(Dados, natureza, existente?.Id, ct).ConfigureAwait(false);
            var parcelas = emitida || nota.Duplicatas.Count == 0 || nota.Duplicatas.Sum(x => x.Valor) != nota.Valor
                ? [new DuplicataDaNota("1", nota.Emissao, nota.Valor)]
                : nota.Duplicatas;
            if (emitida && existente is not null && await ContaParaLigarAsync(existente.Value.Id, nota.Valor, ct).ConfigureAwait(false) is { } ligar)
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.LigarAContaExistente, null, parcelas, categoria, ligar), nota, arquivo, pdf));
                continue;
            }

            itens.Add(new ItemDaPrevia(Nota(emitida ? AcaoDaImportacao.CriarContaAReceber : AcaoDaImportacao.CriarContaAPagar, null, parcelas, categoria), nota, arquivo, pdf));
        }

        // 4. Os PDF sem XML (rodada v86): entram com o que o texto deu; o resto em branco para preencher. Nunca há trava.
        foreach (var (arquivo, lido) in pdfs.Where(p => !pdfsUsados.Contains(p.Arquivo)))
        {
            itens.Add(await ItemDoPdfAsync(arquivo, lido, clinica, jaImportadas, contrapartes, vistas, ct).ConfigureAwait(false));
        }

        return (itens.OrderBy(i => i.Nota.Acao is AcaoDaImportacao.Ilegivel ? 1 : 0).ThenBy(i => i.Nota.Emissao).ToList(), avisos);
    }

    private sealed record NotaJaImportada(Guid Id, string Chave, DateTimeOffset ImportadaEm, string ImportadaPorNome, bool SoDoPdf, Guid TituloId, string Numero,
        DateOnly Emissao, decimal Valor);

    /// <summary>
    /// A nota de um PDF sem o XML. A direção sai do CNPJ da clínica, como no XML; sem achá-la (escaneado, ou a clínica não aparece), a nota
    /// entra como <see cref="AcaoDaImportacao.Completar"/> e a pessoa diz se é compra ou emitida. A duplicidade é pela chave de acesso; sem
    /// ela, por número + CNPJ do emitente; sem nada, pelo próprio arquivo (o mesmo PDF não entra duas vezes).
    /// </summary>
    private async Task<ItemDaPrevia> ItemDoPdfAsync(ArquivoDoLote arquivo, NotaDoPdf lido, string clinica, Dictionary<string, NotaJaImportada> jaImportadas,
        Dictionary<string, (Guid Id, string Nome)> contrapartes, HashSet<string> vistas, CancellationToken ct)
    {
        var chaveNoBanco = lido.ChaveDeDuplicidade ?? ChaveDoArquivo(arquivo);
        DirecaoDaNota? direcao = clinica.Length == 0 ? DirecaoDaNota.Compra
            : lido.EmitenteDocumento == clinica ? DirecaoDaNota.Emitida
            : lido.DestinatarioDocumento == clinica ? DirecaoDaNota.Compra
            : null;
        var emitida = direcao == DirecaoDaNota.Emitida;
        var docDaContraparte = direcao is null ? null : emitida ? lido.DestinatarioDocumento : lido.EmitenteDocumento;
        var nomeDaContraparte = direcao is null ? null : emitida ? lido.DestinatarioNome : lido.EmitenteNome;
        (Guid Id, string Nome)? existente = docDaContraparte is { } d && contrapartes.TryGetValue(d, out var cp) ? cp : null;

        var lidos = new List<CampoDaNota>();
        if (lido.Chave is not null) lidos.Add(CampoDaNota.Chave);
        if (lido.Numero is not null) lidos.Add(CampoDaNota.Numero);
        if (lido.Serie is not null) lidos.Add(CampoDaNota.Serie);
        if (lido.Emissao is not null) lidos.Add(CampoDaNota.Emissao);
        if (lido.Valor is not null) lidos.Add(CampoDaNota.Valor);
        if (lido.ValorBruto is not null) lidos.Add(CampoDaNota.ValorBruto);
        if (lido.Vencimento is not null) lidos.Add(CampoDaNota.Vencimento);
        if (docDaContraparte is not null || nomeDaContraparte is not null) lidos.Add(CampoDaNota.Contraparte);
        if (direcao is not null && clinica.Length > 0) lidos.Add(CampoDaNota.Direcao);

        var parcelas = lido.Valor is { } v && lido.Vencimento is { } venc ? new[] { new DuplicataDaNota("1", venc, v) } : [];
        NotaNaPrevia Nota(AcaoDaImportacao acao, string? motivo, (Guid Id, string Nome)? categoria = null, (Guid Id, string Texto)? conta = null) =>
            new(arquivo.Nome, arquivo.Nome, acao, motivo, lido.Tipo, direcao, lido.ChaveDeDuplicidade, lido.Numero, lido.Serie, lido.Emissao, lido.Valor,
                docDaContraparte, existente?.Nome ?? nomeDaContraparte, existente?.Id, parcelas, categoria?.Id, categoria?.Nome, conta?.Id, conta?.Texto,
                lido.TemTexto ? OrigemDaNota.Pdf : OrigemDaNota.PdfSemTexto, lidos, lido.ValorBruto, lido.Vencimento);

        if (!vistas.Add(chaveNoBanco))
        {
            return new ItemDaPrevia(Nota(AcaoDaImportacao.Ilegivel, "A mesma nota veio duas vezes no lote: entra uma só."), null, null, null);
        }

        if (jaImportadas.GetValueOrDefault(chaveNoBanco) is { } ja)
        {
            return new ItemDaPrevia(Nota(AcaoDaImportacao.JaImportada, $"Já importada em {ja.ImportadaEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy} por {ja.ImportadaPorNome}."),
                null, null, null);
        }

        var faltam = Faltam(existente?.Nome ?? nomeDaContraparte, lido.Valor, lido.Vencimento);
        var motivo = !lido.TemTexto
            ? "PDF sem texto (escaneado): preencha quem, valor e vencimento."
            : faltam.Count > 0 ? $"Lemos o PDF. Falta preencher: {string.Join(", ", faltam)}." : "Lemos o PDF: confira os dados.";
        if (direcao is null)
        {
            var texto = lido.TemTexto ? "O CNPJ da clínica não aparece no PDF: diga se é compra (a pagar) ou emitida (a receber)" : motivo;
            return new ItemDaPrevia(Nota(AcaoDaImportacao.Completar, lido.TemTexto ? $"{texto}. {motivo}" : texto), null, null, arquivo, lido, chaveNoBanco, Clinica: clinica);
        }

        var natureza = emitida ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;
        var categoria = await SugestaoDeCategoria.DaContraparteAsync(Dados, natureza, existente?.Id, ct).ConfigureAwait(false);
        if (emitida && existente is not null && lido.Valor is { } valor && await ContaParaLigarAsync(existente.Value.Id, valor, ct).ConfigureAwait(false) is { } ligar)
        {
            return new ItemDaPrevia(Nota(AcaoDaImportacao.LigarAContaExistente, motivo, categoria, ligar), null, null, arquivo, lido, chaveNoBanco, Clinica: clinica);
        }

        return new ItemDaPrevia(Nota(emitida ? AcaoDaImportacao.CriarContaAReceber : AcaoDaImportacao.CriarContaAPagar, motivo, categoria), null, null, arquivo, lido,
            chaveNoBanco, Clinica: clinica);
    }

    /// <summary>O que falta para criar a conta (quem, valor, vencimento), na ordem da tela.</summary>
    private static List<string> Faltam(string? quem, decimal? valor, DateOnly? vencimento)
    {
        var faltam = new List<string>();
        if (string.IsNullOrWhiteSpace(quem)) faltam.Add("quem");
        if (valor is not > 0) faltam.Add("valor");
        if (vencimento is null) faltam.Add("vencimento");
        return faltam;
    }

    /// <summary>A chave sem a de acesso ("nfse:CNPJ:número"), a mesma do PDF, para achar a nota que entrou só pelo PDF.</summary>
    private static string? ChaveSemAcesso(NotaLida nota) => NotaDoPdf.ChaveSemAcesso((TipoDeNota)nota.Tipo, nota.EmitenteDocumento, nota.Numero);

    /// <summary>O PDF sem chave, sem número ou sem CNPJ: o próprio arquivo é a chave (o mesmo PDF não entra duas vezes).</summary>
    private static string ChaveDoArquivo(ArquivoDoLote arquivo) => $"pdf:{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(arquivo.Conteudo)).ToLowerInvariant()}";

    /// <summary>O que o XML diz de diferente do que foi lançado pelo PDF (número, data, valor).</summary>
    private static List<string> Diferencas(NotaJaImportada ja, NotaLida xml)
    {
        var d = new List<string>();
        if (!string.IsNullOrEmpty(ja.Numero) && LeitorDePdfDaNota.NumeroLimpo(ja.Numero) != LeitorDePdfDaNota.NumeroLimpo(xml.Numero)) d.Add($"número {ja.Numero} → {xml.Numero}");
        if (ja.Emissao != xml.Emissao) d.Add($"emissão {ja.Emissao:dd/MM/yyyy} → {xml.Emissao:dd/MM/yyyy}");
        if (ja.Valor != xml.Valor) d.Add($"valor {Moeda(ja.Valor)} → {Moeda(xml.Valor)}");
        return d;
    }

    private static ItemDaPrevia Ilegivel(string arquivo, string motivo) =>
        new(new NotaNaPrevia(arquivo, null, AcaoDaImportacao.Ilegivel, motivo, null, null, null, null, null, null, null, null, null, null, [], null, null, null, null), null, null, null);

    private static string NomeDoArquivo(string rotulo) => rotulo.Contains('›', StringComparison.Ordinal) ? rotulo[(rotulo.LastIndexOf('›') + 1)..].Trim() : rotulo;

    /// <summary>A conta a receber em aberto da mesma contraparte e do mesmo valor, ainda sem nota (a mais antiga).</summary>
    private async Task<(Guid Id, string Texto)?> ContaParaLigarAsync(Guid contraparteId, decimal valor, CancellationToken ct)
    {
        var comNota = Dados.Ler<NotaFiscalImportada>().Select(n => n.TituloId);
        var candidatas = await Dados.ListarAsync(Dados.Ler<Titulo>()
            .Where(t => t.ContraparteId == contraparteId && t.Natureza == NaturezaDoTitulo.Receber && t.CanceladoEm == null && !comNota.Contains(t.Id))
            .Select(t => new { t.Id, t.Descricao, t.CriadoEm, Valor = t.Parcelas.Sum(p => p.Valor), Vencimento = t.Parcelas.Min(p => p.Vencimento) }), ct).ConfigureAwait(false);
        var conta = candidatas.Where(t => t.Valor == valor).OrderBy(t => t.CriadoEm).FirstOrDefault();
        return conta is null ? null : (conta.Id, $"{conta.Descricao} · {Moeda(conta.Valor)} · vence {conta.Vencimento:dd/MM/yyyy}");
    }

    // ───────────── A gravação de uma nota ─────────────

    private Task<NotaImportada> GravarAsync(ItemDaPrevia item, EscolhaDaNota? escolha, CancellationToken ct) =>
        item.DoPdf is not null ? GravarDoPdfAsync(item, escolha, ct) : GravarAsync(item, DoXml(item, escolha), ct);

    /// <summary>A nota do XML: os dados são os do documento fiscal (a escolha só decide importar, a categoria e ligar).</summary>
    private static NotaParaGravar DoXml(ItemDaPrevia item, EscolhaDaNota? escolha)
    {
        var n = item.Nota;
        var lida = item.Lida!;
        var ligar = n.Acao == AcaoDaImportacao.LigarAContaExistente && escolha is not { LigarAContaExistente: false } ? n.ContaExistenteId : null;
        return new NotaParaGravar((TipoDaNotaImportada)lida.Tipo, n.Direcao == DirecaoDaNota.Emitida ? DirecaoDaNotaImportada.Emitida : DirecaoDaNotaImportada.Compra,
            lida.Chave, lida.Numero, lida.Serie, lida.Emissao, lida.Valor, lida.EmitenteDocumento, lida.EmitenteNome, lida.DestinatarioDocumento, lida.DestinatarioNome,
            n.ContraparteDocumento, n.ContraparteNome ?? string.Empty, n.ContraparteId, n.Parcelas, escolha?.CategoriaId ?? n.CategoriaSugeridaId, ligar, SoPdf: false);
    }

    /// <summary>
    /// A nota só do PDF: o que o PDF deu, corrigido e completado pela escolha (direção, quem, valor, datas, número). Sem quem, valor ou
    /// vencimento, a nota é recusada com a frase do que falta (as outras do lote seguem).
    /// </summary>
    private async Task<NotaImportada> GravarDoPdfAsync(ItemDaPrevia item, EscolhaDaNota? escolha, CancellationToken ct)
    {
        var n = item.Nota;
        var lido = item.DoPdf!;
        var direcao = escolha?.Direcao ?? n.Direcao
            ?? throw new RegraVioladaException("Diga se a nota é uma compra (conta a pagar) ou emitida pela clínica (conta a receber).", "direcao");
        var emitida = direcao == DirecaoDaNota.Emitida;
        var mudouDirecao = direcao != n.Direcao;

        // Quem: o CNPJ/CPF e o nome da escolha; sem eles, os do PDF do lado certo.
        string? documento = null;
        if (!string.IsNullOrWhiteSpace(escolha?.ContraparteDocumento))
        {
            if (!DocumentoFiscal.TentarLer(escolha.ContraparteDocumento, out var doc, out _))
            {
                throw new RegraVioladaException("O CNPJ/CPF de quem não confere: corrija ou deixe em branco.", "contraparteDocumento");
            }

            documento = doc!.Numero;
        }

        documento ??= emitida ? lido.DestinatarioDocumento : lido.EmitenteDocumento;
        if (documento == item.Clinica && item.Clinica.Length > 0) documento = null; // a clínica não é a outra parte de si mesma
        var existente = documento is null ? null
            : await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Documento == documento).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var nome = Limpo(escolha?.ContraparteNome) ?? existente?.Nome ?? Limpo(emitida ? lido.DestinatarioNome : lido.EmitenteNome);
        var valor = escolha?.Valor ?? lido.Valor;
        var vencimento = escolha?.Vencimento ?? lido.Vencimento;
        var faltam = Faltam(nome, valor, vencimento);
        if (faltam.Count > 0)
        {
            throw new RegraVioladaException($"Falta preencher {Lista(faltam)} para criar a conta.", faltam[0]);
        }

        var emissao = escolha?.Emissao ?? lido.Emissao ?? Hoje;
        var numero = Limpo(escolha?.Numero) ?? lido.Numero ?? string.Empty;
        var tipo = lido.Tipo is { } t ? (TipoDaNotaImportada)t : TipoDaNotaImportada.NaoIdentificada;
        var emitenteDoc = emitida ? (lido.EmitenteDocumento ?? item.Clinica) : documento ?? string.Empty;
        var emitenteNome = emitida ? (lido.EmitenteNome ?? emitenteDoc) : nome!;
        var destinatarioDoc = emitida ? documento : (lido.DestinatarioDocumento ?? (item.Clinica.Length > 0 ? item.Clinica : null));
        var destinatarioNome = emitida ? nome : lido.DestinatarioNome;

        // A chave: a de acesso; sem ela, número + CNPJ do emitente (com o que a pessoa corrigiu); sem nada, o arquivo.
        var chave = lido.Chave ?? NotaDoPdf.ChaveSemAcesso(lido.Tipo, emitenteDoc, numero) ?? item.ChaveDoPdf!;
        if (await Dados.PrimeiroAsync(Dados.Ler<NotaFiscalImportada>().Where(x => x.Chave == chave).Select(x => new { x.ImportadaEm, x.ImportadaPorNome }), ct).ConfigureAwait(false) is { } ja)
        {
            throw new RegraVioladaException($"Esta nota já foi importada em {ja.ImportadaEm.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy} por {ja.ImportadaPorNome} (mesmo número e CNPJ do emitente).", "numero");
        }

        var natureza = emitida ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;
        var categoria = escolha?.CategoriaId ?? (mudouDirecao || existente?.Id != n.ContraparteId ? null : n.CategoriaSugeridaId)
            ?? (await SugestaoDeCategoria.DaContraparteAsync(Dados, natureza, existente?.Id, ct).ConfigureAwait(false))?.Id;
        var ligar = !mudouDirecao && n.Acao == AcaoDaImportacao.LigarAContaExistente && escolha is not { LigarAContaExistente: false } ? n.ContaExistenteId : null;
        var dados = new NotaParaGravar(tipo, emitida ? DirecaoDaNotaImportada.Emitida : DirecaoDaNotaImportada.Compra, chave, numero, lido.Serie, emissao, valor!.Value,
            emitenteDoc, emitenteNome, destinatarioDoc, destinatarioNome, documento, nome!, existente?.Id, [new DuplicataDaNota("1", vencimento!.Value, valor.Value)], categoria,
            ligar, SoPdf: true);
        return await GravarAsync(item, dados, ct).ConfigureAwait(false);

        static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        static string Lista(List<string> itens) => itens.Count == 1 ? itens[0] : $"{string.Join(", ", itens.Take(itens.Count - 1))} e {itens[^1]}";
    }

    private async Task<NotaImportada> GravarAsync(ItemDaPrevia item, NotaParaGravar g, CancellationToken ct)
    {
        var emitida = g.Direcao == DirecaoDaNotaImportada.Emitida;
        var natureza = emitida ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;
        var rotulo = g.Tipo switch { TipoDaNotaImportada.NFe => "NF-e", TipoDaNotaImportada.NFSe => "NFS-e", _ => "Nota" };
        var numeroNoTexto = string.IsNullOrEmpty(g.Numero) ? "(sem número)" : g.Numero;

        // A contraparte: a que existe pelo CNPJ/CPF, ou criada na hora com o nome do XML (ou do PDF).
        var criada = false;
        var contraparteId = g.ContraparteId;
        if (contraparteId is null)
        {
            var nome = string.IsNullOrWhiteSpace(g.ContraparteNome) ? (emitida ? "Tomador da nota " : "Fornecedor da nota ") + numeroNoTexto : g.ContraparteNome;
            var nova = Contraparte.Criar(emitida ? TipoDeContraparte.Outro : TipoDeContraparte.Fornecedor, nome, g.ContraparteDocumento, Agora);
            Dados.Adicionar(nova);
            Auditar("contraparte.criada", nameof(Contraparte), nova.Id, $"Cadastro criado na importação da nota {numeroNoTexto}: {nome}");
            contraparteId = nova.Id;
            criada = true;
        }

        Guid tituloId;
        AcaoDaImportacao acao;
        if (g.LigarA is { } existente)
        {
            tituloId = existente;
            acao = AcaoDaImportacao.LigarAContaExistente;
        }
        else
        {
            var categoria = g.CategoriaId
                ?? throw new RegraVioladaException("Escolha a categoria da conta: o plano de contas não tem uma que sirva.", "categoria");
            if (criada)
            {
                // A contraparte nasce neste mesmo salvamento (tudo ou nada): só a categoria se confere no banco.
                var natDaCategoria = natureza == NaturezaDoTitulo.Pagar ? NaturezaDaCategoria.Despesa : NaturezaDaCategoria.Receita;
                if (!await Dados.ExisteAsync(Dados.Ler<Categoria>().Where(c => c.Id == categoria && c.Ativa && c.AceitaLancamento && c.Natureza == natDaCategoria), ct).ConfigureAwait(false))
                {
                    throw new RegraVioladaException("A categoria escolhida não serve para esta conta: escolha outra.", "categoria");
                }
            }
            else
            {
                await ValidacaoDeCadastros.ConferirAsync(Dados, natureza, contraparteId.Value, categoria, null, ct).ConfigureAwait(false);
            }

            var competencia = new DateOnly(g.Emissao.Year, g.Emissao.Month, 1);
            await ConferirPeriodoAsync(g.Emissao, "emissao", ct).ConfigureAwait(false);
            var descricao = $"{rotulo} {numeroNoTexto}{(g.Serie is { Length: > 0 } s ? $"/{s}" : string.Empty)} · {g.ContraparteNome}";
            var titulo = Titulo.Criar(natureza, contraparteId.Value, descricao.Length > 200 ? descricao[..200] : descricao, string.IsNullOrEmpty(g.Numero) ? null : g.Numero,
                categoria, competencia, g.Parcelas.Select(p => new ParcelaPlanejada(p.Valor, p.Vencimento, p.Vencimento)).ToList(), null, null, OrigemDoTitulo.Importacao,
                Autor, Agora, $"nota:{g.Chave}");
            Dados.Adicionar(titulo);
            Auditar("titulo.lancado", nameof(Titulo), titulo.Id,
                $"Conta a {(emitida ? "receber" : "pagar")} criada pela nota {numeroNoTexto}{(g.SoPdf ? " (só o PDF)" : string.Empty)}: {g.ContraparteNome}, {Moeda(g.Valor)}");
            tituloId = titulo.Id;
            acao = emitida ? AcaoDaImportacao.CriarContaAReceber : AcaoDaImportacao.CriarContaAPagar;
        }

        var registro = NotaFiscalImportada.Registrar(g.Tipo, g.Direcao, g.Chave, g.Numero, g.Serie, g.Emissao, g.Valor, g.EmitenteDocumento, g.EmitenteNome,
            g.DestinatarioDocumento, g.DestinatarioNome, tituloId, Autor, Agora);
        Dados.Adicionar(registro);

        // O XML e o PDF ficam anexados à conta (a porta de arquivos guarda; o anexo aponta).
        registro.Anexar(await AnexarAsync(tituloId, item.Xml, "application/xml", ct).ConfigureAwait(false),
            await AnexarAsync(tituloId, item.Pdf, "application/pdf", ct).ConfigureAwait(false));
        Auditar("nota.importada", nameof(NotaFiscalImportada), registro.Id,
            $"Nota {numeroNoTexto} ({g.Chave}) importada{(g.SoPdf ? " só pelo PDF" : string.Empty)} e ligada à conta{(acao == AcaoDaImportacao.LigarAContaExistente ? " que já existia" : string.Empty)}");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new NotaImportada(g.Chave, tituloId, acao, criada);
    }

    /// <summary>
    /// O XML da nota que entrou só pelo PDF: os dados da nota passam a ser os do XML e o XML (e o PDF, se veio) é anexado à conta. A conta
    /// não muda sozinha; a diferença fica na trilha e na prévia ("Confira a conta").
    /// </summary>
    private async Task<NotaImportada> CompletarComXmlAsync(ItemDaPrevia item, Guid registroId, CancellationToken ct)
    {
        var lida = item.Lida!;
        var registro = await Dados.PrimeiroAsync(Dados.Consultar<NotaFiscalImportada>().Where(x => x.Id == registroId), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException("A nota do PDF não foi achada: importe de novo.", "chave");
        var xmlId = await AnexarAsync(registro.TituloId, item.Xml, "application/xml", ct).ConfigureAwait(false);
        var pdfId = await AnexarAsync(registro.TituloId, item.Pdf, "application/pdf", ct).ConfigureAwait(false);
        var antes = $"nº {registro.Numero}, {registro.Emissao:dd/MM/yyyy}, {Moeda(registro.Valor)}";
        registro.CompletarComXml((TipoDaNotaImportada)lida.Tipo, lida.Chave, lida.Numero, lida.Serie, lida.Emissao, lida.Valor, lida.EmitenteDocumento, lida.EmitenteNome,
            lida.DestinatarioDocumento, lida.DestinatarioNome, xmlId!.Value);
        registro.Anexar(null, pdfId);
        Auditar("nota.completada", nameof(NotaFiscalImportada), registro.Id,
            $"XML da nota {lida.Numero} ({lida.Chave}) completou a nota que entrou só pelo PDF. Antes: {antes}. XML: {lida.Emissao:dd/MM/yyyy}, {Moeda(lida.Valor)}"
            + (item.Nota.Motivo is { } m && m.StartsWith("O XML não confere", StringComparison.Ordinal) ? $". {m}" : string.Empty));
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new NotaImportada(lida.Chave, registro.TituloId, AcaoDaImportacao.LigarAContaExistente, false);
    }

    private async Task<Guid?> AnexarAsync(Guid tituloId, ArquivoDoLote? arquivo, string tipo, CancellationToken ct)
    {
        if (arquivo is null) return null;
        using var conteudo = new MemoryStream(arquivo.Conteudo, writable: false);
        var guardado = await armazenamento.GuardarAsync(conteudo, NomeDoArquivo(arquivo.Nome), tipo, ct).ConfigureAwait(false);
        var ja = await Dados.PrimeiroAsync(Dados.Ler<Anexo>().Where(a => a.Dono == DonoDoAnexo.Titulo && a.DonoId == tituloId && a.Sha256 == guardado.Sha256).Select(a => (Guid?)a.Id), ct)
            .ConfigureAwait(false);
        if (ja is not null) return ja;
        var anexo = Anexo.Novo(DonoDoAnexo.Titulo, tituloId, guardado.Chave, guardado.NomeOriginal, guardado.TipoDeConteudo, guardado.Tamanho, guardado.Sha256, Autor, Agora);
        Dados.Adicionar(anexo);
        return anexo.Id;
    }

    // ───────────── A exportação para o contador ─────────────

    public Task<Resultado<ArquivoGerado>> ExportarAsync(ExportacaoDeNotas pedido, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Exportar, async () =>
        {
            ArgumentNullException.ThrowIfNull(pedido);
            if (pedido.Ate < pedido.De)
            {
                throw new RegraVioladaException("O fim do período é antes do início.", "ate");
            }

            if (pedido.Ate.DayNumber - pedido.De.DayNumber > 400)
            {
                throw new RegraVioladaException("O período vai até 400 dias: escolha um intervalo menor.", "ate");
            }

            var q = Dados.Ler<NotaFiscalImportada>().Where(n => n.Emissao >= pedido.De && n.Emissao <= pedido.Ate);
            q = pedido.Quais switch
            {
                NotasParaExportar.APagar => q.Where(n => n.Direcao == DirecaoDaNotaImportada.Compra),
                NotasParaExportar.AReceber => q.Where(n => n.Direcao == DirecaoDaNotaImportada.Emitida),
                _ => q,
            };
            var notas = await Dados.ListarAsync(q.OrderBy(n => n.Emissao).ThenBy(n => n.Numero), ct).ConfigureAwait(false);
            var titulos = notas.Select(n => n.TituloId).Distinct().ToList();
            var saldos = (await Dados.ListarAsync(Dados.Ler<Titulo>().Where(t => titulos.Contains(t.Id))
                    .Select(t => new { t.Id, t.CanceladoEm, Valor = t.Parcelas.Sum(p => p.Valor), Baixado = t.Parcelas.Sum(p => p.ValorBaixado) }), ct).ConfigureAwait(false))
                .ToDictionary(t => t.Id);
            var anexos = notas.SelectMany(n => new[] { n.XmlAnexoId, n.PdfAnexoId }).Where(a => a is not null).Select(a => a!.Value).ToList();
            var arquivos = (await Dados.ListarAsync(Dados.Ler<Anexo>().Where(a => anexos.Contains(a.Id)), ct).ConfigureAwait(false)).ToDictionary(a => a.Id);

            string Situacao(Guid tituloId) => saldos.TryGetValue(tituloId, out var t)
                ? t.CanceladoEm is not null ? "Cancelada" : t.Baixado >= t.Valor ? "Paga" : t.Baixado > 0 ? "Paga em parte" : "Em aberto"
                : "Sem conta";

            var csv = new StringBuilder();
            Linha(csv, "Data de emissão", "Tipo", "Direção", "Número", "Série", "Chave", "CNPJ/CPF", "Nome", "Valor", "Situação da conta", "XML", "PDF");
            using var zipEmMemoria = new MemoryStream();
            using (var zip = new ZipArchive(zipEmMemoria, ZipArchiveMode.Create, leaveOpen: true))
            {
                var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var n in notas)
                {
                    var compra = n.Direcao == DirecaoDaNotaImportada.Compra;
                    var pasta = compra ? "a-pagar" : "a-receber";
                    var xml = await GravarNoZipAsync(zip, usados, pasta, n.XmlAnexoId, arquivos, $"{NomeNoZip(n.Chave)}.xml", ct).ConfigureAwait(false);
                    var pdf = await GravarNoZipAsync(zip, usados, pasta, n.PdfAnexoId, arquivos, $"{NomeNoZip(n.Chave)}.pdf", ct).ConfigureAwait(false);
                    Linha(csv, n.Emissao.ToString("dd/MM/yyyy", PtBr), n.Tipo switch { TipoDaNotaImportada.NFe => "NF-e", TipoDaNotaImportada.NFSe => "NFS-e", _ => "Nota (só PDF)" }, compra ? "Compra (a pagar)" : "Emitida (a receber)",
                        n.Numero, n.Serie, n.Chave, FormatarDocumento(compra ? n.EmitenteDocumento : n.DestinatarioDocumento), compra ? n.EmitenteNome : n.DestinatarioNome,
                        n.Valor.ToString("0.00", PtBr), Situacao(n.TituloId), xml, pdf);
                }

                // As NFS-e que a clínica emitiu pelo sistema (tela Notas fiscais): só no CSV, o sistema não guarda o XML delas.
                if (pedido.Quais != NotasParaExportar.APagar)
                {
                    var emitidas = await Dados.ListarAsync(Dados.Ler<NotaFiscalDeServico>()
                        .Where(x => x.DataDoServico >= pedido.De && x.DataDoServico <= pedido.Ate && x.Situacao != SituacaoDaNfse.AEmitir).OrderBy(x => x.DataDoServico), ct)
                        .ConfigureAwait(false);
                    foreach (var x in emitidas)
                    {
                        Linha(csv, x.DataDoServico.ToString("dd/MM/yyyy", PtBr), "NFS-e (emitida pelo sistema)", "Emitida (a receber)", x.Numero, null, x.CodigoDeVerificacao,
                            FormatarDocumento(x.CpfDoTomador), x.Tomador, x.Valor.ToString("0.00", PtBr), x.Situacao == SituacaoDaNfse.Cancelada ? "Nota cancelada" : "Recebida no balcão",
                            null, null);
                    }
                }

                var entrada = zip.CreateEntry("notas.csv", CompressionLevel.Optimal);
                await using var saida = entrada.Open();
                var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
                await saida.WriteAsync(bytes, ct).ConfigureAwait(false);
            }

            Auditar("notas.exportadas", nameof(NotaFiscalImportada), null, $"Notas exportadas para o contador: {pedido.De:dd/MM/yyyy} a {pedido.Ate:dd/MM/yyyy}, {notas.Count} nota(s)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return new ArquivoGerado($"notas-{pedido.De:yyyy-MM-dd}-a-{pedido.Ate:yyyy-MM-dd}.zip", "application/zip", zipEmMemoria.ToArray());
        }, ct);

    private async Task<string?> GravarNoZipAsync(ZipArchive zip, HashSet<string> usados, string pasta, Guid? anexoId, Dictionary<Guid, Anexo> anexos, string nome, CancellationToken ct)
    {
        if (anexoId is not { } id || !anexos.TryGetValue(id, out var anexo)) return null;
        await using var origem = await armazenamento.AbrirAsync(anexo.Chave, ct).ConfigureAwait(false);
        if (origem is null) return null;
        var caminho = $"{pasta}/{nome}";
        if (!usados.Add(caminho)) return caminho;
        var entrada = zip.CreateEntry(caminho, CompressionLevel.Optimal);
        await using var destino = entrada.Open();
        await origem.CopyToAsync(destino, ct).ConfigureAwait(false);
        return caminho;
    }

    /// <summary>A chave como nome de arquivo: "nfse:CNPJ:número" tem dois-pontos, que o Windows não aceita no nome.</summary>
    private static string NomeNoZip(string chave) => chave.Replace(':', '-');

    private static string? FormatarDocumento(string? doc) => DocumentoFiscal.TentarLer(doc, out var lido, out _) ? lido!.Formatado : doc;

    private static void Linha(StringBuilder sb, params string?[] campos) =>
        sb.Append(string.Join(';', campos.Select(c => CelulaDoCsv.Escrever(c ?? string.Empty)))).Append("\r\n");
}
