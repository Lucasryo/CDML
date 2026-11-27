using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O acesso do paciente ao portal (decisão do dono, 19/11/2026): usuário pelo e-mail ou pelo nome, senha provisória forte que troca
/// no primeiro acesso, e-mail automático "não responda". Dados fictícios.
/// </summary>
public class AcessoDoPacienteTests
{
    [Theory]
    [InlineData("Maria da Conceição Souza", null, "maria.souza")]
    [InlineData("  JOSÉ  dos   Santos ", null, "jose.santos")]
    [InlineData("Ana", null, "ana")]
    [InlineData("Luíza D'Ávila", null, "luiza.avila")]
    [InlineData("Maria Souza", "Maria.Souza@Exemplo.COM ", "maria.souza@exemplo.com")]
    [InlineData("", null, "paciente")]
    public void Usuario_vem_do_email_quando_ha_senao_do_nome_sem_acento(string nome, string? email, string esperado) =>
        RegrasDoAcessoDoPaciente.Sugerir(nome, email).Should().Be(esperado);

    [Fact]
    public void Usuario_repetido_ganha_numero_e_no_email_o_numero_vai_antes_do_arroba()
    {
        RegrasDoAcessoDoPaciente.Livre("maria.souza", ["maria.souza", "maria.souza2"]).Should().Be("maria.souza3");
        RegrasDoAcessoDoPaciente.Livre("maria.souza", ["outra.pessoa"]).Should().Be("maria.souza");
        RegrasDoAcessoDoPaciente.Livre("ana@exemplo.com", ["ana@exemplo.com"]).Should().Be("ana2@exemplo.com");
    }

    [Fact]
    public void Senha_gerada_e_forte_aleatoria_sem_caracteres_que_se_confundem_e_passa_na_politica()
    {
        var senhas = Enumerable.Range(0, 200).Select(_ => RegrasDoAcessoDoPaciente.GerarSenha("maria.souza")).ToList();
        senhas.Distinct().Should().HaveCount(200, "a senha é aleatória de verdade");
        foreach (var s in senhas)
        {
            s.Should().HaveLength(RegrasDoAcessoDoPaciente.TamanhoDaSenhaGerada);
            // v86: sem símbolo (difícil no celular); a forma inteira está em PortalSenhaFacilTests.
            s.Should().MatchRegex("[A-Z]").And.MatchRegex("[a-z]").And.MatchRegex("[0-9]").And.NotMatchRegex(@"[!@#$%&*?+]");
            s.Should().NotContainAny("0", "O", "1", "l", "I");
            PoliticaDeSenha.Conferir(s, "maria.souza").Should().BeNull();
        }
    }

