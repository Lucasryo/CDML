using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Entrada;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O portal do paciente sobre um PostgreSQL de verdade (dados fictícios): entrar sem revelar se o usuário existe, trocar a senha
/// no primeiro acesso, marcar consulta pagando por PIX ou na chegada, e nunca ver dado de outro paciente.
/// Hoje é quinta, 12/11/2026 (o relógio falso); a agenda da Dra. abre de segunda a sexta, das 8h às 17h, de 30 em 30 minutos.
/// </summary>
public class PortalDoPacienteTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid PacienteA, string UsuarioA, string SenhaA, Guid PacienteB, string UsuarioB, string SenhaB);

    private static DadosDoPaciente Paciente(string nome, string cpf) =>
        new(nome, null, new DateOnly(1982, 4, 2), cpf, SexoDoPaciente.Feminino, "(11) 90000-0003", null, null, null, false, false, false, null, null, null, null, null, null);

    private static async Task<Cenario> CenarioAsync(bool comPix = true)
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Portal", "CRM", "765432", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda]);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, null, null))).Sucesso.Should().BeTrue();
        var pacientes = a.Servico<IServicoDePacientes>();
        var pa = (await pacientes.CadastrarAsync(Paciente("Ana Fictícia Portal", RecepcaoNoBancoTests.Cpf("314159265")))).Valor;
        var pb = (await pacientes.CadastrarAsync(Paciente("Bruna Fictícia Portal", RecepcaoNoBancoTests.Cpf("271828182")))).Valor;
        var acessos = a.Servico<IServicoDeAcessoDoPaciente>();
        var ga = (await acessos.GerarAsync(pa)).Valor!;
        var gb = (await acessos.GerarAsync(pb)).Valor!;

        var banco = a.Banco();
        var autor = new Autor(null, "Renata Gestora");
        var agora = new DateTimeOffset(Hoje.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3));
        banco.Add(PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, null, null, "Consulta particular", 180m, new DateOnly(2026, 1, 1), autor, agora));
        if (comPix)
        {
            var config = await banco.Set<ConfiguracaoDoFinanceiro>().FirstOrDefaultAsync();
            if (config is null)
            {
                config = ConfiguracaoDoFinanceiro.Padrao();
                banco.Add(config);
            }

            config.DefinirRecebedor("contato@clinica-ficticia.invalid", "CLINICA FICTICIA", "SAO PAULO", null, null);
        }

        await banco.SaveChangesAsync();
        return new Cenario(a, prof.Valor, pa, ga.Usuario, ga.Senha, pb, gb.Usuario, gb.Senha);
    }

    private static DateOnly ProximoDiaUtil()
    {
        var d = Hoje.AddDays(1);
        while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
        return d;
    }

    [Fact]
    public void Portal_e_pagina_de_servidor_sem_circuito_como_a_entrada()
    {
        ModoDasTelasDeEntrada.EhTelaDeEntrada(new PathString("/portal")).Should().BeTrue();
        ModoDasTelasDeEntrada.EhTelaDeEntrada(new PathString("/portal/consultas")).Should().BeTrue();
        ModoDasTelasDeEntrada.EhTelaDeEntrada(new PathString("/recepcao/pacientes")).Should().BeFalse();
        ModoDasTelasDeEntrada.EhTelaDeEntrada(new PathString("/portalzinho")).Should().BeFalse("só o segmento /portal, não um prefixo qualquer");
    }

    [Fact]
    public void Sessao_do_portal_le_so_o_principal_do_proprio_esquema()
    {
        var s = new SessaoDoPortal(Guid.NewGuid(), Guid.NewGuid(), "Ana Fictícia", "Ana", Guid.NewGuid(), true);
        CDML.Web.Portal.SessaoNoPortal.Ler(CDML.Web.Portal.SessaoNoPortal.Principal(s)).Should().Be(s);
        var daEquipe = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [new System.Security.Claims.Claim(CDML.Web.Portal.SessaoNoPortal.AfirmacaoPaciente, Guid.NewGuid().ToString())], "CDML.Sessao"));
        CDML.Web.Portal.SessaoNoPortal.Ler(daEquipe).Should().BeNull("a sessão da equipe não abre o portal");
    }

    [FatoComBanco]
    public async Task Entrada_nao_revela_usuario_bloqueia_na_quinta_e_a_troca_de_senha_derruba_a_sessao_antiga()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();

        (await portal.EntrarAsync("nao.existe", "Qualquer!Senha123")).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada);
        (await portal.EntrarAsync(c.UsuarioA, "Errada!Senha1234")).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada, "mesma frase: não diz se o usuário existe");

        var entrou = await portal.EntrarAsync(c.UsuarioA.ToUpperInvariant() + " ", c.SenhaA);
        entrou.Sessao.Should().NotBeNull(entrou.Frase);
        entrou.Sessao!.TrocarSenha.Should().BeTrue("a senha da clínica é provisória");
        entrou.Sessao.PacienteId.Should().Be(c.PacienteA);

        (await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, c.SenhaA, c.SenhaA, c.SenhaA)).Campo.Should().Be("nova", "não pode repetir a provisória");
        (await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, c.SenhaA, "curta", "curta")).Campo.Should().Be("nova");
        (await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, c.SenhaA, "Minha frase de sol 2026", "Outra frase")).Campo.Should().Be("confirmacao");
        // Primeiro acesso (D081): a provisória acabou de abrir a sessão; a tela não pede a senha atual de novo.
        var trocou = await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, null, "Minha frase de sol 2026", "Minha frase de sol 2026");
        trocou.Sucesso.Should().BeTrue(trocou.Mensagem);
        trocou.Valor!.TrocarSenha.Should().BeFalse();
        (await portal.SessaoAsync(entrou.Sessao.AcessoId, entrou.Sessao.Carimbo)).Should().BeNull("a senha mudou: a sessão antiga cai");
        (await portal.SessaoAsync(trocou.Valor.AcessoId, trocou.Valor.Carimbo)).Should().NotBeNull();
        (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao.Should().BeNull("a provisória não vale mais");

        for (var i = 1; i < 5; i++) (await portal.EntrarAsync(c.UsuarioB, $"Errada!Senha{i:0000}")).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada);
        (await portal.EntrarAsync(c.UsuarioB, "Errada!Senha0005")).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada, "a frase única não revela o bloqueio");
        var bloqueado = await portal.EntrarAsync(c.UsuarioB, c.SenhaB);
        bloqueado.Sessao.Should().BeNull("bloqueado, nem a senha certa entra");
        bloqueado.Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada);
    }

    [FatoComBanco]
    public async Task Paciente_desativado_ou_mesclado_perde_o_portal_e_a_sessao_aberta_cai()
    {
        // Decisão do dono (19/11): o acesso fica inativo no mesmo salvamento da desativação ou da mescla; o cadastro que fica
        // não herda a senha do outro.
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        var deA = (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao!;
        var deB = (await portal.EntrarAsync(c.UsuarioB, c.SenhaB)).Sessao!;

        // O cadastro que fica é outro, sem CPF (a mescla recusa CPFs diferentes): B sai e perde o portal.
        var fica = Guid.Empty;
        await a.Usuario.ComAsync(PermissoesDaRecepcao.CadastrarPaciente, async () =>
        {
            var cadastro = await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Bruna Fictícia Portal Dois", RecepcaoNoBancoTests.Cpf("271828182")) with { Cpf = null });
            cadastro.Sucesso.Should().BeTrue(cadastro.Mensagem);
            fica = cadastro.Valor;
        });
        await a.Usuario.ComAsync(PermissoesDaRecepcao.MesclarPacientes, async () =>
            { var r = await a.Servico<IServicoDeMescla>().MesclarAsync(fica, c.PacienteB, "Cadastro em dobro"); r.Sucesso.Should().BeTrue(r.Mensagem); });
        (await portal.SessaoAsync(deB.AcessoId, deB.Carimbo)).Should().BeNull("quem sai na mescla perde o portal");
        (await portal.EntrarAsync(c.UsuarioB, c.SenhaB)).Sessao.Should().BeNull("a senha de quem saiu não abre o cadastro que fica");

        await a.Usuario.ComAsync(CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro.EditarCadastros, async () =>
            { (await a.Servico<CDML.Aplicacao.Cadastros.IServicoDeContrapartes>().DefinirAtivaAsync(c.PacienteA, false)).Sucesso.Should().BeTrue(); });
        (await portal.SessaoAsync(deA.AcessoId, deA.Carimbo)).Should().BeNull("o paciente desativado perde a sessão aberta");
        (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao.Should().BeNull("e não entra mais");
    }

    [FatoComBanco]
    public async Task Troca_de_senha_no_portal_conta_as_falhas_e_ao_bloquear_derruba_a_sessao()
    {
        // Segurança (auditoria de 19/11): quem pega um aparelho com o portal aberto não testa a senha atual sem limite.
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        var primeiro = await portal.EntrarAsync(c.UsuarioA, c.SenhaA);
        (await portal.TrocarSenhaAsync(primeiro.Sessao!.AcessoId, null, "Minha frase de sol 2026", "Minha frase de sol 2026")).Sucesso.Should().BeTrue();
        var entrou = await portal.EntrarAsync(c.UsuarioA, "Minha frase de sol 2026");
        entrou.Sessao!.TrocarSenha.Should().BeFalse("a troca comum, depois do primeiro acesso, pede a senha atual");
        (await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, "nao-e-a-atual", "Outra frase de lua 2026", "Outra frase de lua 2026")).Campo.Should().Be("atual");

        for (var i = 2; i < 5; i++)
        {
            (await portal.TrocarSenhaAsync(entrou.Sessao!.AcessoId, $"Errada!Senha{i:0000}", "Minha frase de sol 2026", "Minha frase de sol 2026")).Campo.Should().Be("atual");
        }

        (await portal.TrocarSenhaAsync(entrou.Sessao!.AcessoId, "Errada!Senha0005", "Minha frase de sol 2026", "Minha frase de sol 2026")).Mensagem
            .Should().Be(ServicoDoPortalDoPaciente.FraseDoBloqueio);
        (await portal.SessaoAsync(entrou.Sessao.AcessoId, entrou.Sessao.Carimbo)).Should().BeNull("ao bloquear, a sessão aberta cai");
        (await portal.TrocarSenhaAsync(entrou.Sessao.AcessoId, "Minha frase de sol 2026", "Outra frase de lua 2026", "Outra frase de lua 2026")).Sucesso.Should().BeFalse("bloqueado, nem a senha certa troca");
    }

    [FatoComBanco]
    public async Task Senhas_erradas_em_paralelo_no_portal_bloqueiam_e_a_certa_depois_nao_entra()
    {
        // Pentest 20/11: a corrida no contador valia também para o portal. Cada tentativa num escopo próprio, como na web.
        var c = await CenarioAsync();
        await using var a = c.A;

        async Task<EntradaNoPortal> TentarAsync(string senha)
        {
            await using var escopo = a.Escopos.CreateAsyncScope();
            return await escopo.ServiceProvider.GetRequiredService<IServicoDoPortalDoPaciente>().EntrarAsync(c.UsuarioA, senha);
        }

        var erradas = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => TentarAsync($"Errada!Senha{i:0000}"))));
        erradas.Should().OnlyContain(r => r.Sessao == null);
        (await TentarAsync(c.SenhaA)).Sessao.Should().BeNull("as falhas simultâneas somam no banco e bloqueiam na quinta");
    }

    [FatoComBanco]
    public async Task Sair_do_portal_derruba_a_sessao_no_servidor()
    {
        // Pentest 20/11: sair só apagava o cookie deste navegador; uma cópia do cookie continuava valendo.
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        var s = (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao!;
        (await portal.SessaoAsync(s.AcessoId, s.Carimbo)).Should().NotBeNull();

        await portal.SairAsync(s.AcessoId);

        (await portal.SessaoAsync(s.AcessoId, s.Carimbo)).Should().BeNull("o carimbo da sessão copiada não vale mais");
        (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao.Should().NotBeNull("entrar de novo continua normal");
    }

    [FatoComBanco]
    public async Task Senha_provisoria_vence_em_72_horas_o_portal_diz_e_a_recepcao_gera_outra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();

        a.Relogio.Hoje = Hoje.AddDays(3);
        (await portal.EntrarAsync(c.UsuarioA, c.SenhaA)).Sessao.Should().NotBeNull("72 horas exatas ainda valem");

        a.Relogio.Hoje = Hoje.AddDays(4);
        var vencida = await portal.EntrarAsync(c.UsuarioA, c.SenhaA);
        vencida.Sessao.Should().BeNull();
        vencida.Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaProvisoriaVencida);
        (await portal.EntrarAsync(c.UsuarioA, "Errada!Senha1234")).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada,
            "quem não sabe a senha não fica sabendo que ela venceu");

        var nova = await a.Servico<IServicoDeAcessoDoPaciente>().NovaSenhaAsync(c.PacienteA);
        nova.Sucesso.Should().BeTrue(nova.Mensagem);
        var entrou = await portal.EntrarAsync(nova.Valor!.Usuario, nova.Valor.Senha);
        entrou.Sessao.Should().NotBeNull(entrou.Frase);
        entrou.Sessao!.TrocarSenha.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Marcar_pelo_portal_ocupa_o_horario_traz_o_pix_e_so_o_proprio_paciente_ve()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        var dia = ProximoDiaUtil();

        (await portal.ProfissionaisAsync()).Should().ContainSingle(p => p.Id == c.Profissional);
        var livres = await portal.HorariosLivresAsync(c.Profissional, dia);
        livres.Should().Contain(new TimeOnly(9, 0));
        (await portal.HorariosLivresAsync(c.Profissional, Hoje.AddDays(RegrasDoPortal.DiasParaMarcar + 1))).Should().BeEmpty("além do prazo de marcação");

        var r = await portal.MarcarAsync(c.PacienteA, c.Profissional, dia, new TimeOnly(9, 0));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Valor.Should().Be(180m);
        r.Valor.Pix.Should().NotBeNull("a clínica configurou o recebedor do PIX");
        a.Pix.Gerados.Should().Contain(g => g.Valor == 180m);
        (await portal.HorariosLivresAsync(c.Profissional, dia)).Should().NotContain(new TimeOnly(9, 0));

        (await portal.MarcarAsync(c.PacienteB, c.Profissional, dia, new TimeOnly(9, 0))).Campo.Should().Be("inicio", "o horário já foi ocupado");
        (await portal.MarcarAsync(c.PacienteA, c.Profissional, dia, new TimeOnly(10, 0))).Campo.Should().Be("data", "já tem horário com a mesma profissional no dia");

        (await portal.ConsultasAsync(c.PacienteA)).Should().ContainSingle(x => x.AgendamentoId == r.Valor.AgendamentoId && x.Futura && !x.Pago);
        (await portal.ConsultasAsync(c.PacienteB)).Should().BeEmpty("B não vê a consulta de A");
        (await portal.PendenciasAsync(c.PacienteA)).Should().ContainSingle(p => p.Valor == 180m && p.Pix != null);
        (await portal.PendenciasAsync(c.PacienteB)).Should().BeEmpty();
        var inicio = await portal.InicioAsync(c.PacienteA);
        inicio.Proxima!.AgendamentoId.Should().Be(r.Valor.AgendamentoId);
        inicio.TotalAPagar.Should().Be(180m);

        var ag = await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == r.Valor.AgendamentoId);
        (ag.ConvenioId, ag.CriadoPorNome, ag.Data, ag.Inicio).Should().Be(((Guid?)null, RegrasDoPortal.AutorDoPortal, dia, new TimeOnly(9, 0)));
    }

    [FatoComBanco]
    public async Task Sem_pix_configurado_a_marcacao_diz_para_pagar_na_chegada()
    {
        var c = await CenarioAsync(comPix: false);
        await using var a = c.A;
        var r = await a.Servico<IServicoDoPortalDoPaciente>().MarcarAsync(c.PacienteA, c.Profissional, ProximoDiaUtil(), new TimeOnly(14, 0));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Pix.Should().BeNull();
        r.Valor.FraseDoPagamento.Should().Contain("pague na chegada");
    }

    [FatoComBanco]
    public async Task Documento_de_outro_paciente_nao_abre_nem_aparece_na_lista()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var marcado = await a.Servico<IServicoDoPortalDoPaciente>().MarcarAsync(c.PacienteB, c.Profissional, ProximoDiaUtil(), new TimeOnly(11, 0));
        var banco = a.Banco();
        var autor = new Autor(null, "Dra. Exemplo Portal");
        var agora = new DateTimeOffset(Hoje.ToDateTime(new TimeOnly(11, 30)), TimeSpan.FromHours(-3));
        var ag = await banco.Set<Agendamento>().SingleAsync(x => x.Id == marcado.Valor!.AgendamentoId);
        ag.RegistrarChegada(ag.Data, autor, agora);
        var atendimento = AtendimentoClinico.Abrir(ag, ag.Data, autor, agora);
        var receita = Prescricao.Emitir(atendimento, ["Dipirona 500 mg, 1 comprimido se dor"], "Repouso relativo", autor, agora);
        banco.Add(atendimento);
        banco.Add(receita);
        await banco.SaveChangesAsync();
        var portal = a.Servico<IServicoDoPortalDoPaciente>();

        (await portal.DocumentosAsync(c.PacienteB)).Should().ContainSingle(d => d.Tipo == "receita" && d.Id == receita.Id);
        var folha = await portal.DocumentoAsync(c.PacienteB, "receita", receita.Id);
        folha!.Itens.Should().ContainSingle().Which.Should().Contain("Dipirona");
        folha.Paciente.Should().Be("Bruna Fictícia Portal");

        (await portal.DocumentosAsync(c.PacienteA)).Should().BeEmpty("A não vê a receita de B");
        (await portal.DocumentoAsync(c.PacienteA, "receita", receita.Id)).Should().BeNull("nem pelo endereço direto");
        (await portal.DocumentoAsync(c.PacienteB, "tipo-inventado", receita.Id)).Should().BeNull();
    }
}
