using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Recados, retornos devidos e documentos sobre o motor e um PostgreSQL de verdade (dados fictícios): o retorno que nasce do
/// "atendido" no mesmo salvamento, pelo prazo do cadastro, e sai da lista quando o horário é marcado; o recado de saúde que só
/// o profissional e quem anotou leem; o documento pedido ao profissional, avisado e retirado. Hoje é quinta, 12/11/2026, 10h.
/// </summary>
public class PendenciasNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDasPendencias.Recados, PermissoesDasPendencias.RetornosDevidos, PermissoesDasPendencias.Documentos,
    ];

    private static readonly string[] DoProfissional = [PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDasPendencias.ResponderOsMeus];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Outro, Guid UsuarioDaDra, Guid Paciente, Guid OutroPaciente, Guid Consulta);

    /// <summary>A Dra. Exemplo (com usuário ligado à agenda), um segundo profissional, dois pacientes e o tipo "Consulta".</summary>
    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var cadastros = a.Servico<IServicoDeCadastrosDoFaturamento>();
        await a.EspecialidadesDoCatalogoAsync();
        var dra = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Pendências", "CRM", "900001", "SP", "225125", "Clínica geral"));
        var outro = await cadastros.CriarProfissionalAsync(new DadosDoProfissional("Fga. Exemplo Outro", "CREFONO", "900002", "SP", "223810", "Fonoaudiologia"));
        dra.Sucesso.Should().BeTrue(dra.Mensagem);
        outro.Sucesso.Should().BeTrue(outro.Mensagem);

        var perfil = new Perfil("Profissional pendências", false, PerfilDePartida.Profissional, DoProfissional);
        var usuario = new Usuario("Dra. Exemplo Pendências", "dra.pendencias@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var banco = a.Banco();
        banco.Add(perfil);
        banco.Add(usuario);
        await banco.SaveChangesAsync();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        var agenda = a.Servico<IServicoDaAgenda>();
        // Ligar o usuário ao profissional é do Master (decisão do dono, 19/11).
        await a.Usuario.ComAsync(CDML.Dominio.Acesso.PermissoesDoAcesso.Gerenciar, async () => { (await agenda.DefinirGradeAsync(new DadosDaGrade(dra.Valor, 30, turnos, null, usuario.Id))).Sucesso.Should().BeTrue(); });
        (await agenda.DefinirGradeAsync(new DadosDaGrade(outro.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        // O tipo é cadastro da gerência ("gerência configura", 16/11/2026): a semente o cria com a permissão dela.
        CDML.Aplicacao.Financeiro.Resultado<Guid> tipo = null!;
        await a.Usuario.ComAsync(CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar, async () =>
            tipo = await a.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Consulta", TipoDeAgendamento.Consulta, 30, null, null, null)));
        tipo.Sucesso.Should().BeTrue(tipo.Mensagem);
        var pacientes = a.Servico<IServicoDePacientes>();
        var p1 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Retorno", "(11) 90000-0201"));
        var p2 = await pacientes.CadastrarAsync(Paciente("Paciente Exemplo Recado", "(11) 90000-0202"));
        p1.Sucesso.Should().BeTrue(p1.Mensagem);
        p2.Sucesso.Should().BeTrue(p2.Mensagem);
        return new Cenario(a, dra.Valor, outro.Valor, usuario.Id, p1.Valor, p2.Valor, tipo.Valor);
    }

    private static DadosDoPaciente Paciente(string nome, string telefone) =>
        new(nome, null, new DateOnly(1980, 3, 14), null, SexoDoPaciente.NaoInformado, telefone, null, null, null, false, false, false, null, null, null, null, null, null, false);

    [FatoComBanco]
    public async Task Atendido_gera_o_retorno_pelo_prazo_do_cadastro_e_o_horario_marcado_o_tira_da_lista()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IServicoDasPendencias>();
        (await servico.DefinirPrazoDeRetornoAsync(new DadosDoPrazoDeRetorno(c.Consulta, null, 15))).Sucesso.Should().BeTrue();
        (await servico.DefinirPrazoDeRetornoAsync(new DadosDoPrazoDeRetorno(c.Consulta, null, 30))).Sucesso.Should().BeTrue("o novo prazo desativa o anterior");
        (await servico.PrazosDeRetornoAsync()).Should().ContainSingle().Which.Dias.Should().Be(30);
        (await a.Banco().Set<PrazoDeRetorno>().CountAsync(p => !p.Ativo)).Should().Be(1, "nada se apaga");

        var agenda = a.Servico<IServicoDaAgenda>();
        var marcado = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(11, 0), TipoDeAgendamento.Consulta, null, TipoDeAtendimentoId: c.Consulta));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var atendimento = a.Servico<IServicoDoAtendimento>();
        (await atendimento.RegistrarChegadaAsync(marcado.Valor!.AgendamentoId, new ConferenciaDaChegada(null, null, null))).Sucesso.Should().BeTrue();
        (await atendimento.MarcarAtendidoAsync(marcado.Valor.AgendamentoId)).Sucesso.Should().BeTrue();

        var retornos = await a.Servico<IServicoDasPendencias>().RetornosAsync(false);
        var r = retornos.Should().ContainSingle().Subject;
        (r.Origem, r.Prazo, r.Estado, r.ComQuem, r.Paciente).Should().Be((OrigemDoRetorno.DireitoDeRetorno, Hoje.AddDays(30), EstadoDoRetorno.NoPrazo, "Dra. Exemplo Pendências", "Paciente Exemplo Retorno"));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao == "recepcao.retorno-devido" && x.UsuarioNome == "Joana Recepção")).Should().Be(1, "no mesmo salvamento do atendido");

        // Marcado o retorno, sai de "devem marcar"; cancelado, volta.
        var volta = await agenda.MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, new DateOnly(2026, 11, 26), new TimeOnly(9, 0), TipoDeAgendamento.Retorno, null));
        volta.Sucesso.Should().BeTrue(volta.Mensagem);
        var depois = (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Single();
        (depois.Estado, depois.MarcadoPara).Should().Be((EstadoDoRetorno.Marcado, new DateOnly(2026, 11, 26)));
        (await agenda.CancelarAsync(volta.Valor!.AgendamentoId, "O paciente pediu outro dia")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Single().Estado.Should().Be(EstadoDoRetorno.NoPrazo);

        // Contato (vai para a ficha) e dispensa com motivo.
        var pend = a.Servico<IServicoDasPendencias>();
        (await pend.RegistrarContatoDoRetornoAsync(r.RetornoId, MeioDeContato.Telefone, "Não atendeu")).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ContatoComPaciente>().SingleAsync(x => x.PacienteId == c.Paciente)).Resumo.Should().Be("Retorno a marcar: Não atendeu");
        (await pend.DispensarRetornoAsync(r.RetornoId, " ")).Campo.Should().Be("motivo");
        (await a.Servico<IServicoDasPendencias>().DispensarRetornoAsync(r.RetornoId, "Mudou de cidade")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Should().BeEmpty();
        (await a.Banco().Set<RetornoDevido>().SingleAsync()).Tentativas.Should().Be(1);

        // Sem a permissão, a lista da recepção recusa.
        a.Usuario.Entrar("Diego Faturamento", [PermissoesDoFaturamento.Ver]);
        var semPermissao = () => a.Servico<IServicoDasPendencias>().RetornosAsync(false);
        await semPermissao.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Recado_de_saude_so_o_profissional_e_quem_anotou_leem_e_o_sino_leva_so_o_numero()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var anotado = await a.Servico<IServicoDasPendencias>().AnotarRecadoAsync(new DadosDoRecado(c.OutroPaciente, "Filha Exemplo", null, "Dúvida sobre o remédio",
            "Pergunta se pode tomar com o da pressão.", true, DestinoDoRecado.Profissional, c.Profissional, UrgenciaDoRecado.Urgente, null));
        anotado.Sucesso.Should().BeTrue(anotado.Mensagem);
        var joana = a.Usuario.Id;

        var visto = (await a.Servico<IServicoDasPendencias>().RecadosAsync(false)).Single();
        (visto.Reservado, visto.Texto, visto.Telefone).Should().Be((false, "Pergunta se pode tomar com o da pressão.", "(11) 90000-0202"), "quem anotou lê; o telefone vem do cadastro");
        (await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao == "recepcao.recado").Select(x => x.Resumo).SingleAsync())
            .Should().NotContain("remédio", "a trilha nunca leva o assunto");

        a.Usuario.Entrar("Outra Recepcionista", DaRecepcao);
        var reservado = (await a.Servico<IServicoDasPendencias>().RecadosAsync(false)).Single();
        (reservado.Reservado, reservado.Texto, reservado.Assunto).Should().Be((true, (string?)null, RegrasDosRecados.AssuntoReservado));

        a.Usuario.Entrar("Diego Faturamento", [PermissoesDasPendencias.ResponderOsMeus, PermissoesDoFaturamento.Ver]);
        (await a.Servico<IServicoDasPendencias>().RecadosAsync(true)).Should().BeEmpty("o recado é da Dra., não do faturamento");
        (await a.Servico<IServicoDasPendencias>().ResponderRecadoAsync(anotado.Valor, "Pode")).Mensagem.Should().Be("Este recado não é para você.");

        a.Usuario.Entrar("Dra. Exemplo Pendências", DoProfissional, c.UsuarioDaDra);
        var daDra = (await a.Servico<IServicoDasPendencias>().RecadosAsync(true)).Single();
        (daDra.ParaMim, daDra.Reservado, daDra.Assunto).Should().Be((true, false, "Dúvida sobre o remédio"));
        (await a.Servico<IServicoDasPendencias>().AvisosAsync()).RecadosParaMim.Should().Be(1);
        (await a.Servico<IServicoDasPendencias>().ResponderRecadoAsync(anotado.Valor, "Pode tomar junto; se a tontura continuar, venha amanhã.")).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDasPendencias>().AvisosAsync()).RecadosParaMim.Should().Be(0);

        a.Usuario.Entrar("Joana Recepção", DaRecepcao, joana);
        var avisos = await a.Servico<IServicoDasPendencias>().AvisosAsync();
        (avisos.RecadosParaDarRetorno, avisos.RecadosAtrasados).Should().Be((1, 0));
        (await a.Servico<IServicoDasPendencias>().RegistrarRetornoDoRecadoAsync(anotado.Valor, MeioDeContato.Telefone, true, "Passei a resposta.")).Sucesso.Should().BeTrue();
        var recado = await a.Banco().Set<Recado>().SingleAsync();
        (recado.Situacao, recado.ResolvidoPorNome).Should().Be((SituacaoDoRecado.Resolvido, "Joana Recepção"));
        (await a.Banco().Set<AndamentoDoRecado>().CountAsync()).Should().Be(2, "a resposta e o retorno; nada se apaga");
        (await a.Banco().Set<ContatoComPaciente>().SingleAsync()).Resumo.Should().Be("Retorno de recado: falou com a pessoa", "na ficha, o recado de saúde não leva o assunto");

        // Recado para o faturamento: o faturamento vê; o financeiro, não.
        var fat = await a.Servico<IServicoDasPendencias>().AnotarRecadoAsync(new DadosDoRecado(null, "Operadora Exemplo", "(11) 3000-0000", "Guia devolvida", null, false,
            DestinoDoRecado.Faturamento, null, UrgenciaDoRecado.Normal, null));
        fat.Sucesso.Should().BeTrue(fat.Mensagem);
        a.Usuario.Entrar("Fábio Financeiro", [PermissoesDasPendencias.ResponderOsMeus, PermissoesDoFinanceiro.Ver]);
        (await a.Servico<IServicoDasPendencias>().RecadosAsync(true)).Should().BeEmpty();
        a.Usuario.Entrar("Diego Faturamento", [PermissoesDasPendencias.ResponderOsMeus, PermissoesDoFaturamento.Ver]);
        (await a.Servico<IServicoDasPendencias>().RecadosAsync(true)).Single().Assunto.Should().Be("Guia devolvida");
        (await a.Servico<IServicoDasPendencias>().ResolverRecadoAsync(fat.Valor, "Liguei e reenviamos a guia.")).Sucesso.Should().BeTrue("quem recebe pode resolver direto");
    }

    [FatoComBanco]
    public async Task Documento_pedido_ao_profissional_avisado_e_retirado_com_so_o_final_do_documento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var r = await a.Servico<IServicoDasPendencias>().ProtocolarDocumentoAsync(new DadosDoDocumento(c.Paciente, TipoDoDocumentoParaEntregar.Relatorio, "Relatório para a escola",
            InicioDoDocumento.PedirAoProfissional, c.Profissional, Hoje.AddDays(2), null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Protocolo.Should().MatchRegex("^2026-[0-9A-F]{6}$");
        (await a.Servico<IServicoDasPendencias>().DoPacienteAsync(c.Paciente)).Documentos.Should().ContainSingle();

        a.Usuario.Entrar("Outro Profissional", DoProfissional, Guid.NewGuid());
        (await a.Servico<IServicoDasPendencias>().DocumentosAsync(true)).Should().BeEmpty("não está ligado a nenhuma agenda");
        (await a.Servico<IServicoDasPendencias>().DocumentoNaClinicaAsync(r.Valor.DocumentoId)).Mensagem.Should().Be("Este documento não foi pedido a você.");

        a.Usuario.Entrar("Dra. Exemplo Pendências", DoProfissional, c.UsuarioDaDra);
        (await a.Servico<IServicoDasPendencias>().AvisosAsync()).DocumentosPedidosAMim.Should().Be(1);
        (await a.Servico<IServicoDasPendencias>().DocumentosAsync(true)).Single().Situacao.Should().Be(SituacaoDoDocumento.PedidoAoProfissional);
        (await a.Servico<IServicoDasPendencias>().DocumentoNaClinicaAsync(r.Valor.DocumentoId)).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var pend = a.Servico<IServicoDasPendencias>();
        (await pend.EntregarDocumentoAsync(r.Valor.DocumentoId, new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.Responsavel, null, "RG 12.345.678-9", null))).Campo.Should().Be("nome");
        (await a.Servico<IServicoDasPendencias>().AvisarDocumentoAsync(r.Valor.DocumentoId, MeioDeContato.WhatsApp)).Sucesso.Should().BeTrue();
        (await a.Banco().Set<ContatoComPaciente>().SingleAsync()).Resumo.Should().StartWith("Avisado: relatório pronto para retirar").And.NotContain("escola", "a ficha não diz o que é");

        // Parado: avisado há 30 dias e não retirou.
        a.Relogio.Hoje = Hoje.AddDays(RegrasDosDocumentos.DiasParaRetirar);
        (await a.Servico<IServicoDasPendencias>().AvisosAsync()).DocumentosParados.Should().Be(1);
        (await a.Servico<IServicoDasPendencias>().EntregarDocumentoAsync(r.Valor.DocumentoId,
            new DadosDaEntrega(FormaDeEntrega.Retirado, QuemRetirou.Responsavel, "Mãe Exemplo", "RG 12.345.678-9", null))).Sucesso.Should().BeTrue();
        var d = await a.Banco().Set<DocumentoParaEntregar>().SingleAsync();
        (d.Situacao, d.DocumentoDeQuemRetirou, d.RetiradoPorNome, d.EntreguePorNome).Should().Be((SituacaoDoDocumento.Entregue, "RG final 6789", "Mãe Exemplo", "Joana Recepção"));
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(x => x.Acao.StartsWith("recepcao.documento"))).Should().Be(4, "protocolo, pronto, aviso e entrega");
        (await a.Servico<IServicoDasPendencias>().AvisosAsync()).DocumentosParados.Should().Be(0);
    }

    [FatoComBanco]
    public async Task Profissional_pede_retorno_so_de_quem_ele_atende_e_a_especialidade_nao_conta_mais()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(11, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Dra. Exemplo Pendências", DoProfissional, c.UsuarioDaDra);
        (await a.Servico<IServicoDasPendencias>().MeusPacientesAsync()).Select(p => p.Nome).Should().Equal("Paciente Exemplo Retorno");
        (await a.Servico<IServicoDasPendencias>().PedirRetornoAsync(new PedidoDeRetorno(c.OutroPaciente, null, null, 30, null))).Mensagem
            .Should().Be("Você só pede retorno de pacientes que você atende.");
        var pedido = await a.Servico<IServicoDasPendencias>().PedirRetornoAsync(new PedidoDeRetorno(c.Paciente, null, "Fonoaudiologia", 10, "Dez sessões."));
        pedido.Sucesso.Should().BeTrue(pedido.Mensagem);
        // v95 (dono, adendo 3: "Retirar todo vínculo de especialidade"): a especialidade que chegue (tela antiga) não vale; o retorno é com ela.
        var meus = (await a.Servico<IServicoDasPendencias>().RetornosAsync(true)).Single();
        (meus.Origem, meus.ComQuem, meus.Estado).Should().Be((OrigemDoRetorno.PedidoDoProfissional, "Dra. Exemplo Pendências", EstadoDoRetorno.NoPrazo));

        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Outro, new DateOnly(2026, 11, 19), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Single().Estado.Should().NotBe(EstadoDoRetorno.Marcado, "com outro profissional não cumpre");
        (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, new DateOnly(2026, 11, 19), new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null)))
            .Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDasPendencias>().RetornosAsync(false)).Single().Estado.Should().Be(EstadoDoRetorno.Marcado, "com ela, cumpre");
    }
}