    [Fact]
    public void Acesso_nasce_pedindo_troca_bloqueia_na_quinta_falha_e_a_troca_muda_o_carimbo()
    {
        var agora = new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.FromHours(-3));
        var a = AcessoDoPaciente.Criar(Guid.NewGuid(), " Maria.Souza ", "hash-1", "Joana Recepção", agora);
        a.Usuario.Should().Be("maria.souza");
        a.TrocarSenhaNoProximoAcesso.Should().BeTrue();
        for (var i = 1; i < AcessoDoPaciente.TentativasAntesDoBloqueio; i++) a.RegistrarFalha(agora).Should().BeFalse();
        a.RegistrarFalha(agora).Should().BeTrue();
        a.EstaBloqueado(agora.AddMinutes(1)).Should().BeTrue();
        var carimbo = a.CarimboDeSeguranca;
        a.TrocarSenha("hash-2");
        a.TrocarSenhaNoProximoAcesso.Should().BeFalse();
        a.CarimboDeSeguranca.Should().NotBe(carimbo);
        a.DefinirSenhaProvisoria("hash-3", agora);
        a.TrocarSenhaNoProximoAcesso.Should().BeTrue();
        a.EstaBloqueado(agora.AddMinutes(1)).Should().BeFalse("a nova senha da recepção desbloqueia");
    }

    [Fact]
    public void Email_do_acesso_diz_que_e_automatico_e_nao_deve_ser_respondido()
    {
        var m = ServicoDeAcessoDoPaciente.MensagemDoAcesso("Clínica Fictícia", "Maria Souza", "maria@exemplo.com", "maria@exemplo.com", "Abc!2345defGHjk7", "chave-1");
        m.CorpoTexto.Should().Contain(CDML.Aplicacao.Email.MolduraDoEmail.AvisoAutomatico).And.Contain("Senha provisória: Abc!2345defGHjk7").And.Contain("Olá, Maria.");
        m.CorpoHtml.Should().Contain(CDML.Aplicacao.Email.MolduraDoEmail.AvisoAutomatico).And.Contain("Abc!2345defGHjk7");
        m.Assunto.Should().Contain("Clínica Fictícia");
    }

    private static DadosDoPaciente Paciente(string nome, string? email, string cpf) =>
        new(nome, null, new DateOnly(1985, 6, 10), cpf, SexoDoPaciente.Feminino, "(11) 90000-0002", null, email, null, false, false, false, null,
            null, null, null, null, null);

    [FatoComBanco]
    public async Task Cadastro_gera_o_acesso_manda_o_email_guarda_so_o_hash_e_nao_gera_duas_vezes()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var pacientes = a.Servico<IServicoDePacientes>();
        var comEmail = (await pacientes.CadastrarAsync(Paciente("Maria Fictícia Souza", "maria.ficticia@exemplo.com", RecepcaoNoBancoTests.Cpf("527461893")))).Valor;
        var semEmail = (await pacientes.CadastrarAsync(Paciente("Maria Fictícia Souza Lima", null, RecepcaoNoBancoTests.Cpf("638572914")))).Valor;
        var outraSemEmail = (await pacientes.CadastrarAsync(Paciente("Maria Outra Lima", null, RecepcaoNoBancoTests.Cpf("749683125")))).Valor;
        var portal = a.Servico<IServicoDeAcessoDoPaciente>();

        var r1 = await portal.GerarAsync(comEmail);
        r1.Sucesso.Should().BeTrue(r1.Mensagem);
        r1.Valor!.Usuario.Should().Be("maria.ficticia@exemplo.com");
        r1.Valor.Entrega.Should().Be(EntregaDaSenha.EmailEnviado);
        a.Email.Enviadas.Should().ContainSingle().Which.CorpoTexto.Should().Contain(r1.Valor.Senha).And.Contain(CDML.Aplicacao.Email.MolduraDoEmail.AvisoAutomatico);

        var r2 = await portal.GerarAsync(semEmail);
        r2.Valor!.Usuario.Should().Be("maria.lima");
        r2.Valor.Entrega.Should().Be(EntregaDaSenha.SemEmail);
        var r3 = await portal.GerarAsync(outraSemEmail);
        r3.Valor!.Usuario.Should().Be("maria.lima2", "o mesmo nome de entrada ganha número");

        var deNovo = await portal.GerarAsync(comEmail);
        deNovo.Sucesso.Should().BeFalse();
        deNovo.Mensagem.Should().Contain("já tem acesso").And.Contain("Gerar nova senha");

        {
            var banco = a.Banco();
            var gravado = await banco.Set<AcessoDoPaciente>().SingleAsync(x => x.PacienteId == comEmail);
            gravado.HashDaSenha.Should().NotContain(r1.Valor.Senha, "a senha nunca vai em texto ao banco");
            gravado.TrocarSenhaNoProximoAcesso.Should().BeTrue();
            (await banco.Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().AnyAsync(t => t.Acao == "portal.acesso-gerado" && t.Resumo.Contains("maria.ficticia@exemplo.com")))
                .Should().BeTrue();
            (await banco.Set<CDML.Dominio.Financeiro.RegistroDeAuditoria>().AnyAsync(t => t.Resumo.Contains(r1.Valor.Senha)))
                .Should().BeFalse("a trilha nunca guarda a senha");
        }

        var nova = await portal.NovaSenhaAsync(comEmail);
        nova.Sucesso.Should().BeTrue(nova.Mensagem);
        nova.Valor!.Senha.Should().NotBe(r1.Valor.Senha);
        (await portal.SituacaoAsync(comEmail)).Should().Match<SituacaoDoAcessoDoPaciente>(s => s.Existe && s.TrocarSenhaNoProximoAcesso && s.Usuario == "maria.ficticia@exemplo.com");
    }

    [FatoComBanco]
    public async Task Email_que_falha_nao_desfaz_o_acesso_e_a_tela_manda_entregar_a_folha()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var id = (await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Paula Fictícia Ramos", "paula.ficticia@exemplo.com", RecepcaoNoBancoTests.Cpf("851794236")))).Valor;
        a.Email.Resposta = DesfechoExterno.NaoSeSabe;

        var r = await a.Servico<IServicoDeAcessoDoPaciente>().GerarAsync(id);

        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.Entrega.Should().Be(EntregaDaSenha.EmailIncerto);
        r.Valor.FraseDaEntrega.Should().Contain("Não reenviamos sozinhos").And.Contain("folha de acesso impressa");
        (await a.Servico<IServicoDeAcessoDoPaciente>().SituacaoAsync(id)).Existe.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Sem_permissao_de_cadastrar_paciente_nao_gera_acesso()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var id = (await a.Servico<IServicoDePacientes>().CadastrarAsync(Paciente("Carla Fictícia Nunes", null, RecepcaoNoBancoTests.Cpf("962815347")))).Valor;
        a.Usuario.Entrar("Diego Faturamento", [PermissoesDaRecepcao.Ver]);

        var r = await a.Servico<IServicoDeAcessoDoPaciente>().GerarAsync(id);

        r.Sucesso.Should().BeFalse();
        a.Email.Enviadas.Should().BeEmpty();
    }
}
