using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio.Teleconsulta;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using CDML.Integracoes.Teleconsulta;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v115, a teleconsulta no banco de verdade: desligada, nada aparece e nada grava; ligada, a recepção marca o horário como
/// teleconsulta, o paciente aceita pelo portal (com data, hora e a versão do texto na trilha), entra só na janela e só nas
/// PRÓPRIAS consultas; o médico do horário abre a mesma sala (o nome guardado, nunca o link), outro médico não; encerrar dá sala
/// nova. A sala é o adaptador do Jitsi com um servidor fictício (nada chama a rede). Quinta, 12/11/2026. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private const string ServidorDeVideo = "https://video.clinica.exemplo";

    private static ServicoDaTeleconsulta Tele(AmbienteComBanco a, ISalaDeVideo? sala = null, IServicoDeRecursos? recursos = null) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio,
            sala ?? new SalaNoJitsi(new OpcoesDaTeleconsulta { Adaptador = "jitsi", Jitsi = new OpcoesDoJitsi { Endereco = ServidorDeVideo, SemTokenAprovadoPelaDirecao = true } }, a.Relogio),
            new ConfiguracaoDaTeleconsulta(), recursos ?? a.Servico<IServicoDeRecursos>());

    private static async Task LigarTeleconsultaAsync(AmbienteComBanco a)
    {
        var banco = a.Banco();
        banco.Add(RegraDeRecurso.Criar(RecursosDaTeleconsulta.Teleconsulta, EscopoDoRecurso.Ambiente, "Production", true, Autor.Sistema, a.Relogio.Agora));
        await banco.SaveChangesAsync();
        a.Servico<CacheDosRecursos>().Invalidar(); // o relógio falso está parado: o retrato lido no cenário não venceria sozinho
    }

    [FatoComBanco]
    public async Task Teleconsulta_desligada_nada_aparece_e_nada_grava()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var tele = Tele(a);

        Recepcao(c);
        (await tele.LigadaAsync()).Should().BeFalse("o recurso nasce desligado");
        (await tele.DoHorarioAsync(ag)).Should().BeNull("a recepção não vê a escolha");
        var marcar = await tele.MarcarAsync(ag, true);
        (marcar.Sucesso, marcar.Mensagem).Should().Be((false, ServicoDaTeleconsulta.FraseDesligada));
        (await tele.DoPacienteAsync(c.Paciente)).Should().BeEmpty("o portal não mostra nada");
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeFalse();
        Dra(c);
        (await tele.DoAtendimentoAsync(ag)).Should().BeNull("o atendimento não mostra o botão");
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<TeleconsultaDoAgendamento>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Teleconsulta_marcada_aceita_no_portal_e_o_paciente_e_o_medico_entram_na_mesma_sala()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var tele = Tele(a);

        // Recepção: o horário vem presencial; marcar como teleconsulta é uma escolha do detalhe.
        Recepcao(c);
        var antes = (await tele.DoHorarioAsync(ag))!;
        (antes.EhTeleconsulta, antes.PodeMudar, antes.PedeLink, antes.Pendencia).Should().Be((false, true, false, null));
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue("marcar de novo não duplica");
        (await a.Banco().Set<TeleconsultaDoAgendamento>().CountAsync()).Should().Be(1);
        (await tele.DoHorarioAsync(ag))!.EhTeleconsulta.Should().BeTrue();

        // Portal: primeiro o aceite. Sem aceite, não entra.
        var noPortal = (await tele.DoPacienteAsync(c.Paciente)).Should().ContainSingle().Subject;
        (noPortal.Hoje, noPortal.Aceita, noPortal.PodeEntrar, noPortal.Profissional).Should().Be((true, false, false, "Dra. Ana Exemplo"));
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Mensagem.Should().Be(ServicoDaTeleconsulta.FraseSemAceite);
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue("aceitar de novo não muda nada");
        var gravada = await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync();
        (gravada.AceiteEm, gravada.VersaoDoAceite).Should().Be((a.Relogio.Agora, RegrasDaTeleconsulta.VersaoDoAceite));
        var aceites = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == "portal.teleconsulta.aceite").ToListAsync();
        aceites.Should().ContainSingle().Which.Resumo.Should().Contain("12/11/2026 às 14:00").And.Contain(RegrasDaTeleconsulta.VersaoDoAceite);

        // A janela: às 10h ainda é cedo (o botão diz a hora); 10 minutos antes, entra.
        var cedo = (await tele.DoPacienteAsync(c.Paciente)).Single();
        (cedo.PodeEntrar, cedo.PorQueNaoEntra).Should().Be((false, "O botão libera às 13:50."));
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Mensagem.Should().Be("O botão libera às 13:50.");
        (await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync()).Sala.Should().BeNull("a sala só nasce na entrada");

        a.Relogio.Hora = new TimeOnly(13, 52);
        (await tele.DoPacienteAsync(c.Paciente)).Single().PodeEntrar.Should().BeTrue();
        var paciente = await tele.EntrarComoPacienteAsync(c.Paciente, ag);
        paciente.Sucesso.Should().BeTrue(paciente.Mensagem);
        var sala = (await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync()).Sala!;
        SalaNoJitsi.NomeValido(sala).Should().BeTrue();
        paciente.Valor!.AbsoluteUri.Should().StartWith($"{ServidorDeVideo}/{sala}").And.NotContain("Lívia").And.NotContain(ag.ToString());

        // Outra paciente não acha a consulta (a mesma resposta de "não existe").
        var outra = await OutraPacienteAsync(c);
        (await tele.AceitarAsync(outra, ag)).Mensagem.Should().Be(ServicoDaTeleconsulta.FraseNaoEncontrada);
        (await tele.EntrarComoPacienteAsync(outra, ag)).Mensagem.Should().Be(ServicoDaTeleconsulta.FraseNaoEncontrada);
        (await tele.DoPacienteAsync(outra)).Should().BeEmpty();

        // O médico do horário entra na MESMA sala; outro médico, não.
        OutroDr(c);
        (await tele.DoAtendimentoAsync(ag))!.PorQueNaoAbre.Should().Be(ServicoDaTeleconsulta.FraseSoOProfissional);
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeFalse();
        Dra(c);
        var noAtendimento = (await tele.DoAtendimentoAsync(ag))!;
        (noAtendimento.PodeAbrir, noAtendimento.SalaAberta, noAtendimento.AceiteEm).Should().Be((true, true, gravada.AceiteEm));
        var medico = await tele.AbrirComoMedicoAsync(ag);
        medico.Sucesso.Should().BeTrue(medico.Mensagem);
        medico.Valor!.AbsoluteUri.Should().StartWith($"{ServidorDeVideo}/{sala}");

        // Encerrar: a próxima entrada abre outra sala.
        (await tele.EncerrarAsync(ag)).Sucesso.Should().BeTrue();
        (await tele.DoAtendimentoAsync(ag))!.SalaAberta.Should().BeFalse();
        var reaberta = await tele.EntrarComoPacienteAsync(c.Paciente, ag);
        (reaberta.Sucesso, reaberta.Mensagem).Should().Be((false, ServicoDaTeleconsulta.FraseEncerradaPeloProfissional), "o paciente não reabre a sala que o médico encerrou");
        var depois = await tele.AbrirComoMedicoAsync(ag);
        depois.Valor!.AbsoluteUri.Should().NotContain(sala, "sala encerrada não é reaberta");
        (await tele.EntrarComoPacienteAsync(c.Paciente, ag)).Valor!.AbsoluteUri.Should().StartWith(depois.Valor!.GetLeftPart(UriPartial.Path),
            "o médico abriu de novo: o paciente entra na sala nova");

        // A trilha: quem fez cada ato, sem link nem nome de sala.
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Entidade == nameof(TeleconsultaDoAgendamento)).ToListAsync();
        trilha.Select(r => r.Acao).Should().Contain(["teleconsulta.marcada", "portal.teleconsulta.aceite", "portal.teleconsulta.entrou", "consultorio.teleconsulta.sala",
            "consultorio.teleconsulta.encerrada"]);
        trilha.Should().OnlyContain(r => !r.Resumo.Contains(sala) && !r.Resumo.Contains("https://"));
        trilha.Single(r => r.Acao == "consultorio.teleconsulta.encerrada").UsuarioNome.Should().Be("Dra. Ana Exemplo");

        // Voltar a presencial tira do portal e fecha a sala.
        Recepcao(c);
        (await tele.MarcarAsync(ag, false)).Sucesso.Should().BeTrue();
        (await tele.DoPacienteAsync(c.Paciente)).Should().BeEmpty();
        (await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync()).SalaAberta.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Teleconsulta_sem_servidor_de_video_diz_o_que_falta_e_com_link_externo_entrega_o_link_colado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        a.Relogio.Hora = new TimeOnly(13, 55);

        // Sem adaptador: a recepção vê a pendência; o paciente aceita, mas a sala não abre (e nada fica gravado como sala).
        var sem = Tele(a, new SemSalaDeVideo());
        Recepcao(c);
        (await sem.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await sem.DoHorarioAsync(ag))!.Pendencia.Should().Be(SemSalaDeVideo.Frase);
        (await sem.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        (await sem.DoPacienteAsync(c.Paciente)).Single().PorQueNaoEntra.Should().Be(ServicoDaTeleconsulta.FraseSalaNaoPronta);
        (await sem.EntrarComoPacienteAsync(c.Paciente, ag)).Sucesso.Should().BeFalse();
        Dra(c);
        (await sem.DoAtendimentoAsync(ag))!.PorQueNaoAbre.Should().Be(SemSalaDeVideo.Frase);

        // Link externo: a recepção cola o link (só https); o paciente e o médico recebem o mesmo; a trilha não guarda o link.
        var externo = Tele(a, new SalaPorLinkExterno());
        Recepcao(c);
        (await externo.DoHorarioAsync(ag))!.PedeLink.Should().BeTrue();
        (await externo.InformarLinkAsync(ag, "http://video.ferramenta.exemplo/sala")).Sucesso.Should().BeFalse();
        (await externo.InformarLinkAsync(ag, "https://video.ferramenta.exemplo/sala-abc")).Sucesso.Should().BeTrue();
        var entrou = await externo.EntrarComoPacienteAsync(c.Paciente, ag);
        entrou.Valor!.AbsoluteUri.Should().Be("https://video.ferramenta.exemplo/sala-abc");
        Dra(c);
        (await externo.AbrirComoMedicoAsync(ag)).Valor!.AbsoluteUri.Should().Be("https://video.ferramenta.exemplo/sala-abc");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().AnyAsync(r => r.Resumo.Contains("ferramenta.exemplo"))).Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Teleconsulta_ligada_recusa_quem_nao_tem_a_permissao_e_outro_medico_nao_encerra_a_sala()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await LigarTeleconsultaAsync(a);
        var ag = await MarcadoEmAsync(c, Hoje, 14);
        var tele = Tele(a);

        // Quem só vê a recepção (sem Agendar) não marca nem cola link: segunda barreira, e nada é gravado.
        a.Usuario.Entrar("Paula Só Vê", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        var marcar = await tele.MarcarAsync(ag, true);
        marcar.Sucesso.Should().BeFalse();
        marcar.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var link = await tele.InformarLinkAsync(ag, "https://video.ferramenta.exemplo/sala-abc");
        link.Sucesso.Should().BeFalse();
        link.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Banco().Set<TeleconsultaDoAgendamento>().CountAsync()).Should().Be(0);

        // A recepção marca; o paciente aceita; a Dra. abre a sala na janela.
        Recepcao(c);
        (await tele.MarcarAsync(ag, true)).Sucesso.Should().BeTrue();
        (await tele.AceitarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(13, 52);

        // A recepção não abre nem encerra a sala do médico.
        var abrir = await tele.AbrirComoMedicoAsync(ag);
        abrir.Sucesso.Should().BeFalse();
        abrir.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        var encerrarRecepcao = await tele.EncerrarAsync(ag);
        encerrarRecepcao.Sucesso.Should().BeFalse();
        encerrarRecepcao.Motivo.Should().Be(MotivoDaFalha.SemPermissao);
        (await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync()).Sala.Should().BeNull("a recepção não abriu sala");

        Dra(c);
        (await tele.AbrirComoMedicoAsync(ag)).Sucesso.Should().BeTrue();

        // Outro médico não encerra a sala de um horário que não é dele: a sala continua aberta e nada vai para a trilha.
        OutroDr(c);
        (await tele.EncerrarAsync(ag)).Sucesso.Should().BeFalse();
        var gravada = await a.Banco().Set<TeleconsultaDoAgendamento>().AsNoTracking().SingleAsync();
        (gravada.Sala is null, gravada.SalaEncerradaEm).Should().Be((false, (DateTimeOffset?)null));
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().AnyAsync(r => r.Acao == "consultorio.teleconsulta.encerrada")).Should().BeFalse();
    }
}
