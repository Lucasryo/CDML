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

    /// <summary>Uma nota da prévia com o que a importação precisa (o XML e o PDF crus, e a nota lida).</summary>
    private sealed record ItemDaPrevia(NotaNaPrevia Nota, NotaLida? Lida, ArquivoDoLote? Xml, ArquivoDoLote? Pdf);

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
                var escolha = item.Nota.Chave is { } c ? porChave.GetValueOrDefault(c) : null;
                if (!item.Nota.Entra || item.Lida is null || escolha is { Importar: false })
                {
                    ignoradas++;
                    continue;
                }

                try
                {
                    importadas.Add(await GravarAsync(item, escolha, ct).ConfigureAwait(false));
                }
                catch (RegraVioladaException e)
                {
                    Dados.Descartar();
                    recusadas.Add(new NotaRecusada(item.Lida.Chave, e.Message));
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

        // 2. Os PDF: pelo mesmo nome do XML ou pela chave no nome.
        var pdfs = lote.Where(a => a.Pdf).ToList();
        ArquivoDoLote? PdfDe(ArquivoDoLote xml, NotaLida nota)
        {
            var baseDoXml = Path.GetFileNameWithoutExtension(NomeDoArquivo(xml.Nome));
            return pdfs.FirstOrDefault(p => string.Equals(Path.GetFileNameWithoutExtension(NomeDoArquivo(p.Nome)), baseDoXml, StringComparison.OrdinalIgnoreCase))
                ?? (nota.Chave.Length >= 44 ? pdfs.FirstOrDefault(p => DocumentoFiscal.Limpar(p.Nome).Contains(nota.Chave, StringComparison.Ordinal)) : null);
        }

        // 3. O que o banco já sabe: a clínica, as notas já importadas, as contrapartes e as categorias.
        var configuracao = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        var clinica = DocumentoFiscal.Limpar(configuracao.DocumentoDoRecebedor);
        if (clinica.Length is not (11 or 14))
        {
            clinica = string.Empty;
            if (lidas.Count > 0) avisos.Add("Defina o CNPJ da clínica em Configuração › Financeiro: sem ele, toda nota é tratada como compra (conta a pagar).");
        }

        var chaves = lidas.Select(l => l.Nota.Chave).Distinct().ToList();
        var jaImportadas = (await Dados.ListarAsync(Dados.Ler<NotaFiscalImportada>().Where(n => chaves.Contains(n.Chave)).Select(n => new { n.Chave, n.ImportadaEm, n.ImportadaPorNome }), ct)
            .ConfigureAwait(false)).ToDictionary(n => n.Chave, StringComparer.Ordinal);
        var documentos = lidas.SelectMany(l => new[] { l.Nota.EmitenteDocumento, l.Nota.DestinatarioDocumento }).Where(d => !string.IsNullOrEmpty(d)).Distinct().ToList();
        var contrapartes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => c.Documento != null && documentos.Contains(c.Documento)).Select(c => new { c.Id, c.Documento, c.Nome }), ct)
            .ConfigureAwait(false)).GroupBy(c => c.Documento!).ToDictionary(g => g.Key, g => g.First());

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
            var existente = docDaContraparte is { } d && contrapartes.TryGetValue(d, out var cp) ? cp : null;

            NotaNaPrevia Nota(AcaoDaImportacao acao, string? motivo, IReadOnlyList<DuplicataDaNota>? parcelas = null, (Guid Id, string Nome)? categoria = null,
                (Guid Id, string Texto)? conta = null) =>
                new(arquivo.Nome, pdf?.Nome, acao, motivo, (TipoDeNota)nota.Tipo, direcao, nota.Chave, nota.Numero, nota.Serie, nota.Emissao, nota.Valor,
                    docDaContraparte, existente?.Nome ?? nomeDaContraparte, existente?.Id, parcelas ?? [], categoria?.Id, categoria?.Nome, conta?.Id, conta?.Texto);

            if (!vistas.Add(nota.Chave))
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.Ilegivel, "A mesma nota veio duas vezes no lote: entra uma só."), null, null, null));
                continue;
            }

            if (jaImportadas.TryGetValue(nota.Chave, out var ja))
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
            if (emitida && existente is not null && await ContaParaLigarAsync(existente.Id, nota.Valor, ct).ConfigureAwait(false) is { } ligar)
            {
                itens.Add(new ItemDaPrevia(Nota(AcaoDaImportacao.LigarAContaExistente, null, parcelas, categoria, ligar), nota, arquivo, pdf));
                continue;
            }

            itens.Add(new ItemDaPrevia(Nota(emitida ? AcaoDaImportacao.CriarContaAReceber : AcaoDaImportacao.CriarContaAPagar, null, parcelas, categoria), nota, arquivo, pdf));
        }

        foreach (var p in pdfs.Where(p => !pdfsUsados.Contains(p)))
        {
            avisos.Add($"{p.Nome}: PDF sem o XML da nota. O sistema lê os dados do XML; envie o XML junto.");
        }

        return (itens.OrderBy(i => i.Nota.Acao is AcaoDaImportacao.Ilegivel ? 1 : 0).ThenBy(i => i.Nota.Emissao).ToList(), avisos);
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

    private async Task<NotaImportada> GravarAsync(ItemDaPrevia item, EscolhaDaNota? escolha, CancellationToken ct)
    {
        var n = item.Nota;
        var lida = item.Lida!;
        var emitida = n.Direcao == DirecaoDaNota.Emitida;
        var natureza = emitida ? NaturezaDoTitulo.Receber : NaturezaDoTitulo.Pagar;

        // A contraparte: a que existe pelo CNPJ/CPF, ou criada na hora com o nome do XML.
        var criada = false;
        var contraparteId = n.ContraparteId;
        if (contraparteId is null)
        {
            var nome = string.IsNullOrWhiteSpace(n.ContraparteNome) ? (emitida ? "Tomador da nota " : "Fornecedor da nota ") + n.Numero : n.ContraparteNome!;
            var nova = Contraparte.Criar(emitida ? TipoDeContraparte.Outro : TipoDeContraparte.Fornecedor, nome, n.ContraparteDocumento, Agora);
            Dados.Adicionar(nova);
            Auditar("contraparte.criada", nameof(Contraparte), nova.Id, $"Cadastro criado na importação da nota {n.Numero}: {nome}");
            contraparteId = nova.Id;
            criada = true;
        }

        Guid tituloId;
        AcaoDaImportacao acao;
        if (n.Acao == AcaoDaImportacao.LigarAContaExistente && n.ContaExistenteId is { } existente && escolha is not { LigarAContaExistente: false })
        {
            tituloId = existente;
            acao = AcaoDaImportacao.LigarAContaExistente;
        }
        else
        {
            var categoria = escolha?.CategoriaId ?? n.CategoriaSugeridaId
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
            var competencia = new DateOnly(lida.Emissao.Year, lida.Emissao.Month, 1);
            await ConferirPeriodoAsync(lida.Emissao, "emissao", ct).ConfigureAwait(false);
            var descricao = $"{(lida.Tipo == TipoDeNota.NFe ? "NF-e" : "NFS-e")} {lida.Numero}{(lida.Serie is { Length: > 0 } s ? $"/{s}" : string.Empty)} · {n.ContraparteNome}";
            var titulo = Titulo.Criar(natureza, contraparteId.Value, descricao.Length > 200 ? descricao[..200] : descricao, lida.Numero, categoria, competencia,
                n.Parcelas.Select(p => new ParcelaPlanejada(p.Valor, p.Vencimento, p.Vencimento)).ToList(), null, null, OrigemDoTitulo.Importacao, Autor, Agora,
                $"nota:{lida.Chave}");
            Dados.Adicionar(titulo);
            Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"Conta a {(emitida ? "receber" : "pagar")} criada pela nota {lida.Numero}: {n.ContraparteNome}, {Moeda(lida.Valor)}");
            tituloId = titulo.Id;
            acao = emitida ? AcaoDaImportacao.CriarContaAReceber : AcaoDaImportacao.CriarContaAPagar;
        }

        var registro = NotaFiscalImportada.Registrar((TipoDaNotaImportada)lida.Tipo, emitida ? DirecaoDaNotaImportada.Emitida : DirecaoDaNotaImportada.Compra, lida.Chave,
            lida.Numero, lida.Serie, lida.Emissao, lida.Valor, lida.EmitenteDocumento, lida.EmitenteNome, lida.DestinatarioDocumento, lida.DestinatarioNome, tituloId, Autor, Agora);
        Dados.Adicionar(registro);

        // O XML e o PDF ficam anexados à conta (a porta de arquivos guarda; o anexo aponta).
        registro.Anexar(await AnexarAsync(tituloId, item.Xml, "application/xml", ct).ConfigureAwait(false),
            await AnexarAsync(tituloId, item.Pdf, "application/pdf", ct).ConfigureAwait(false));
        Auditar("nota.importada", nameof(NotaFiscalImportada), registro.Id,
            $"Nota {lida.Numero} ({lida.Chave}) importada e ligada à conta{(acao == AcaoDaImportacao.LigarAContaExistente ? " que já existia" : string.Empty)}");
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new NotaImportada(lida.Chave, tituloId, acao, criada);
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
                    var xml = await GravarNoZipAsync(zip, usados, pasta, n.XmlAnexoId, arquivos, $"{n.Chave}.xml", ct).ConfigureAwait(false);
                    var pdf = await GravarNoZipAsync(zip, usados, pasta, n.PdfAnexoId, arquivos, $"{n.Chave}.pdf", ct).ConfigureAwait(false);
                    Linha(csv, n.Emissao.ToString("dd/MM/yyyy", PtBr), n.Tipo == TipoDaNotaImportada.NFe ? "NF-e" : "NFS-e", compra ? "Compra (a pagar)" : "Emitida (a receber)",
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

    private static string? FormatarDocumento(string? doc) => DocumentoFiscal.TentarLer(doc, out var lido, out _) ? lido!.Formatado : doc;

    private static void Linha(StringBuilder sb, params string?[] campos) =>
        sb.Append(string.Join(';', campos.Select(c => CelulaDoCsv.Escrever(c ?? string.Empty)))).Append("\r\n");
}
