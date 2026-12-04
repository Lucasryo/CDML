using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111, no banco de verdade. "O corpo no tempo": as marcações do mapa lidas por data (três atendimentos em três quintas-feiras),
/// com o adendo valendo no dia dele, e só para quem lê o prontuário. "Antes e depois": as fotos que entram na comparação são as
/// que a pessoa já abre (AcessoAosAnexos), a recepção não abre a foto do médico e cada abertura fica em "Quem leu". Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static async Task<Guid> AtendidoNoDiaAsync(Cenario c, DateOnly dia, int hora)
    {
        (c.A.Relogio.Hoje, c.A.Relogio.Hora) = (dia, new TimeOnly(hora - 1, 0));
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var iniciado = await Atos(c.A).IniciarAsync(marcado.Valor.AgendamentoId);
        iniciado.Sucesso.Should().BeTrue(iniciado.Mensagem);
        return iniciado.Valor;
    }

    private static async Task AvaliarAsync(Cenario c, Guid atendimento, string regiao, EstadoDaRegiao estado, LadoDoCorpo? lado = null)
    {
        var r = await Atos(c.A).AvaliarRegiaoAsync(atendimento, new AvaliacaoDaRegiao(regiao, "Achado fictício.", lado, estado));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    [FatoComBanco]
    public async Task O_corpo_no_tempo_le_as_marcacoes_por_data_e_compara_duas_com_o_adendo_valendo_no_dia_dele()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (dia1, dia2, dia3) = (Hoje, Hoje.AddDays(7), Hoje.AddDays(14));

        var primeiro = await AtendidoNoDiaAsync(c, dia1, 11);
        await AvaliarAsync(c, primeiro, "carotidas", EstadoDaRegiao.Acompanhar, LadoDoCorpo.Esquerdo);
        await AvaliarAsync(c, primeiro, "figado", EstadoDaRegiao.Alterado);
        await AvaliarAsync(c, primeiro, "estomago", EstadoDaRegiao.Acompanhar);
        (await Atos(a).FinalizarAsync(primeiro, Evolucao())).Sucesso.Should().BeTrue();

        var segundo = await AtendidoNoDiaAsync(c, dia2, 11);
        await AvaliarAsync(c, segundo, "carotidas", EstadoDaRegiao.SemAlteracao, LadoDoCorpo.Esquerdo);
        await AvaliarAsync(c, segundo, "pulmoes", EstadoDaRegiao.Alterado, LadoDoCorpo.Direito);
        await AvaliarAsync(c, segundo, "estomago", EstadoDaRegiao.SemAlteracao);
        (await Atos(a).FinalizarAsync(segundo, Evolucao())).Sucesso.Should().BeTrue();
        // Depois de assinado, a correção é adendo: o estômago volta a alterado, e é o adendo que vale naquele dia.
        a.Relogio.Hora = new TimeOnly(13, 0);
        await AvaliarAsync(c, segundo, "estomago", EstadoDaRegiao.Alterado);

        var terceiro = await AtendidoNoDiaAsync(c, dia3, 11);
        await AvaliarAsync(c, terceiro, "pulmoes", EstadoDaRegiao.Acompanhar, LadoDoCorpo.Direito);
        await AvaliarAsync(c, terceiro, "coracao", EstadoDaRegiao.Acompanhar);

        var hoje = (await Leituras(a).AtendimentoAsync(terceiro))!;
        var mapa = (await Leituras(a).MapaDoPacienteAsync(terceiro))!;
        var dias = CorpoNoTempo.Dias(mapa.Evolucoes, hoje.Id, hoje.IniciadoEm!.Value, hoje.ExamePorRegiao);
        dias.Select(d => (d.AtendimentoId, d.Dia, d.Atual)).Should().Equal((primeiro, dia1, false), (segundo, dia2, false), (terceiro, dia3, true));
        CorpoNoTempo.TemOutrasDatas(dias).Should().BeTrue();
        dias[1].Achados.Single(x => x.Regiao == "estomago").Should().Match<AchadoPorRegiaoNaTela>(x => x.Adendo && x.Estado == EstadoDaRegiao.Alterado);

        var deUmParaDois = CorpoNoTempo.Comparar(dias[0], dias[1]);
        deUmParaDois.Regioes.Select(r => CorpoNoTempo.Frase(r, deUmParaDois)).Should().Equal(
            "Resolvido: Carótidas (esquerdo)", "Novo desde 12/11: Pulmões (direito)", "Sem registro em 19/11: Fígado", "Continua: Estômago");
        var deDoisParaHoje = CorpoNoTempo.Comparar(dias[2], dias[1]);
        deDoisParaHoje.Regioes.Select(r => (r.Regiao, r.Mudanca)).Should().Equal(
            ("coracao", MudancaNoCorpo.Apareceu), ("pulmoes", MudancaNoCorpo.Continua), ("estomago", MudancaNoCorpo.Sumiu));

        // Visto de um atendimento antigo, a linha do tempo é a mesma: os outros dois são as "outras datas".
        var doPrimeiro = (await Leituras(a).AtendimentoAsync(primeiro))!;
        var mapaDoPrimeiro = (await Leituras(a).MapaDoPacienteAsync(primeiro))!;
        CorpoNoTempo.Dias(mapaDoPrimeiro.Evolucoes, doPrimeiro.Id, doPrimeiro.FinalizadoEm!.Value, doPrimeiro.ExamePorRegiao)
            .Select(d => (d.AtendimentoId, d.Atual)).Should().Equal((primeiro, true), (segundo, false), (terceiro, false));

        // Dado clínico: sem ler o prontuário, o mapa não vem e não há data nenhuma para mostrar.
        Recepcao(c);
        (await Leituras(a).MapaDoPacienteAsync(terceiro)).Should().BeNull("a recepção não lê o mapa do corpo");
        a.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());
        (await Leituras(a).MapaDoPacienteAsync(terceiro))!.Evolucoes.Should().HaveCount(2, "Master lê, só leitura");
    }

    private static readonly byte[] PngFicticio = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [FatoComBanco]
    public async Task Antes_e_depois_so_entram_as_fotos_que_a_pessoa_abre_e_cada_abertura_fica_em_quem_leu()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 15);

        // A recepção anexa ao horário a foto que o paciente trouxe; a médica guarda na ficha duas fotos e um PDF.
        var trazida = await Atos(a).AnexarAsync(Trazido(c, ag, "foto-trazida.jpg"), new MemoryStream(JpgFicticio));
        trazida.Sucesso.Should().BeTrue(trazida.Mensagem);
        Dra(c);
        var agosto = await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.Imagem, "Lesão em agosto", new DateOnly(2026, 8, 20), "agosto.png", "image/png"), new MemoryStream(PngFicticio));
        agosto.Sucesso.Should().BeTrue(agosto.Mensagem);
        var novembro = await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.Imagem, "Lesão em novembro", null, "novembro.jpg", "image/jpeg"), new MemoryStream(JpgFicticio));
        novembro.Sucesso.Should().BeTrue(novembro.Mensagem);
        (await Atos(a).AnexarAsync(new AnexoInformado(c.Paciente, null, TipoDeAnexo.Laudo, "Laudo fictício", null, "laudo.pdf", "application/pdf"), new MemoryStream(PdfFicticio))).Sucesso.Should().BeTrue();

        // Quem lê o prontuário compara as três fotos (o PDF não entra) e as duas aberturas ficam em "Quem leu".
        var daMedica = AntesEDepois.Fotos(await Leituras(a).AnexosAsync(c.Paciente));
        daMedica.Select(f => f.Anexo.Id).Should().BeEquivalentTo(new[] { trazida.Valor, agosto.Valor, novembro.Valor });
        var (antes, depois) = AntesEDepois.EmOrdem(daMedica.Single(f => f.Anexo.Id == novembro.Valor), daMedica.Single(f => f.Anexo.Id == agosto.Valor));
        (antes.Anexo.Id, antes.Data, depois.Anexo.Id, depois.Data).Should().Be((agosto.Valor, new DateOnly(2026, 8, 20), novembro.Valor, Hoje));
        foreach (var foto in new[] { antes, depois })
        {
            await using var aberto = (await Leituras(a).AbrirAnexoAsync(foto.Anexo.Id))!.Conteudo;
        }

        async Task<List<Guid?>> LidasPorAsync(string nome) => await a.Banco().Set<LeituraDoProntuario>().AsNoTracking()
            .Where(l => l.Onde == OndeFoiLido.Anexo && l.UsuarioNome == nome).Select(l => l.ReferenciaId).ToListAsync();
        (await LidasPorAsync("Dra. Ana Exemplo")).Should().BeEquivalentTo(new Guid?[] { agosto.Valor, novembro.Valor }, "cada foto aberta na comparação é uma leitura registrada");

        // A recepção que vê as evoluções só tem a foto trazida para o horário: com uma foto não há par, e a da médica não abre.
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], Guid.NewGuid());
        var daRecepcao = AntesEDepois.Fotos(await Leituras(a).AnexosAsync(c.Paciente));
        daRecepcao.Select(f => f.Anexo.Id).Should().Equal(trazida.Valor);
        daRecepcao.Count.Should().BeLessThan(AntesEDepois.Minimo);
        (await Leituras(a).AbrirAnexoAsync(agosto.Valor)).Should().BeNull("a foto guardada pelo médico não é da recepção, nem pelo Id");
        (await Leituras(a).AbrirAnexoAsync(novembro.Valor)).Should().BeNull();
        (await LidasPorAsync("Joana Recepção")).Should().BeEmpty("o que não abriu não vira leitura");
        await using (var trazidaAberta = (await Leituras(a).AbrirAnexoAsync(trazida.Valor))!.Conteudo) { }
        (await LidasPorAsync("Joana Recepção")).Should().Equal(trazida.Valor);

        // Sem ver evoluções nem prontuário: nenhuma foto na lista e nenhuma abre.
        Recepcao(c);
        AntesEDepois.Fotos(await Leituras(a).AnexosAsync(c.Paciente)).Should().BeEmpty();
        (await Leituras(a).AbrirAnexoAsync(trazida.Valor)).Should().BeNull();
    }
}
