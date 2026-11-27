using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Consultorio.Dicom;

/// <summary>
/// Imagens DICOM em PDF (dono, 27/11/2026, rodada v84). Importar e guardar: a permissão de anexar (a importação é de quem enviou; as
/// miniaturas ainda não são prontuário). O exame guardado lê-se como os anexos (prontuário, com o registro de leitura).
/// </summary>
public sealed class ServicoDeExamesDicom(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, IArmazenamentoDeArquivos arquivos,
    FilaDeExamesDicom fila, IGeradorDePdfDoExameDicom pdf) : BaseDoConsultorio(dados, usuario, relogio), IServicoDeExamesDicom
{
    public static string UrlDeMiniatura(Guid importacaoId, string imagemId) => $"/consultorio/dicom/{importacaoId}/miniatura/{imagemId}.png";

    public static string UrlDeImagem(Guid exameId, int ordem) => FormattableString.Invariant($"/consultorio/dicom/exame/{exameId}/imagem/{ordem}.png");

    public static string UrlDoPdf(Guid exameId) => $"/consultorio/dicom/exame/{exameId}.pdf";

    public Task<Resultado<Guid>> ReceberAsync(Guid? pacienteId, Guid? atendimentoId, Stream zip, string nomeDoArquivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Anexar, async () =>
        {
            ArgumentNullException.ThrowIfNull(zip);
            if (pacienteId is { } pid)
            {
                await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pid && c.Tipo == TipoDeContraparte.Paciente), "Paciente não encontrado: recarregue a tela.",
                    "paciente", ct).ConfigureAwait(false);
            }
            else if (atendimentoId is not null)
            {
                throw new RegraVioladaException("Do atendimento, o exame vai para o paciente dele: recarregue a tela.", "paciente");
            }

            if (atendimentoId is { } atId && !await Dados.ExisteAsync(Dados.Ler<AtendimentoClinico>().Where(a => a.Id == atId && a.PacienteId == pacienteId), ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("O atendimento não é deste paciente: recarregue a tela.", "atendimento");
            }

            if (!(nomeDoArquivo ?? string.Empty).EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                throw new RegraVioladaException("Envie o arquivo .zip que sai da máquina (com as imagens DICOM).", "arquivo");
            }

            var importacao = fila.Criar(pacienteId, atendimentoId, Usuario.Id, Agora);
            try
            {
                await CopiarComLimiteAsync(zip, importacao.ArquivoZip, ct).ConfigureAwait(false);
            }
            catch
            {
                fila.Remover(importacao.Id);
                throw;
            }

            fila.Enfileirar(importacao);
            Auditar("dicom.importado", "Paciente", pacienteId, pacienteId is null
                ? "Exame de imagem (zip DICOM) enviado para leitura, sem paciente escolhido"
                : "Exame de imagem (zip DICOM) enviado para leitura");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return importacao.Id;
        }, ct);

    public async Task<ImportacaoDicomNaTela?> ImportacaoAsync(Guid importacaoId, CancellationToken ct = default)
    {
        if (Minha(importacaoId) is not { } i)
        {
            return null;
        }

        ConferenciaDoPacienteDicom? conferencia = null;
        var estudos = new List<EstudoDicomNaTela>();
        if (i.Situacao == SituacaoDaImportacaoDicom.Pronta && i.Leitura is { } l)
        {
            conferencia = i.PacienteId is { } pid ? await ConferirAsync(pid, l, ct).ConfigureAwait(false) : null;
            var series = l.Estudos.SelectMany(e => e.Series).ToList();
            var marcadas = RegrasDoExameDicom.Marcadas(series.Select(s => (s.Modalidade, s.Imagens.Count)).ToList());
            var n = 0;
            foreach (var e in l.Estudos)
            {
                var naTela = new List<SerieDicomNaTela>();
                foreach (var s in e.Series)
                {
                    var marcadasDaSerie = marcadas[n++];
                    naTela.Add(new SerieDicomNaTela(s.Id, s.Numero, s.Descricao, s.Modalidade, marcadasDaSerie.Count < s.Imagens.Count,
                        s.Imagens.Select((im, k) => new ImagemDicomNaTela(im.Id, im.Legenda, marcadasDaSerie.Contains(k), im.Largura, im.Altura)).ToList(), EstudoLidoDicom.RotuloDaSerie(s)));
                }

                estudos.Add(new EstudoDicomNaTela(e.Id, e.Descricao, e.Modalidades, e.Data, naTela, e.NumeroDoExame));
            }
        }

        return new ImportacaoDicomNaTela(i.Id, i.PacienteId, i.Situacao, i.Percentual, i.Etapa, i.Erro, i.Leitura?.ArquivosLidos ?? 0, i.Leitura?.ArquivosIgnorados ?? 0,
            conferencia, estudos);
    }

    public Task<Stream?> MiniaturaAsync(Guid importacaoId, string imagemId, CancellationToken ct = default)
    {
        var imagem = Minha(importacaoId)?.Leitura?.Estudos.SelectMany(e => e.Series).SelectMany(s => s.Imagens).FirstOrDefault(x => x.Id == imagemId);
        return Task.FromResult<Stream?>(imagem is not null && File.Exists(imagem.ArquivoPng)
            ? new FileStream(imagem.ArquivoPng, FileMode.Open, FileAccess.Read, FileShare.Read)
            : null);
    }

    public Task<Resultado<ExameDicomGuardado>> GuardarAsync(Guid importacaoId, EscolhaDoExameDicom escolha, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Anexar, async () =>
        {
            ArgumentNullException.ThrowIfNull(escolha);
            var i = Minha(importacaoId) ?? throw new RegraVioladaException("A importação não existe mais (passou de 2 horas ou foi cancelada): envie o zip de novo.", "importacao");
            if (i.Situacao != SituacaoDaImportacaoDicom.Pronta || i.Leitura is not { } leitura)
            {
                throw new RegraVioladaException("Espere a leitura do exame terminar.", "importacao");
            }

            if (!RegrasDoExameDicom.LayoutsPermitidos.Contains(escolha.ImagensPorFolha))
            {
                throw new RegraVioladaException(RegrasDoExameDicom.FraseDoLayout, "layout");
            }

            var todas = leitura.Estudos.SelectMany(e => e.Series).SelectMany(s => s.Imagens).ToList();
            var escolhidas = todas.Where(x => escolha.ImagensIds.Contains(x.Id)).ToList();
            if (escolhidas.Count == 0)
            {
                throw new RegraVioladaException("Marque pelo menos uma imagem.", "imagens");
            }

            if (i.PacienteId is not { } pacienteId)
            {
                throw new RegraVioladaException("Confirme de quem é o exame antes de guardar.", "paciente");
            }

            var conferencia = await ConferirAsync(pacienteId, leitura, ct).ConfigureAwait(false);
            if (!conferencia.Bate && !escolha.ConfirmouPacienteDiferente)
            {
                throw new RegraVioladaException(conferencia.Aviso ?? "O exame é de outro paciente: confira antes de guardar.", "paciente");
            }

            // O estudo principal (o das imagens escolhidas) dá a descrição, a modalidade e a data.
            var estudo = leitura.Estudos.First(e => e.Series.Any(s => s.Imagens.Any(x => escolhidas.Contains(x))));
            var descricao = string.IsNullOrWhiteSpace(escolha.Descricao) ? estudo.Descricao : escolha.Descricao.Trim();
            var modalidades = string.Join(", ", leitura.Estudos.SelectMany(e => e.Series).Where(s => s.Imagens.Any(x => escolhidas.Contains(x)))
                .Select(s => s.Modalidade).Where(m => m.Length > 0).Distinct());

            // As imagens primeiro na porta de arquivos (que nunca apaga); o PDF com elas; o registro na ficha é o salvamento do ato.
            var serieDe = leitura.Estudos.SelectMany(e => e.Series).SelectMany(s => s.Imagens.Select(im => (im.Id, Serie: (s.Id, Rotulo: EstudoLidoDicom.RotuloDaSerie(s)))))
                .ToDictionary(x => x.Id, x => x.Serie, StringComparer.Ordinal);
            var guardadas = new List<(ImagemLidaDicom Imagem, ArquivoGuardado Arquivo, byte[] Png)>();
            foreach (var im in escolhidas)
            {
                var png = await File.ReadAllBytesAsync(im.ArquivoPng, ct).ConfigureAwait(false);
                using var corpo = new MemoryStream(png, writable: false);
                guardadas.Add((im, await arquivos.GuardarAsync(corpo, $"{im.Id}.png", "image/png", ct).ConfigureAwait(false), png));
            }

            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            var clinica = ClinicaNoDocumento.De(config);
            var cabecalho = await FichaDoDocumento.CabecalhoAsync(Dados, pacienteId, Hoje, ct).ConfigureAwait(false);
            // UM PDF por exame (dono, 28/11/2026): uma página por série, a grade densa (automático até 4×5), na ordem da leitura.
            var paginas = RegrasDoExameDicom.PaginasPorSerie(guardadas.Select(g => (serieDe[g.Imagem.Id].Id, serieDe[g.Imagem.Id].Rotulo,
                new ImagemParaPdf(g.Png, g.Imagem.Legenda))).ToList(), escolha.ImagensPorFolha);
            var bytes = pdf.Gerar(new FolhaParaPdf(clinica.Nome, LinhaDaClinica(clinica), clinica.Rodape, cabecalho, descricao, modalidades, estudo.Data,
                estudo.NumeroDoExame, paginas, Agora));
            if (bytes.LongLength > AnexoDoPaciente.TamanhoMaximoGerado)
            {
                throw new RegraVioladaException("O PDF passaria do limite: marque menos imagens.", "imagens");
            }

            using var corpoDoPdf = new MemoryStream(bytes, writable: false);
            var arquivoDoPdf = await arquivos.GuardarAsync(corpoDoPdf, NomeDoPdf(descricao, estudo.Data), "application/pdf", ct).ConfigureAwait(false);
            var anexo = AnexoDoPaciente.Registrar(pacienteId, i.AtendimentoId, TipoDeAnexo.Imagem, $"{descricao} (imagens em PDF)", estudo.Data is { } d && d <= Hoje ? d : null,
                arquivoDoPdf.Chave, arquivoDoPdf.NomeOriginal, arquivoDoPdf.TipoDeConteudo, arquivoDoPdf.Tamanho, arquivoDoPdf.Sha256, Hoje, Autor, Agora,
                AnexoDoPaciente.TamanhoMaximoGerado);
            Dados.Adicionar(anexo);
            var exame = ExameDicom.Guardar(pacienteId, i.AtendimentoId, descricao, modalidades, estudo.Data, escolha.ImagensPorFolha, anexo.Id, escolha.EnviarAoPortal,
                !conferencia.Bate, conferencia.NomeNoExame, Autor, Agora, estudo.NumeroDoExame);
            foreach (var g in guardadas)
            {
                exame.AdicionarImagem(g.Arquivo.Chave, g.Imagem.Legenda, g.Imagem.Largura, g.Imagem.Altura, serieDe[g.Imagem.Id].Rotulo);
            }

            Dados.Adicionar(exame);
            if (!conferencia.Bate)
            {
                Auditar("dicom.paciente-diferente-confirmado", nameof(ExameDicom), exame.Id,
                    $"Exame guardado na ficha de {conferencia.NomeNaFicha} com o nome {conferencia.NomeNoExame} no DICOM, confirmado por quem guardou");
            }

            Auditar("dicom.guardado", nameof(ExameDicom), exame.Id,
                $"Exame de imagem guardado na ficha: {escolhidas.Count} {(escolhidas.Count == 1 ? "imagem" : "imagens")}, {paginas.Count} "
                + $"{(paginas.Count == 1 ? "folha" : "folhas")}{(escolha.EnviarAoPortal ? ", enviado ao portal do paciente" : string.Empty)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            fila.Remover(i.Id);
            return new ExameDicomGuardado(exame.Id, anexo.Id, escolhidas.Count, paginas.Count, escolha.EnviarAoPortal);
        }, ct);

    public Task<Resultado> CancelarAsync(Guid importacaoId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Anexar, () =>
        {
            if (Minha(importacaoId) is { } i)
            {
                fila.Remover(i.Id);
            }

            return Task.CompletedTask;
        }, ct);

    public async Task<SugestaoDePacienteDicom?> SugerirPacienteAsync(Guid importacaoId, CancellationToken ct = default)
    {
        if (Minha(importacaoId) is not { Situacao: SituacaoDaImportacaoDicom.Pronta, Leitura: { } l })
        {
            return null;
        }

        var noExame = RegrasDoExameDicom.NomeLegivel(l.NomeNoExame);
        var candidatos = new List<PacienteCandidatoDicom>();
        if (noExame is not null && l.NascimentoNoExame is { } nasc)
        {
            // Pelo nascimento (indexado) e, entre esses, pelo nome sem acento e em qualquer ordem.
            var mesmoDia = await Dados.ListarAsync(
                from p in Dados.Ler<Paciente>().Where(p => p.DataDeNascimento == nasc && p.MescladoNoId == null)
                join c in Dados.Ler<Contraparte>().Where(c => c.Ativa) on p.Id equals c.Id
                select new { c.Id, c.Nome, p.DataDeNascimento, c.Documento }, ct).ConfigureAwait(false);
            var batem = mesmoDia.Where(c => RegrasDoExameDicom.PacienteBate(l.NomeNoExame, nasc, c.Nome, c.DataDeNascimento)).ToList();

            // O que separa os homônimos: o CPF mascarado e o último atendimento (o dia do último agendamento atendido ou com chegada).
            var ids = batem.Select(c => c.Id).ToArray();
            var hoje = Hoje;
            var ultimos = ids.Length == 0 ? [] : await Dados.ListarAsync(Dados.Ler<Agendamento>()
                .Where(x => ids.Contains(x.PacienteId) && x.Data <= hoje
                    && (x.Situacao == SituacaoDoAgendamento.Atendido || x.Situacao == SituacaoDoAgendamento.Chegou || x.Situacao == SituacaoDoAgendamento.EmAtendimento))
                .GroupBy(x => x.PacienteId).Select(g => new { PacienteId = g.Key, Ultimo = g.Max(x => x.Data) }), ct).ConfigureAwait(false);
            candidatos = batem.Select(c => new PacienteCandidatoDicom(c.Id, c.Nome, c.DataDeNascimento, RegrasDoExameDicom.CpfMascarado(c.Documento),
                    ultimos.FirstOrDefault(u => u.PacienteId == c.Id)?.Ultimo))
                .OrderBy(c => c.Nome, StringComparer.Ordinal).ThenByDescending(c => c.UltimoAtendimento).ToList();
        }

        var sugerido = candidatos.Count == 1 ? candidatos[0] : null;
        var deQuem = noExame is null ? "Este exame não traz o nome do paciente."
            : $"Este exame é de {noExame.ToUpperInvariant()}{(l.NascimentoNoExame is { } n ? $" (nasc. {n:dd/MM/yyyy})" : string.Empty)}.";
        var frase = sugerido is not null ? $"{deQuem} É {sugerido.Nome} da clínica?"
            : candidatos.Count > 1 ? $"{deQuem} Há {candidatos.Count} pacientes com esse nome e nascimento: escolha qual."
            : $"{deQuem} Nenhum paciente da clínica bate com o nome e o nascimento: escolha na busca ou cadastre na hora.";
        return new SugestaoDePacienteDicom(noExame, l.NascimentoNoExame, l.IdNoExame, sugerido?.PacienteId, candidatos, frase);
    }

    public Task<Resultado> EscolherPacienteAsync(Guid importacaoId, Guid pacienteId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoConsultorio.Anexar, async () =>
        {
            var i = Minha(importacaoId) ?? throw new RegraVioladaException("A importação não existe mais (passou de 2 horas ou foi cancelada): envie o zip de novo.", "importacao");
            await ObterAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId && c.Tipo == TipoDeContraparte.Paciente), "Paciente não encontrado: recarregue a tela.",
                "paciente", ct).ConfigureAwait(false);
            if (i.AtendimentoId is not null && i.PacienteId != pacienteId)
            {
                throw new RegraVioladaException("Do atendimento, o exame é do paciente dele.", "paciente");
            }

            i.PacienteId = pacienteId;
        }, ct);

    public async Task<IReadOnlyList<ExameDicomRecente>> RecentesAsync(int quantos = 30, CancellationToken ct = default)
    {
        var leProntuario = await LeProntuarioInternoAsync(ct).ConfigureAwait(false);
        if (!leProntuario && !Usuario.Pode(PermissoesDoConsultorio.Anexar))
        {
            return [];
        }

        var eu = Usuario.Id;
        var consulta = Dados.Ler<ExameDicom>().Where(e => leProntuario || e.GuardadoPorId == eu);
        var linhas = await Dados.ListarAsync(
            (from e in consulta
             join c in Dados.Ler<Contraparte>() on e.PacienteId equals c.Id
             orderby e.GuardadoEm descending
             select new
             {
                 e.Id, e.PacienteId, c.Nome, e.Descricao, e.Modalidade, e.DataDoExame, Imagens = Dados.Ler<ImagemDoExameDicom>().Count(x => x.ExameId == e.Id), e.NoPortal,
                 e.GuardadoPorNome, e.GuardadoEm,
             }).Take(Math.Clamp(quantos, 1, 200)), ct).ConfigureAwait(false);
        return linhas.Select(x => new ExameDicomRecente(x.Id, x.PacienteId, x.Nome, x.Descricao, x.Modalidade, x.DataDoExame, x.Imagens, x.NoPortal, x.GuardadoPorNome,
            x.GuardadoEm)).ToList();
    }

    public async Task<IReadOnlyList<ExameDicomNaLista>> ExamesAsync(Guid pacienteId, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return [];
        }

        var exames = await Dados.ListarAsync(Dados.Ler<ExameDicom>().Where(e => e.PacienteId == pacienteId).OrderByDescending(e => e.GuardadoEm)
            .Select(e => new { e.Id, e.Descricao, e.Modalidade, e.DataDoExame, Imagens = Dados.Ler<ImagemDoExameDicom>().Count(x => x.ExameId == e.Id), e.ImagensPorFolha, e.AnexoDoPdfId, e.NoPortal, e.GuardadoPorNome, e.GuardadoEm }), ct)
            .ConfigureAwait(false);
        return exames.Select(e => new ExameDicomNaLista(e.Id, e.Descricao, e.Modalidade, e.DataDoExame, e.Imagens, e.ImagensPorFolha, e.AnexoDoPdfId, e.NoPortal,
            e.GuardadoPorNome, e.GuardadoEm)).ToList();
    }

    public async Task<FolhaDoExameDicom?> FolhaAsync(Guid exameId, CancellationToken ct = default)
    {
        if (await ExameParaLerAsync(exameId, "Folha do exame de imagem", ct).ConfigureAwait(false) is not { } e)
        {
            return null;
        }

        var cabecalho = await FichaDoDocumento.CabecalhoAsync(Dados, e.PacienteId, Hoje, ct).ConfigureAwait(false);
        var guardadas = await Dados.ListarAsync(Dados.Ler<ImagemDoExameDicom>().Where(x => x.ExameId == e.Id).OrderBy(x => x.Ordem), ct).ConfigureAwait(false);
        var paginas = RegrasDoExameDicom.PaginasPorSerie(guardadas.Select(x => (x.Serie ?? "Imagens", x.Serie ?? "Imagens",
            new ImagemNaFolhaDicom(x.Ordem, UrlDeImagem(e.Id, x.Ordem), x.Legenda, x.Largura, x.Altura))).ToList(), e.ImagensPorFolha);
        return new FolhaDoExameDicom(e.Id, e.PacienteId, cabecalho, e.Descricao, e.Modalidade, e.DataDoExame, e.ImagensPorFolha,
            paginas.Select(p => new PaginaDoExameDicom(p.Serie, p.Colunas, p.Linhas, p.Imagens)).ToList(), e.NumeroDoExame);
    }

    public async Task<Stream?> ImagemAsync(Guid exameId, int ordem, CancellationToken ct = default)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var chave = await Dados.PrimeiroAsync(Dados.Ler<ImagemDoExameDicom>().Where(x => x.ExameId == exameId && x.Ordem == ordem).Select(x => x.Chave), ct)
            .ConfigureAwait(false);
        return chave is null ? null : await arquivos.AbrirAsync(chave, ct).ConfigureAwait(false);
    }

    public async Task<Stream?> PdfAsync(Guid exameId, CancellationToken ct = default)
    {
        if (await ExameParaLerAsync(exameId, "PDF do exame de imagem", ct).ConfigureAwait(false) is not { } e)
        {
            return null;
        }

        var chave = await Dados.PrimeiroAsync(Dados.Ler<AnexoDoPaciente>().Where(a => a.Id == e.AnexoDoPdfId).Select(a => a.Chave), ct).ConfigureAwait(false);
        return chave is null ? null : await arquivos.AbrirAsync(chave, ct).ConfigureAwait(false);
    }

    /// <summary>A importação, só para quem a enviou (as miniaturas ainda não são prontuário de ninguém mais).</summary>
    private ImportacaoDicom? Minha(Guid importacaoId) =>
        Usuario.Pode(PermissoesDoConsultorio.Anexar) && fila.Obter(importacaoId) is { } i && i.UsuarioId == Usuario.Id ? i : null;

    private async Task<ExameDicom?> ExameParaLerAsync(Guid exameId, string detalhe, CancellationToken ct)
    {
        if (!await LeProntuarioInternoAsync(ct).ConfigureAwait(false))
        {
            return null;
        }

        var e = await Dados.PrimeiroAsync(Dados.Ler<ExameDicom>().Where(x => x.Id == exameId), ct).ConfigureAwait(false);
        if (e is null)
        {
            return null;
        }

        RegistrarLeitura(e.PacienteId, OndeFoiLido.Anexo, e.Id, detalhe);
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return e;
    }

    private async Task<ConferenciaDoPacienteDicom> ConferirAsync(Guid pacienteId, LeituraDoExameDicom leitura, CancellationToken ct)
    {
        var nome = await Dados.PrimeiroAsync(Dados.Ler<Contraparte>().Where(c => c.Id == pacienteId).Select(c => c.Nome), ct).ConfigureAwait(false) ?? "Paciente";
        var nascimento = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(p => p.Id == pacienteId).Select(p => p.DataDeNascimento), ct).ConfigureAwait(false);
        var noExame = RegrasDoExameDicom.NomeLegivel(leitura.NomeNoExame);
        var bate = RegrasDoExameDicom.PacienteBate(leitura.NomeNoExame, leitura.NascimentoNoExame, nome, nascimento);
        return new ConferenciaDoPacienteDicom(bate, noExame, leitura.NascimentoNoExame, nome, nascimento,
            bate ? null : RegrasDoExameDicom.AvisoDePacienteDiferente(noExame ?? "outra pessoa", leitura.NascimentoNoExame, nome, nascimento));
    }

    /// <summary>Copia o zip do HTTP para a pasta da importação, contando os bytes: passou de 500 MB, para e recusa.</summary>
    private static async Task CopiarComLimiteAsync(Stream origem, string destino, CancellationToken ct)
    {
        await using var arquivo = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long total = 0;
        int lidos;
        while ((lidos = await origem.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += lidos;
            if (total > RegrasDoExameDicom.ZipMaximo)
            {
                throw new RegraVioladaException("O zip passa de 500 MB: envie o exame em partes (uma série por zip).", "arquivo");
            }

            await arquivo.WriteAsync(buffer.AsMemory(0, lidos), ct).ConfigureAwait(false);
        }

        if (total == 0)
        {
            throw new RegraVioladaException("O arquivo está vazio.", "arquivo");
        }
    }

    private static string? LinhaDaClinica(ClinicaNoDocumento c)
    {
        var linha = string.Join(" · ", new[] { c.Endereco, c.Telefone }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return linha.Length == 0 ? null : linha;
    }

    private static string NomeDoPdf(string descricao, DateOnly? data)
    {
        var limpo = new string(descricao.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
        limpo = limpo.Length == 0 ? "exame" : limpo.Length > 60 ? limpo[..60] : limpo;
        return $"{limpo}{(data is { } d ? $"-{d:yyyy-MM-dd}" : string.Empty)}.pdf";
    }
}
