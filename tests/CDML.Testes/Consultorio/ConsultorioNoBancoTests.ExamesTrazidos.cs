using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v100 (dono, 01/12/2026): "anexar exames no ato do agendamento ou na Recepção do dia, e o médico conseguir ver no atendimento",
/// no banco de verdade. O anexo fica ligado ao paciente e ao horário, com quem enviou e quando na trilha; o médico vê os do horário
/// no atendimento e cada abertura vai para "Quem leu o prontuário"; quem só anexa não lê o nome; sem permissão, nada; o arquivo
/// grande e o tipo errado são recusados; tirar pede motivo. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static ServicoDosExamesTrazidos ExamesTrazidos(AmbienteComBanco a) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos);

    private static readonly byte[] PdfFicticio = "%PDF-1.4 exame fictício trazido pelo paciente"u8.ToArray();

    private static readonly byte[] JpgFicticio = [0xFF, 0xD8, 0xFF, 0xE0, 0, 1, 2, 3];

    private static AnexoInformado Trazido(Cenario c, Guid agendamentoId, string nome, Guid? paciente = null) =>
        new(paciente ?? c.Paciente, null, TipoDeAnexo.ResultadoDeExame, Path.GetFileNameWithoutExtension(nome), null, nome, "application/octet-stream", agendamentoId);

    private static async Task<Guid> MarcadoAsync(Cenario c, int hora)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return marcado.Valor!.AgendamentoId;
    }

    [FatoComBanco]
    public async Task Exames_anexados_ao_agendar_e_na_recepcao_aparecem_no_atendimento_e_a_abertura_fica_em_quem_leu()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);

        // Ao agendar (o fim do guia): a recepção anexa um PDF ao horário.
        var noAgendar = await Atos(a).AnexarAsync(Trazido(c, ag, "hemograma-ficticio.pdf"), new MemoryStream(PdfFicticio));
        noAgendar.Sucesso.Should().BeTrue(noAgendar.Mensagem);

        // Na Recepção do dia, depois da chegada: uma foto do exame em papel.
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        var naRecepcao = await Atos(a).AnexarAsync(Trazido(c, ag, "foto-do-exame.jpg"), new MemoryStream(JpgFicticio));
        naRecepcao.Sucesso.Should().BeTrue(naRecepcao.Mensagem);

        // Quem só anexa vê quantos e quem enviou, nunca o nome do arquivo.
        var naTela = await ExamesTrazidos(a).DoAgendamentoAsync(ag);
        (naTela.PodeAnexar, naTela.PodeAbrir).Should().Be((true, false));
        naTela.Itens.Should().HaveCount(2).And.OnlyContain(x => x.Descricao == ServicoDosExamesTrazidos.SemAbrir && x.EnviadoPor == "Joana Recepção");
        var gravados = await a.Banco().Set<AnexoDoPaciente>().AsNoTracking().Where(x => x.AgendamentoId == ag).ToListAsync();
        gravados.Should().HaveCount(2).And.OnlyContain(x => x.PacienteId == c.Paciente && x.EnviadoPorNome == "Joana Recepção" && x.EnviadoEm != default);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.exame-trazido" && r.EntidadeId == ag))
            .Should().Be(2, "a trilha do horário diz quem anexou e quando");

        // O médico, no atendimento: os dois exames do horário, com o nome; abrir fica em "Quem leu o prontuário".
        Dra(c);
        var atendimento = (await Atos(a).IniciarAsync(ag)).Valor;
        var noAtendimento = await ExamesTrazidos(a).DoAtendimentoAsync(atendimento);
        noAtendimento.Select(x => x.Descricao).Should().Equal("hemograma-ficticio", "foto-do-exame");
        var aberto = await Leituras(a).AbrirAnexoAsync(noAtendimento[0].Id);
        aberto!.TipoDeConteudo.Should().Be("application/pdf");
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.Anexo && l.ReferenciaId == noAtendimento[0].Id && l.UsuarioNome == "Dra. Ana Exemplo"))
            .Should().Be(1);
        (await ExamesTrazidos(a).MiniaturaAsync(noAtendimento[1].Id)).Should().NotBeNull("a foto tem miniatura");
        // A miniatura é o arquivo inteiro: vê-la é ler o exame (revisão da Qualidade, v100).
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.Anexo && l.ReferenciaId == noAtendimento[1].Id
            && l.Detalhe == "Miniatura do anexo" && l.UsuarioNome == "Dra. Ana Exemplo")).Should().Be(1);
        (await ExamesTrazidos(a).MiniaturaAsync(noAtendimento[0].Id)).Should().BeNull("o PDF tem ícone, não miniatura");

        // Os antigos também: a ficha e a linha do tempo.
        (await Leituras(a).AnexosAsync(c.Paciente)).Should().HaveCount(2);
        (await Leituras(a).HistoricoAsync(c.Paciente))!.Itens.Count(i => i.Tipo == TipoNoHistorico.Anexo && i.Titulo.StartsWith("Exame trazido:", StringComparison.Ordinal))
            .Should().Be(2);
    }

    [FatoComBanco]
    public async Task Sem_permissao_nao_ve_nem_anexa_e_quem_ve_as_evolucoes_abre_os_exames()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);
        var id = (await Atos(a).AnexarAsync(Trazido(c, ag, "exame.pdf"), new MemoryStream(PdfFicticio))).Valor;

        // Só ver a recepção: nem anexa, nem vê a lista, nem abre.
        a.Usuario.Entrar("Pessoa Sem Anexo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        var semPermissao = await ExamesTrazidos(a).DoAgendamentoAsync(ag);
        (semPermissao.PodeAnexar, semPermissao.PodeAbrir, semPermissao.Itens.Count).Should().Be((false, false, 0));
        (await Atos(a).AnexarAsync(Trazido(c, ag, "outro.pdf"), new MemoryStream(PdfFicticio))).Sucesso.Should().BeFalse();
        (await Leituras(a).AbrirAnexoAsync(id)).Should().BeNull();
        (await ExamesTrazidos(a).MiniaturaAsync(id)).Should().BeNull();
        (await ExamesTrazidos(a).ApagarAsync(id, "engano")).Sucesso.Should().BeFalse();

        // A recepção com "ver e imprimir evoluções" (dono, 22/11): vê o exame como vê a evolução, e a abertura fica registrada.
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], Guid.NewGuid());
        var comEvolucoes = await ExamesTrazidos(a).DoAgendamentoAsync(ag);
        (comEvolucoes.PodeAbrir, comEvolucoes.Itens.Single().Descricao).Should().Be((true, "exame"));
        (await Leituras(a).AbrirAnexoAsync(id)).Should().NotBeNull();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.Anexo && l.ReferenciaId == id)).Should().Be(1);
    }

    [FatoComBanco]
    public async Task Arquivo_grande_tipo_errado_e_horario_de_outro_paciente_sao_recusados()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);

        var grande = new byte[AnexoDoPaciente.TamanhoMaximo + 1];
        PdfFicticio.CopyTo(grande, 0);
        var r = await Atos(a).AnexarAsync(Trazido(c, ag, "exame-enorme.pdf"), new MemoryStream(grande));
        (r.Sucesso, r.Campo).Should().Be((false, "arquivo"));

        var html = await Atos(a).AnexarAsync(Trazido(c, ag, "exame.html"), new MemoryStream("<script>alert(1)</script>"u8.ToArray()));
        (html.Sucesso, html.Mensagem).Should().Be((false, ArquivoAceito.FraseDoFormato));
        var heic = await Atos(a).AnexarAsync(Trazido(c, ag, "foto.heic"), new MemoryStream([0, 0, 0, 24, 0x66, 0x74, 0x79, 0x70]));
        (heic.Sucesso, heic.Mensagem).Should().Be((false, ArquivoAceito.FraseDoFormato), "o visor do navegador não mostra HEIC");

        var outro = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Outro", null, new DateOnly(1981, 2, 3), null,
            SexoDoPaciente.NaoInformado, "(11) 90000-0777", null, null, null, false, false, false, null, null, null, null, null, null));
        var errado = await Atos(a).AnexarAsync(Trazido(c, ag, "exame.pdf", outro.Valor), new MemoryStream(PdfFicticio));
        (errado.Sucesso, errado.Campo).Should().Be((false, "agendamento"));

        (await a.Banco().Set<AnexoDoPaciente>().CountAsync(x => x.AgendamentoId == ag)).Should().Be(0, "nada foi gravado");
    }

    [FatoComBanco]
    public async Task Tirar_pede_motivo_e_o_exame_sai_das_listas_com_a_trilha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);
        var id = (await Atos(a).AnexarAsync(Trazido(c, ag, "exame-de-outro.pdf"), new MemoryStream(PdfFicticio))).Valor;

        var semMotivo = await ExamesTrazidos(a).ApagarAsync(id, "  ");
        (semMotivo.Sucesso, semMotivo.Campo).Should().Be((false, "motivo"));
        (await ExamesTrazidos(a).ApagarAsync(id, "Exame de outro paciente")).Sucesso.Should().BeTrue();
        (await ExamesTrazidos(a).ApagarAsync(id, "De novo")).Sucesso.Should().BeFalse("já saiu");

        (await ExamesTrazidos(a).DoAgendamentoAsync(ag)).Itens.Should().BeEmpty();
        var gravado = await a.Banco().Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == id);
        (gravado.MotivoDaExclusao, gravado.ApagadoPorNome, gravado.ApagadoEm is not null).Should().Be(("Exame de outro paciente", "Joana Recepção", true));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.exame-tirado" && r.EntidadeId == ag)).Should().Be(1);

        Dra(c);
        (await Leituras(a).AnexosAsync(c.Paciente)).Should().BeEmpty("o exame tirado não volta à ficha");
        (await Leituras(a).AbrirAnexoAsync(id)).Should().BeNull();
        (await Leituras(a).HistoricoAsync(c.Paciente))!.Itens.Should().NotContain(i => i.Tipo == TipoNoHistorico.Anexo);
    }

    [FatoComBanco]
    public async Task Tirar_so_vale_para_exame_do_horario_e_nao_alcanca_o_laudo_do_medico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // O médico anexa um laudo na ficha, sem horário (como o PDF de um exame DICOM).
        Dra(c);
        var laudo = (await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.ResultadoDeExame, "laudo-ficticio", null, "laudo-ficticio.pdf",
            "application/octet-stream"), new MemoryStream(PdfFicticio))).Valor;

        // A recepção, que anexa, não tira o que não é exame trazido para um horário.
        Recepcao(c);
        var r = await ExamesTrazidos(a).ApagarAsync(laudo, "Engano");
        (r.Sucesso, r.Campo).Should().Be((false, "arquivo"));
        var gravado = await a.Banco().Set<AnexoDoPaciente>().AsNoTracking().SingleAsync(x => x.Id == laudo);
        (gravado.ApagadoEm, gravado.MotivoDaExclusao).Should().Be((null, null));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "consultorio.anexo-apagado" && x.EntidadeId == laudo)).Should().Be(0);

        Dra(c);
        (await Leituras(a).AnexosAsync(c.Paciente)).Select(x => x.Id).Should().Contain(laudo, "o laudo continua na ficha");
    }

    [FatoComBanco]
    public async Task Quem_ve_as_evolucoes_abre_o_exame_trazido_mas_nao_o_laudo_e_o_medico_abre_os_dois()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);
        var trazido = (await Atos(a).AnexarAsync(Trazido(c, ag, "hemograma-ficticio.pdf"), new MemoryStream(PdfFicticio))).Valor;
        Dra(c);
        var laudo = (await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.ResultadoDeExame, "laudo-ficticio", null, "laudo-ficticio.pdf",
            "application/octet-stream"), new MemoryStream(PdfFicticio))).Valor;

        // A recepção com "ver e imprimir evoluções" (Chefe, 02/12, o padrão mais seguro): só o exame trazido, nunca o laudo do médico.
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], Guid.NewGuid());
        (await Leituras(a).AnexosAsync(c.Paciente)).Select(x => x.Id).Should().Equal(trazido);
        (await Leituras(a).AbrirAnexoAsync(trazido)).Should().NotBeNull();
        (await Leituras(a).AbrirAnexoAsync(laudo)).Should().BeNull("o laudo é do prontuário, não da recepção");
        (await ExamesTrazidos(a).MiniaturaAsync(laudo)).Should().BeNull();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.ReferenciaId == laudo)).Should().Be(0, "nada foi lido do laudo");

        // O médico, que lê o prontuário, abre os dois, como antes da v100.
        Dra(c);
        (await Leituras(a).AnexosAsync(c.Paciente)).Select(x => x.Id).Should().BeEquivalentTo([trazido, laudo]);
        (await Leituras(a).AbrirAnexoAsync(trazido)).Should().NotBeNull();
        (await Leituras(a).AbrirAnexoAsync(laudo)).Should().NotBeNull();
    }
}
