using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111, a pré-consulta no banco de verdade: o paciente salva, edita e envia pelo portal (uma por agendamento, só das PRÓPRIAS
/// consultas, de 3 dias antes até a hora marcada); o médico lê no atendimento (quem lê o prontuário, com a leitura em "Quem leu"),
/// copia para a evolução e confirma a alergia; a recepção só sabe que foi respondida. Quinta, 12/11/2026, 10h. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static IServicoDaPreConsulta PreConsultas(AmbienteComBanco a) => a.Servico<IServicoDaPreConsulta>();

    private static async Task<Guid> MarcadoEmAsync(Cenario c, DateOnly dia, int hora, Guid? paciente = null)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente ?? c.Paciente, c.Profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return marcado.Valor!.AgendamentoId;
    }

    private static async Task<Guid> OutraPacienteAsync(Cenario c, DateOnly? nascimento = null)
    {
        Recepcao(c);
        var outra = await c.A.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Bruna Exemplo Outra", null, nascimento ?? new DateOnly(1985, 3, 9), null,
            SexoDoPaciente.Feminino, "(11) 90000-0004", null, null, null, false, false, false, null, null, null, null, null, null));
        outra.Sucesso.Should().BeTrue(outra.Mensagem);
        return outra.Valor;
    }

    [FatoComBanco]
    public async Task PreConsulta_o_paciente_salva_edita_e_envia_e_ha_uma_so_por_agendamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoEmAsync(c, Hoje.AddDays(1), 9);
        var pre = PreConsultas(a);

        (await pre.DoPacienteAsync(c.Paciente)).Should().ContainSingle().Which.Should().Be(new PreConsultaDaConsulta(ag, false, false));
        var aberta = await pre.AbrirAsync(c.Paciente, ag);
        (aberta!.PodeEditar, aberta.Respostas.Count, aberta.Perguntas.Count, aberta.Profissional).Should().Be((true, 0, 6, "Dra. Ana Exemplo"));
        (await a.Banco().Set<PreConsulta>().CountAsync()).Should().Be(0, "abrir não grava nada");

        // Salvar (cada passo fica guardado) e continuar depois: rascunho, que o médico e a recepção ainda não veem.
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas", null)).Sucesso.Should().BeTrue();
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.DesdeQuando, "Semanas", null)).Sucesso.Should().BeTrue();
        (await pre.DoPacienteAsync(c.Paciente)).Single().Should().Be(new PreConsultaDaConsulta(ag, true, false));
        Recepcao(c);
        (await pre.RespondidasNoDiaAsync(Hoje.AddDays(1))).Should().BeEmpty("rascunho não é pré-consulta respondida");

        // Limites: o texto longo e a opção de fora voltam com a frase, e o que estava fica.
        var longo = await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, new string('x', 301), null);
        (longo.Sucesso, longo.Campo).Should().Be((false, PerguntasDaPreConsulta.Motivo));
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.DesdeQuando, "Desde sempre", null)).Sucesso.Should().BeFalse();
        (await pre.ResponderAsync(c.Paciente, ag, "pergunta-que-nao-existe", "x", null)).Sucesso.Should().BeFalse();

        // Editar: a mesma pré-consulta, a resposta trocada.
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas que piora ao sentar", null)).Sucesso.Should().BeTrue();
        var gravada = await a.Banco().Set<PreConsulta>().AsNoTracking().SingleAsync();
        (gravada.AgendamentoId, gravada.PacienteId, gravada.RespondidaEm, gravada.CopiadaParaAEvolucaoEm).Should().Be((ag, c.Paciente, null, null));
        gravada.Lidas().Select(r => (r.Chave, r.Valor)).Should().BeEquivalentTo([(PerguntasDaPreConsulta.Motivo, "Dor nas costas que piora ao sentar"), (PerguntasDaPreConsulta.DesdeQuando, "Semanas")]);

        // Enviar ao médico; editar depois continua valendo, e enviar de novo não muda a data nem repete a trilha.
        (await pre.EnviarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(11, 0);
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Exames, PerguntasDaPreConsulta.Sim, null)).Sucesso.Should().BeTrue();
        (await pre.EnviarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();
        var enviada = await a.Banco().Set<PreConsulta>().AsNoTracking().SingleAsync();
        enviada.RespondidaEm!.Value.Hour.Should().Be(10);
        enviada.AtualizadaEm.Hour.Should().Be(11);
        enviada.Lidas().Should().HaveCount(3);
        (await pre.DoPacienteAsync(c.Paciente)).Single().Enviada.Should().BeTrue();
        (await pre.RespondidasNoDiaAsync(Hoje.AddDays(1))).Should().Equal(ag);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao == "portal.pre-consulta.enviada").ToListAsync();
        trilha.Should().ContainSingle().Which.Resumo.Should().NotContain("Dor", "a trilha nunca leva o que o paciente escreveu");

        // Única por agendamento: o banco recusa a segunda.
        var banco = a.Banco();
        banco.Add(PreConsulta.Iniciar(ag, c.Paciente, a.Relogio.Agora));
        await FluentActions.Awaiting(() => banco.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>();
    }

    [FatoComBanco]
    public async Task PreConsulta_o_paciente_so_alcanca_as_proprias_consultas_acesso_cruzado_negado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoEmAsync(c, Hoje.AddDays(1), 9);
        var outra = await OutraPacienteAsync(c);
        var pre = PreConsultas(a);

        // Antes de existir: a outra paciente não abre, não responde e não cria nada na consulta alheia.
        (await pre.AbrirAsync(outra, ag)).Should().BeNull();
        var recusa = await pre.ResponderAsync(outra, ag, PerguntasDaPreConsulta.Motivo, "Li a consulta de outra pessoa", null);
        (recusa.Sucesso, recusa.Mensagem).Should().Be((false, ServicoDaPreConsulta.FraseNaoEncontrada));
        (await pre.EnviarAsync(outra, ag)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<PreConsulta>().CountAsync()).Should().Be(0);
        (await pre.DoPacienteAsync(outra)).Should().BeEmpty();

        // Depois de a dona responder: a outra continua sem ler, sem mudar e sem enviar; a resposta é a mesma de "não existe".
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas", null)).Sucesso.Should().BeTrue();
        (await pre.AbrirAsync(outra, ag)).Should().BeNull();
        (await pre.AbrirAsync(outra, Guid.NewGuid())).Should().BeNull();
        (await pre.ResponderAsync(outra, ag, PerguntasDaPreConsulta.Motivo, "Troquei a resposta alheia", null)).Mensagem.Should().Be(ServicoDaPreConsulta.FraseNaoEncontrada);
        (await pre.EnviarAsync(outra, ag)).Mensagem.Should().Be(ServicoDaPreConsulta.FraseNaoEncontrada);
        var gravada = await a.Banco().Set<PreConsulta>().AsNoTracking().SingleAsync();
        (gravada.PacienteId, gravada.RespondidaEm, gravada.De(PerguntasDaPreConsulta.Motivo)!.Valor).Should().Be((c.Paciente, null, "Dor nas costas"));
        (await pre.AbrirAsync(c.Paciente, ag))!.Respostas.Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task PreConsulta_abre_tres_dias_antes_e_depois_do_horario_nao_edita()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var dia = Hoje.AddDays(6); // quarta, 18/11
        var ag = await MarcadoEmAsync(c, dia, 9);
        var pre = PreConsultas(a);

        // Seis dias antes: ainda não abre (nem o botão, nem a gravação).
        (await pre.DoPacienteAsync(c.Paciente)).Should().BeEmpty();
        (await pre.AbrirAsync(c.Paciente, ag))!.PodeEditar.Should().BeFalse();
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Cedo demais", null)).Mensagem.Should().Be(ServicoDaPreConsulta.FraseCedo);
        (await a.Banco().Set<PreConsulta>().CountAsync()).Should().Be(0);

        // Três dias antes: abre.
        a.Relogio.Hoje = dia.AddDays(-3);
        (await pre.DoPacienteAsync(c.Paciente)).Should().ContainSingle();
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas", null)).Sucesso.Should().BeTrue();
        (await pre.EnviarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();

        // No dia, um minuto antes da hora, ainda edita; na hora da consulta, não mais (nem responde, nem envia), mas lê o que contou.
        a.Relogio.Hoje = dia;
        a.Relogio.Hora = new TimeOnly(8, 59);
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Exames, PerguntasDaPreConsulta.Nao, null)).Sucesso.Should().BeTrue();
        a.Relogio.Hora = new TimeOnly(9, 0);
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Mudei depois da hora", null)).Mensagem.Should().Be(ServicoDaPreConsulta.FraseEncerrada);
        (await pre.EnviarAsync(c.Paciente, ag)).Mensagem.Should().Be(ServicoDaPreConsulta.FraseEncerrada);
        (await pre.DoPacienteAsync(c.Paciente)).Should().BeEmpty();
        var depois = await pre.AbrirAsync(c.Paciente, ag);
        (depois!.PodeEditar, depois.PorQueNao, depois.De(PerguntasDaPreConsulta.Motivo)!.Valor).Should().Be((false, ServicoDaPreConsulta.FraseEncerrada, "Dor nas costas"));
        (await a.Banco().Set<PreConsulta>().AsNoTracking().SingleAsync()).De(PerguntasDaPreConsulta.Motivo)!.Valor.Should().Be("Dor nas costas");
    }

    [FatoComBanco]
    public async Task PreConsulta_no_atendimento_le_quem_le_o_prontuario_fica_em_quem_leu_copia_para_a_evolucao_e_a_recepcao_so_ve_o_selo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoEmAsync(c, Hoje, 15);
        var pre = PreConsultas(a);
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas que piora ao sentar", null)).Sucesso.Should().BeTrue();
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Alergia, PerguntasDaPreConsulta.Sim, "Dipirona")).Sucesso.Should().BeTrue();
        (await pre.EnviarAsync(c.Paciente, ag)).Sucesso.Should().BeTrue();

        // A recepção: só o selo (os Ids do dia). Sem a permissão de ver a recepção, nem isso.
        Recepcao(c);
        (await pre.RespondidasNoDiaAsync(Hoje)).Should().Equal(ag);
        (await pre.RespondidasNoDiaAsync(Hoje.AddDays(1))).Should().BeEmpty();
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Pessoa Sem Recepção", [PermissoesDoConsultorio.Anexar], Guid.NewGuid());
        (await pre.RespondidasNoDiaAsync(Hoje)).Should().BeEmpty();

        Dra(c);
        var atendimento = (await Atos(a).IniciarAsync(ag)).Valor;

        // A recepção não lê o conteúdo (não lê o prontuário), e a tentativa não vira leitura registrada.
        Recepcao(c);
        (await pre.DoAtendimentoAsync(atendimento)).Should().BeNull();
        (await pre.CopiarParaAEvolucaoAsync(atendimento)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.PreConsulta)).Should().Be(0);

        // A médica do atendimento: o cartão com as respostas e a data; a leitura fica em "Quem leu o prontuário", sem o conteúdo.
        Dra(c);
        var cartao = await pre.DoAtendimentoAsync(atendimento);
        cartao.Should().NotBeNull();
        cartao!.Linhas.Should().Equal(new LinhaDaPreConsulta("Motivo da consulta", "Dor nas costas que piora ao sentar"), new LinhaDaPreConsulta("Alergia a remédio", "Sim · Dipirona"));
        (cartao.PacienteId, cartao.AlergiaInformada, cartao.AlergiaJaRegistrada, cartao.PodeCopiar, cartao.CopiadaEm).Should().Be((c.Paciente, "Dipirona", false, true, null));
        cartao.RespondidaEm.Should().Be(a.Relogio.Agora);
        var leitura = await a.Banco().Set<LeituraDoProntuario>().AsNoTracking().SingleAsync(l => l.Onde == OndeFoiLido.PreConsulta);
        (leitura.PacienteId, leitura.ReferenciaId, leitura.UsuarioNome).Should().Be((c.Paciente, (Guid?)cartao.Id, "Dra. Ana Exemplo"));
        leitura.Detalhe.Should().NotContain("Dor").And.NotContain("Dipirona");

        // A alergia informada NÃO entra sozinha no cadastro: só quando a médica confirma, pelo serviço de alergias de sempre.
        (await a.Banco().Set<ProblemaDoPaciente>().CountAsync()).Should().Be(0);
        (await a.Servico<IServicoDoClinico>().AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, cartao.AlergiaInformada))).Sucesso.Should().BeTrue();
        (await pre.DoAtendimentoAsync(atendimento))!.AlergiaJaRegistrada.Should().BeTrue();

        // Copiar para a evolução: o parágrafo editável, a marca de quando e a trilha (sem o conteúdo).
        var copia = await pre.CopiarParaAEvolucaoAsync(atendimento);
        copia.Sucesso.Should().BeTrue(copia.Mensagem);
        copia.Valor.Should().Be("Paciente refere, em pré-consulta pelo portal: motivo da consulta: Dor nas costas que piora ao sentar; alergia a remédio: sim (Dipirona).");
        (await a.Banco().Set<PreConsulta>().AsNoTracking().SingleAsync()).CopiadaParaAEvolucaoEm.Should().Be(a.Relogio.Agora);
        (await a.Banco().Set<AtendimentoClinico>().AsNoTracking().SingleAsync()).Evolucao.Should().BeNullOrEmpty("copiar só devolve o texto: quem grava a evolução é a médica");
        (await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(r => r.Acao == "consultorio.pre-consulta-copiada")).Resumo.Should().NotContain("Dor");

        // Outro profissional lê (lê o prontuário, e a leitura dele também fica registrada), mas não copia: o atendimento não é dele.
        OutroDr(c);
        (await pre.DoAtendimentoAsync(atendimento))!.PodeCopiar.Should().BeFalse();
        (await pre.CopiarParaAEvolucaoAsync(atendimento)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.PreConsulta && l.UsuarioNome == "Dr. Bruno Exemplo")).Should().Be(1);

        // Com o recurso desligado: o portal não oferece, não grava, e o cartão e o selo somem (o que foi respondido fica guardado).
        Dra(c);
        var desligada = new ServicoDaPreConsulta(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, new RecursoDesligado());
        (await desligada.DoAtendimentoAsync(atendimento)).Should().BeNull();
        var copiaDesligada = await desligada.CopiarParaAEvolucaoAsync(atendimento);
        (copiaDesligada.Sucesso, copiaDesligada.Mensagem).Should().Be((false, ServicoDaPreConsulta.FraseDesligada));
        (await desligada.DoPacienteAsync(c.Paciente)).Should().BeEmpty();
        Recepcao(c);
        (await desligada.RespondidasNoDiaAsync(Hoje)).Should().BeEmpty();
        (await a.Banco().Set<PreConsulta>().CountAsync()).Should().Be(1);
    }

    [FatoComBanco]
    public async Task PreConsulta_rascunho_nao_chega_ao_medico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoEmAsync(c, Hoje, 15);
        var pre = PreConsultas(a);
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Ainda estou escrevendo", null)).Sucesso.Should().BeTrue();
        Recepcao(c);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var atendimento = (await Atos(a).IniciarAsync(ag)).Valor;

        (await pre.DoAtendimentoAsync(atendimento)).Should().BeNull("o paciente não enviou");
        (await pre.CopiarParaAEvolucaoAsync(atendimento)).Sucesso.Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.PreConsulta)).Should().Be(0);
        // Depois de chegar, o paciente não edita mais pelo portal, e a frase diz o que fazer (não que a consulta foi desmarcada).
        var jaChegou = await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Motivo, "Já estou na clínica", null);
        (jaChegou.Sucesso, jaChegou.Mensagem).Should().Be((false, ServicoDaPreConsulta.FraseJaChegou));
        (await pre.AbrirAsync(c.Paciente, ag))!.PorQueNao.Should().Be(ServicoDaPreConsulta.FraseJaChegou);
    }

    [FatoComBanco]
    public async Task PreConsulta_acompanha_a_mescla_de_cadastros_o_paciente_que_fica_e_o_medico_continuam_vendo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var duplicada = await OutraPacienteAsync(c, new DateOnly(1990, 5, 20)); // a mesma data de nascimento do cadastro que fica
        var ag = await MarcadoEmAsync(c, Hoje, 15, duplicada);
        var pre = PreConsultas(a);
        (await pre.ResponderAsync(duplicada, ag, PerguntasDaPreConsulta.Motivo, "Dor nas costas", null)).Sucesso.Should().BeTrue();
        (await pre.EnviarAsync(duplicada, ag)).Sucesso.Should().BeTrue();
        (await pre.AbrirAsync(c.Paciente, ag)).Should().BeNull("antes da mescla a consulta é do outro cadastro");

        a.Usuario.Entrar("Marta Gerente", [.. DaRecepcao, PermissoesDaRecepcao.MesclarPacientes], Guid.NewGuid());
        var mescla = await a.Servico<IServicoDeMescla>().MesclarAsync(c.Paciente, duplicada, "Cadastrada duas vezes no balcão");
        mescla.Sucesso.Should().BeTrue(mescla.Mensagem);

        // O cadastro que fica: vê e continua editando a mesma pré-consulta; o que saiu não alcança mais.
        (await pre.DoPacienteAsync(c.Paciente)).Should().Equal(new PreConsultaDaConsulta(ag, true, true));
        (await pre.AbrirAsync(c.Paciente, ag))!.De(PerguntasDaPreConsulta.Motivo)!.Valor.Should().Be("Dor nas costas");
        (await pre.ResponderAsync(c.Paciente, ag, PerguntasDaPreConsulta.Exames, PerguntasDaPreConsulta.Sim, null)).Sucesso.Should().BeTrue();
        (await pre.AbrirAsync(duplicada, ag)).Should().BeNull();
        (await a.Banco().Set<PreConsulta>().CountAsync()).Should().Be(1);

        // A médica: o cartão do atendimento continua com o que o paciente contou.
        Recepcao(c);
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0004", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var atendimento = (await Atos(a).IniciarAsync(ag)).Valor;
        var cartao = await pre.DoAtendimentoAsync(atendimento);
        cartao!.Linhas.Should().Contain(new LinhaDaPreConsulta("Motivo da consulta", "Dor nas costas"));
        cartao.PacienteId.Should().Be(c.Paciente, "a alergia confirmada entra no cadastro que ficou");
        (await pre.CopiarParaAEvolucaoAsync(atendimento)).Sucesso.Should().BeTrue();
    }

    private sealed class RecursoDesligado : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(false);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => Task.FromResult(false);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }
}
