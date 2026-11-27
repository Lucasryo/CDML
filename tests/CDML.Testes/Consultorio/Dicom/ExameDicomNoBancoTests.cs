using System.Text;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Dicom;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Integracoes.Dicom;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.Dicom;

/// <summary>
/// Imagens DICOM em PDF (v84) sobre o motor e um PostgreSQL de verdade, com DICOM inventado: o zip vira importação, o segundo plano
/// lê, a conferência do paciente avisa e pede confirmação, e o guardar deixa na ficha as imagens escolhidas e o PDF (anexo), com a
/// trilha; a folha e o PDF leem-se como prontuário; o portal mostra o exame enviado. A pasta temporária some.
/// </summary>
public sealed class ExameDicomNoBancoTests
{
    private static readonly Guid Enviou = Guid.NewGuid();

    private static readonly string[] Permissoes =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDoConsultorio.Anexar, PermissoesDoConsultorio.VerProntuario,
        PermissoesDoConsultorio.VerTodos,
    ];

    [FatoComBanco]
    public async Task O_zip_vira_miniaturas_o_paciente_e_conferido_e_o_exame_fica_na_ficha_com_o_pdf_e_no_portal()
    {
        ProcessadorDeExameDicom.Preparar();
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 12));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Fictícia", Permissoes, Enviou);
        var cadastro = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Helena Inventada Prado", null, new DateOnly(1985, 3, 14), null,
            SexoDoPaciente.Feminino, "(00) 90000-0101", null, null, null, false, false, false, null, null, null, null, null, null));
        cadastro.Sucesso.Should().BeTrue(cadastro.Mensagem);
        var paciente = cadastro.Valor;

        var pastaDaFila = Path.Combine(Path.GetTempPath(), "cdml-dicom-banco-" + Guid.NewGuid().ToString("N"));
        var fila = new FilaDeExamesDicom(pastaDaFila);
        var servico = new ServicoDeExamesDicom(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, fila, new PdfDoExameDicom());
        try
        {
            // O que não é zip é recusado na porta.
            (await servico.ReceberAsync(paciente, null, new MemoryStream([1, 2, 3]), "exame.pdf")).Campo.Should().Be("arquivo");

            // O DICOM diz outro paciente (fictício): a importação avisa e o guardar pede confirmação.
            var zip = DicomFicticio.Zip(("S1/IM1", DicomFicticio.Cinza16("1", 1)), ("S1/IM2", DicomFicticio.Cinza16("1", 2)), ("S2/IM1", DicomFicticio.Rgb("2", 1)));
            var recebido = await servico.ReceberAsync(paciente, null, new MemoryStream(zip), "exame.zip");
            recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
            var importacao = fila.Obter(recebido.Valor)!;
            await FilaDeExamesDicom.ProcessarAsync(importacao, new ProcessadorDeExameDicom(), CancellationToken.None);
            File.Exists(importacao.ArquivoZip).Should().BeFalse("o zip original não fica");

            var naTela = (await servico.ImportacaoAsync(recebido.Valor))!;
            naTela.Situacao.Should().Be(SituacaoDaImportacaoDicom.Pronta, naTela.Erro);
            naTela.ArquivosLidos.Should().Be(3);
            var conferencia = naTela.Conferencia!;
            (conferencia.Bate, conferencia.NomeNoExame, conferencia.NomeNaFicha).Should().Be((false, "PACIENTE FICTICIA", "Helena Inventada Prado"));
            conferencia.Aviso.Should().StartWith("O exame é de PACIENTE FICTICIA (nasc. 10/03/1990); a ficha é de HELENA INVENTADA PRADO (nasc. 14/03/1985).");
            var imagens = naTela.Estudos.Single().Series.SelectMany(s => s.Imagens).ToList();
            imagens.Should().HaveCount(3).And.OnlyContain(i => i.MarcadaPorPadrao);
            await using (var miniatura = (await servico.MiniaturaAsync(recebido.Valor, imagens[0].Id))!)
            {
                miniatura.ReadByte().Should().Be(137, "é um PNG");
            }

            // Outra pessoa não vê a importação de quem enviou.
            a.Usuario.Entrar("Outra Pessoa Fictícia", Permissoes, Guid.NewGuid());
            (await servico.ImportacaoAsync(recebido.Valor)).Should().BeNull();
            a.Usuario.Entrar("Joana Fictícia", Permissoes, Enviou);

            var escolha = new EscolhaDoExameDicom(imagens.Select(i => i.Id).ToList(), 2, null, false, true);
            var semConfirmar = await servico.GuardarAsync(recebido.Valor, escolha);
            (semConfirmar.Sucesso, semConfirmar.Campo).Should().Be((false, "paciente"));
            (await a.Banco().Set<ExameDicom>().CountAsync()).Should().Be(0, "nada pela metade");

            var guardado = await servico.GuardarAsync(recebido.Valor, escolha with { ConfirmouPacienteDiferente = true });
            guardado.Sucesso.Should().BeTrue(guardado.Mensagem);
            (guardado.Valor!.Imagens, guardado.Valor.Paginas, guardado.Valor.EnviadoAoPortal).Should().Be((3, 2, true));
            Directory.Exists(importacao.Pasta).Should().BeFalse("guardado, a pasta temporária some");
            fila.Obter(recebido.Valor).Should().BeNull();

            var banco = a.Banco();
            var exame = await banco.Set<ExameDicom>().SingleAsync();
            (exame.Descricao, exame.Modalidade, exame.DataDoExame, exame.PacienteDiferenteConfirmado, exame.NomeNoExame)
                .Should().Be(("Exame fictício de teste", "CT, US", (DateOnly?)new DateOnly(2026, 11, 10), true, "PACIENTE FICTICIA"));
            (await banco.Set<ImagemDoExameDicom>().Where(i => i.ExameId == exame.Id).OrderBy(i => i.Ordem).Select(i => i.Ordem).ToListAsync()).Should().Equal(1, 2, 3);
            var anexo = await banco.Set<AnexoDoPaciente>().SingleAsync(x => x.Id == exame.AnexoDoPdfId);
            (anexo.Tipo, anexo.TipoDeConteudo, anexo.PacienteId).Should().Be((TipoDeAnexo.Imagem, "application/pdf", paciente));
            (await banco.Set<RegistroDeAuditoria>().Where(r => r.Acao.StartsWith("dicom.")).Select(r => r.Acao).ToListAsync())
                .Should().BeEquivalentTo(["dicom.importado", "dicom.paciente-diferente-confirmado", "dicom.guardado"]);

            // A ficha: a lista, a folha paginada, a imagem e o PDF (como prontuário, com o registro de leitura).
            (await servico.ExamesAsync(paciente)).Should().ContainSingle(e => e.Imagens == 3 && e.NoPortal && e.GuardadoPor == "Joana Fictícia");
            var folha = (await servico.FolhaAsync(exame.Id))!;
            folha.Paginas.Select(p => p.Imagens.Count).Should().Equal(2, 1); // uma página por série: a 1 tem 2 imagens, a 2 tem 1
            folha.Paginas[0].Imagens[0].Url.Should().Be($"/consultorio/dicom/exame/{exame.Id}/imagem/1.png");
            folha.DadosDoPaciente.Should().Contain(c => c.Rotulo == "Nome do paciente" && c.Valor == "Helena Inventada Prado");
            await using (var imagem = (await servico.ImagemAsync(exame.Id, 3))!)
            {
                imagem.ReadByte().Should().Be(137);
            }

            byte[] pdf;
            await using (var s = (await servico.PdfAsync(exame.Id))!)
            using (var m = new MemoryStream())
            {
                await s.CopyToAsync(m);
                pdf = m.ToArray();
            }

            Encoding.Latin1.GetString(pdf).Should().StartWith("%PDF").And.Contain("Helena Inventada Prado").And.Contain("(Página 2 de 2)");
            (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == exame.Id)).Should().BeGreaterThan(0);

            // O portal: o exame aparece nos documentos e o PDF abre só para o próprio paciente.
            var portal = a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>();
            (await portal.DocumentosAsync(paciente)).Should().ContainSingle(d => d.Tipo == "imagens" && d.Id == exame.Id);
            (await ExamesDicomNoPortal.PdfAsync(a.Servico<IDadosDoFinanceiro>(), a.Arquivos, paciente, exame.Id, CancellationToken.None)).Should().NotBeNull();
            (await ExamesDicomNoPortal.PdfAsync(a.Servico<IDadosDoFinanceiro>(), a.Arquivos, Guid.NewGuid(), exame.Id, CancellationToken.None)).Should().BeNull();

            // Sem a permissão de anexar, ninguém importa; sem o prontuário, ninguém lê.
            a.Usuario.Entrar("Sem permissão", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
            (await servico.ReceberAsync(paciente, null, new MemoryStream(zip), "exame.zip")).Sucesso.Should().BeFalse();
            (await servico.FolhaAsync(exame.Id)).Should().BeNull();
            (await servico.PdfAsync(exame.Id)).Should().BeNull();
        }
        finally
        {
            if (Directory.Exists(pastaDaFila)) Directory.Delete(pastaDaFila, true);
        }
    }

    [FatoComBanco]
    public async Task Sem_paciente_o_dicom_sugere_o_da_clinica_o_empate_pede_escolha_e_os_recentes_listam_todos()
    {
        // Dono (27/11): "um botão para importar exame DICOM fora do atendimento também". O zip sobe primeiro; o DICOM sugere o paciente.
        ProcessadorDeExameDicom.Preparar();
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 12));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Fictícia", Permissoes, Enviou);
        async Task<Guid> PacienteAsync(string nome, DateOnly nasc, string fone, string? cpf = null)
        {
            var r = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, nasc, cpf, SexoDoPaciente.Feminino, fone, null, null, null,
                false, false, false, null, null, null, null, null, null, ConfirmarHomonimo: true));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var certa = await PacienteAsync("Paciente Fictícia", new DateOnly(1990, 3, 10), "(00) 90000-0201");
        await PacienteAsync("Paciente Fictícia", new DateOnly(1991, 3, 10), "(00) 90000-0202"); // mesmo nome, outro nascimento

        var pastaDaFila = Path.Combine(Path.GetTempPath(), "cdml-dicom-banco-" + Guid.NewGuid().ToString("N"));
        var fila = new FilaDeExamesDicom(pastaDaFila);
        var servico = new ServicoDeExamesDicom(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, fila, new PdfDoExameDicom());
        try
        {
            async Task<Guid> ImportarAsync()
            {
                var r = await servico.ReceberAsync(null, null, new MemoryStream(DicomFicticio.Zip(("S1/IM1", DicomFicticio.Cinza16("1", 1)))), "exame.zip");
                r.Sucesso.Should().BeTrue(r.Mensagem);
                await FilaDeExamesDicom.ProcessarAsync(fila.Obter(r.Valor)!, new ProcessadorDeExameDicom(), CancellationToken.None);
                return r.Valor;
            }

            var id = await ImportarAsync();
            (await servico.ImportacaoAsync(id))!.Conferencia.Should().BeNull("sem paciente ainda não há o que conferir");
            var sugestao = (await servico.SugerirPacienteAsync(id))!;
            (sugestao.SugeridoId, sugestao.NomeNoExame, sugestao.NascimentoNoExame).Should().Be(((Guid?)certa, "PACIENTE FICTICIA", (DateOnly?)new DateOnly(1990, 3, 10)));
            sugestao.Frase.Should().Be("Este exame é de PACIENTE FICTICIA (nasc. 10/03/1990). É Paciente Fictícia da clínica?");

            var imagens = (await servico.ImportacaoAsync(id))!.Estudos.Single().Series.Single().Imagens.Select(i => i.Id).ToList();
            var escolha = new EscolhaDoExameDicom(imagens, 1, "Raio X fictício", false, false);
            (await servico.GuardarAsync(id, escolha)).Campo.Should().Be("paciente", "sem confirmar de quem é, não guarda");
            (await servico.EscolherPacienteAsync(id, certa)).Sucesso.Should().BeTrue();
            (await servico.ImportacaoAsync(id))!.Conferencia!.Bate.Should().BeTrue();
            var guardado = await servico.GuardarAsync(id, escolha);
            guardado.Sucesso.Should().BeTrue(guardado.Mensagem);

            // Empate: outro cadastro com o mesmo nome e nascimento (homônimo) → nenhuma sugestão, os dois para escolher.
            // CPF de exemplo público (de documentação), só para separar os homônimos.
            await PacienteAsync("Paciente Fictícia", new DateOnly(1990, 3, 10), "(00) 90000-0203", "529.982.247-25");
            var empate = (await servico.SugerirPacienteAsync(await ImportarAsync()))!;
            (empate.SugeridoId, empate.Candidatos.Count).Should().Be(((Guid?)null, 2));
            empate.Frase.Should().EndWith("Há 2 pacientes com esse nome e nascimento: escolha qual.");
            empate.Candidatos.Select(c => c.CpfMascarado).Should().BeEquivalentTo([null, "***.982.247-**"], "o CPF mascarado separa os homônimos");
            empate.Candidatos.Should().OnlyContain(c => c.UltimoAtendimento == null, "nenhum dos dois foi atendido");

            var recentes = await servico.RecentesAsync();
            recentes.Should().ContainSingle(r => r.Id == guardado.Valor!.ExameId && r.Paciente == "Paciente Fictícia" && r.Descricao == "Raio X fictício" && r.Imagens == 1);
            a.Usuario.Entrar("Sem permissão", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
            (await servico.RecentesAsync()).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(pastaDaFila)) Directory.Delete(pastaDaFila, true);
        }
    }

    [FatoComBanco]
    public async Task Um_zip_de_40_imagens_em_3_series_vira_um_pdf_so_com_uma_pagina_por_serie_e_a_grade_densa()
    {
        // Dono, 28/11: "está sendo 1 PDF para cada imagem, quando deveria aparecer mais imagens em um único arquivo".
        ProcessadorDeExameDicom.Preparar();
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 12));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Fictícia", Permissoes, Enviou);
        var cadastro = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Fictícia", null, new DateOnly(1990, 3, 10), null,
            SexoDoPaciente.Feminino, "(00) 90000-0301", null, null, null, false, false, false, null, null, null, null, null, null));
        cadastro.Sucesso.Should().BeTrue(cadastro.Mensagem);

        var pastaDaFila = Path.Combine(Path.GetTempPath(), "cdml-dicom-banco-" + Guid.NewGuid().ToString("N"));
        var fila = new FilaDeExamesDicom(pastaDaFila);
        var servico = new ServicoDeExamesDicom(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, fila, new PdfDoExameDicom());
        try
        {
            var arquivos = new List<(string, byte[])>();
            foreach (var (serie, quantas) in new[] { ("1", 4), ("2", 12), ("3", 24) })
            {
                for (var n = 1; n <= quantas; n++)
                {
                    arquivos.Add(($"S{serie}/IM{n}", DicomFicticio.Cinza16(serie, n, "MR", acesso: "ACC-FICT-40", lado: 32)));
                }
            }

            var recebido = await servico.ReceberAsync(cadastro.Valor, null, new MemoryStream(DicomFicticio.Zip([.. arquivos])), "exame.zip");
            recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
            await FilaDeExamesDicom.ProcessarAsync(fila.Obter(recebido.Valor)!, new ProcessadorDeExameDicom(), CancellationToken.None);
            var naTela = (await servico.ImportacaoAsync(recebido.Valor))!;
            var estudo = naTela.Estudos.Should().ContainSingle().Subject;
            (estudo.NumeroDoExame, estudo.Series.Count, estudo.Series.Sum(x => x.Imagens.Count)).Should().Be(("ACC-FICT-40", 3, 40));
            estudo.Series[1].Rotulo.Should().Be("Série 2 · Série fictícia 2");

            var guardado = await servico.GuardarAsync(recebido.Valor, new EscolhaDoExameDicom(estudo.Series.SelectMany(x => x.Imagens).Select(x => x.Id).ToList(),
                RegrasDoExameDicom.Automatico, null, true, false));
            guardado.Sucesso.Should().BeTrue(guardado.Mensagem);
            (guardado.Valor!.Imagens, guardado.Valor.Paginas).Should().Be((40, 4));

            var banco = a.Banco();
            (await banco.Set<ExameDicom>().CountAsync()).Should().Be(1, "um exame");
            (await banco.Set<AnexoDoPaciente>().CountAsync(x => x.TipoDeConteudo == "application/pdf")).Should().Be(1, "UM PDF por exame, não um por imagem");
            var exame = await banco.Set<ExameDicom>().SingleAsync();
            exame.NumeroDoExame.Should().Be("ACC-FICT-40");

            var folha = (await servico.FolhaAsync(exame.Id))!;
            folha.NumeroDoExame.Should().Be("ACC-FICT-40");
            folha.Paginas.Select(p => (p.Serie, p.Colunas, p.Linhas, p.Imagens.Count)).Should().Equal(
                ("Série 1 · Série fictícia 1", 2, 2, 4), ("Série 2 · Série fictícia 2", 4, 5, 12),
                ("Série 3 · Série fictícia 3 (1/2)", 4, 5, 20), ("Série 3 · Série fictícia 3 (2/2)", 4, 5, 4));
            folha.Paginas[0].Imagens.Select(i => i.Legenda).Should().Equal("S1 · 1", "S1 · 2", "S1 · 3", "S1 · 4");

            await using var s = (await servico.PdfAsync(exame.Id))!;
            using var m = new MemoryStream();
            await s.CopyToAsync(m);
            var texto = Encoding.Latin1.GetString(m.ToArray());
            texto.Should().Contain("/Count 4").And.Contain("(Página 4 de 4)").And.Contain("Nº ACC-FICT-40");
            System.Text.RegularExpressions.Regex.Matches(texto, "/Subtype /Image").Count.Should().Be(40, "as 40 imagens, no mesmo arquivo");
            if (Environment.GetEnvironmentVariable("CDML_DICOM_PDF_SAIDA") is { Length: > 0 } saida)
            {
                await File.WriteAllBytesAsync(saida, m.ToArray());
            }
        }
        finally
        {
            if (Directory.Exists(pastaDaFila)) Directory.Delete(pastaDaFila, true);
        }
    }
}
