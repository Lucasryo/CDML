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
/// v118 (A8, "errei, e agora?"): o exame de imagem guardado no paciente errado. Antes, depois de guardar, ninguém movia nem removia, e
/// com "Enviar ao portal" ligado o outro paciente via. Agora quem guardou (ou o Master) move para o paciente certo, com o PDF refeito
/// no nome dele, ou remove com motivo; os dois tiram do portal e ficam na trilha. Sobre o motor e um PostgreSQL de verdade, com DICOM
/// e pacientes inventados.
/// </summary>
public sealed class CorrigirExameDicomNoBancoTests
{
    private static readonly Guid Guardou = Guid.NewGuid();

    private static readonly string[] Permissoes =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDoConsultorio.Anexar, PermissoesDoConsultorio.VerProntuario,
        PermissoesDoConsultorio.VerTodos,
    ];

    [FatoComBanco]
    public async Task Quem_guardou_move_para_o_paciente_certo_com_o_pdf_refeito_e_o_errado_deixa_de_ver_inclusive_no_portal()
    {
        await using var c = await CenarioAsync();
        var (a, servico, exame, errado, certo) = (c.A, c.Servico, c.Exame, c.Errado, c.Certo);
        var pdfAntigo = (await a.Banco().Set<ExameDicom>().SingleAsync()).AnexoDoPdfId;

        var r = await servico.MoverAsync(exame, certo, "Guardado no paciente errado (homônimo)");
        r.Sucesso.Should().BeTrue(r.Mensagem);

        (await servico.ExamesAsync(errado)).Should().BeEmpty("saiu da ficha do paciente errado");
        (await servico.ExamesAsync(certo)).Should().ContainSingle(e => e.Id == exame && !e.NoPortal, "chega ao certo fora do portal");
        var banco = a.Banco();
        var movido = await banco.Set<ExameDicom>().SingleAsync();
        (movido.PacienteId, movido.AtendimentoId, movido.NoPortal).Should().Be((certo, (Guid?)null, false));
        movido.AnexoDoPdfId.Should().NotBe(pdfAntigo, "o PDF é refeito no nome do paciente certo");
        var antigo = await banco.Set<AnexoDoPaciente>().SingleAsync(x => x.Id == pdfAntigo);
        (antigo.Apagado, antigo.PacienteId).Should().Be((true, errado), "o PDF antigo sai da ficha do errado");
        antigo.MotivoDaExclusao.Should().Contain("Guardado no paciente errado");
        (await banco.Set<AnexoDoPaciente>().SingleAsync(x => x.Id == movido.AnexoDoPdfId)).PacienteId.Should().Be(certo);

        // O PDF e a folha saem no nome do certo; o nome do errado não aparece mais.
        var pdf = Encoding.Latin1.GetString(await LerAsync((await servico.PdfAsync(exame))!));
        pdf.Should().StartWith("%PDF").And.Contain("Bruna Certa Ficticia").And.NotContain("Helena Errada Ficticia");
        (await servico.FolhaAsync(exame))!.DadosDoPaciente.Should().Contain(x => x.Rotulo == "Nome do paciente" && x.Valor == "Bruna Certa Ficticia");

        // O portal do errado não vê mais (nem pelo endereço do PDF), e o certo só vê quando alguém enviar.
        var portal = a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>();
        (await portal.DocumentosAsync(errado)).Should().NotContain(d => d.Id == exame);
        (await ExamesDicomNoPortal.PdfAsync(a.Servico<IDadosDoFinanceiro>(), a.Arquivos, errado, exame, CancellationToken.None)).Should().BeNull();
        (await portal.DocumentosAsync(certo)).Should().NotContain(d => d.Id == exame);

        var trilha = await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "dicom.movido").ToListAsync();
        trilha.Should().ContainSingle();
        (trilha[0].UsuarioNome, trilha[0].EntidadeId).Should().Be(("Joana Fictícia", exame));
        trilha[0].Resumo.Should().Contain("Helena Errada Ficticia").And.Contain("Bruna Certa Ficticia").And.Contain("retirado do portal").And.Contain("homônimo");

        // Mover de novo para o mesmo paciente não faz nada.
        (await servico.MoverAsync(exame, certo, "de novo")).Campo.Should().Be("paciente");
    }

    [FatoComBanco]
    public async Task Remover_pede_motivo_e_tira_o_exame_da_ficha_da_folha_do_pdf_dos_recentes_e_do_portal()
    {
        await using var c = await CenarioAsync();
        var (a, servico, exame, errado) = (c.A, c.Servico, c.Exame, c.Errado);

        var semMotivo = await servico.RemoverAsync(exame, "  ");
        (semMotivo.Sucesso, semMotivo.Campo).Should().Be((false, "motivo"));
        (await servico.ExamesAsync(errado)).Should().ContainSingle("sem motivo nada muda");

        var r = await servico.RemoverAsync(exame, "Exame de outro paciente");
        r.Sucesso.Should().BeTrue(r.Mensagem);

        (await servico.ExamesAsync(errado)).Should().BeEmpty();
        (await servico.RecentesAsync()).Should().NotContain(x => x.Id == exame);
        (await servico.FolhaAsync(exame)).Should().BeNull();
        (await servico.PdfAsync(exame)).Should().BeNull();
        (await servico.ImagemAsync(exame, 1)).Should().BeNull();
        var portal = a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>();
        (await portal.DocumentosAsync(errado)).Should().NotContain(d => d.Id == exame);
        (await ExamesDicomNoPortal.PdfAsync(a.Servico<IDadosDoFinanceiro>(), a.Arquivos, errado, exame, CancellationToken.None)).Should().BeNull();

        var banco = a.Banco();
        var removido = await banco.Set<ExameDicom>().SingleAsync();
        (removido.Removido, removido.MotivoDaRemocao, removido.RemovidoPorNome, removido.NoPortal).Should().Be((true, "Exame de outro paciente", "Joana Fictícia", false));
        (await banco.Set<AnexoDoPaciente>().SingleAsync(x => x.Id == removido.AnexoDoPdfId)).Apagado.Should().BeTrue("o PDF não volta para a lista de arquivos");
        (await banco.Set<RegistroDeAuditoria>().Where(x => x.Acao == "dicom.removido").Select(x => x.Resumo).SingleAsync())
            .Should().Contain("e do portal").And.Contain("Exame de outro paciente");

        (await servico.RemoverAsync(exame, "de novo")).Campo.Should().Be("exame");
        (await servico.MoverAsync(exame, c.Certo, "depois de removido")).Campo.Should().Be("exame");
    }

    [FatoComBanco]
    public async Task Outra_pessoa_que_anexa_nao_corrige_o_exame_que_nao_guardou_e_o_master_corrige()
    {
        await using var c = await CenarioAsync();
        var (a, servico, exame, errado, certo) = (c.A, c.Servico, c.Exame, c.Errado, c.Certo);

        a.Usuario.Entrar("Outra Pessoa Fictícia", Permissoes, Guid.NewGuid());
        (await servico.ExamesAsync(errado)).Should().ContainSingle(e => !e.PodeCorrigir, "a tela não oferece o menu");
        var mover = await servico.MoverAsync(exame, certo, "tentativa");
        (mover.Sucesso, mover.Campo).Should().Be((false, "exame"));
        mover.Mensagem.Should().Contain("Joana Fictícia");
        (await servico.RemoverAsync(exame, "tentativa")).Sucesso.Should().BeFalse();

        // Quem lê o prontuário mas não anexa também não corrige.
        a.Usuario.Entrar("Joana Fictícia", [PermissoesDoConsultorio.VerProntuario, PermissoesDoConsultorio.VerTodos], Guardou);
        (await servico.RemoverAsync(exame, "sem anexar")).Sucesso.Should().BeFalse();

        a.Usuario.Entrar("Master Exemplo", [.. Permissoes, PermissoesDoConsultorio.CorrigirExamesDeImagem], Guid.NewGuid());
        (await servico.ExamesAsync(errado)).Should().ContainSingle(e => e.PodeCorrigir);
        (await servico.MoverAsync(exame, certo, "Paciente errado, corrigido pelo Master")).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ExameDicom>().SingleAsync()).PacienteId.Should().Be(certo);
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao.StartsWith("dicom.") && x.Acao != "dicom.importado" && x.Acao != "dicom.guardado"
            && x.Acao != "dicom.paciente-diferente-confirmado").Select(x => x.Acao).ToListAsync()).Should().Equal("dicom.movido");
    }

    private sealed record Cenario(AmbienteComBanco A, ServicoDeExamesDicom Servico, Guid Exame, Guid Errado, Guid Certo, string Pasta) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            if (Directory.Exists(Pasta)) Directory.Delete(Pasta, true);
            await A.DisposeAsync();
        }
    }

    /// <summary>Um exame guardado por Joana na ficha de Helena (a errada), enviado ao portal; Bruna é a paciente certa.</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        ProcessadorDeExameDicom.Preparar();
        var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 12));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Fictícia", Permissoes, Guardou);
        var errado = await PacienteAsync(a, "Helena Errada Ficticia", new DateOnly(1985, 3, 14), "(00) 90000-0201");
        var certo = await PacienteAsync(a, "Bruna Certa Ficticia", new DateOnly(1990, 3, 10), "(00) 90000-0202");

        var pasta = Path.Combine(Path.GetTempPath(), "cdml-dicom-corrigir-" + Guid.NewGuid().ToString("N"));
        var fila = new FilaDeExamesDicom(pasta);
        var servico = new ServicoDeExamesDicom(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, fila, new PdfDoExameDicom());
        var zip = DicomFicticio.Zip(("S1/IM1", DicomFicticio.Cinza16("1", 1)), ("S2/IM1", DicomFicticio.Rgb("2", 1)));
        var recebido = await servico.ReceberAsync(errado, null, new MemoryStream(zip), "exame.zip");
        recebido.Sucesso.Should().BeTrue(recebido.Mensagem);
        await FilaDeExamesDicom.ProcessarAsync(fila.Obter(recebido.Valor)!, new ProcessadorDeExameDicom(), CancellationToken.None);
        var naTela = (await servico.ImportacaoAsync(recebido.Valor))!;
        var imagens = naTela.Estudos.Single().Series.SelectMany(s => s.Imagens).Select(i => i.Id).ToList();
        var guardado = await servico.GuardarAsync(recebido.Valor, new EscolhaDoExameDicom(imagens, 2, null, true, true));
        guardado.Sucesso.Should().BeTrue(guardado.Mensagem);
        var portal = a.Servico<CDML.Aplicacao.Portal.IServicoDoPortalDoPaciente>();
        (await portal.DocumentosAsync(errado)).Should().Contain(d => d.Id == guardado.Valor!.ExameId, "o defeito: o paciente errado via no portal");
        return new Cenario(a, servico, guardado.Valor!.ExameId, errado, certo, pasta);
    }

    private static async Task<Guid> PacienteAsync(AmbienteComBanco a, string nome, DateOnly nascimento, string fone)
    {
        var r = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente(nome, null, nascimento, null, SexoDoPaciente.Feminino, fone, null, null, null,
            false, false, false, null, null, null, null, null, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    private static async Task<byte[]> LerAsync(Stream s)
    {
        await using (s)
        {
            using var m = new MemoryStream();
            await s.CopyToAsync(m);
            return m.ToArray();
        }
    }
}
