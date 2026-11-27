using CDML.Aplicacao.Portal;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Portal;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v86: "gerei o acesso do paciente e deu senha incorreta". A causa na produção foi o login do portal digitado na entrada da
/// EQUIPE (caso c, provado em EntradaDaEquipeComLoginDoPortalTests). Aqui, os outros dois casos reproduzidos no banco: (a) a senha
/// colada com espaço ou digitada sem os hífens, e (b) "Gerar nova senha" invalida a folha anterior. E a senha provisória fácil de
/// digitar no celular ("K7mP-4xQa-9w"). Dados fictícios.
/// </summary>
public class PortalSenhaFacilTests
{
    [Fact]
    public void Senha_provisoria_tem_10_letras_e_numeros_em_grupos_sem_simbolo_nem_ambiguo_e_passa_na_politica()
    {
        var senhas = Enumerable.Range(0, 300).Select(_ => RegrasDoAcessoDoPaciente.GerarSenha("maria.souza")).ToList();
        senhas.Distinct().Should().HaveCount(300, "a senha é aleatória de verdade");
        foreach (var s in senhas)
        {
            s.Should().MatchRegex("^[A-Za-z2-9]{4}-[A-Za-z2-9]{4}-[A-Za-z2-9]{2}$");
            s.Should().HaveLength(RegrasDoAcessoDoPaciente.TamanhoDaSenhaGerada);
            s.Replace("-", string.Empty, StringComparison.Ordinal).Should().MatchRegex("[A-Z]").And.MatchRegex("[a-z]").And.MatchRegex("[2-9]");
            s.Should().NotContainAny("0", "O", "1", "l", "I", "!", "@", "#", "$", "%", "&", "*", "?", "+");
            PoliticaDeSenha.Conferir(s, "maria.souza").Should().BeNull();
        }
    }

    [Fact]
    public void Formas_digitadas_aparam_espaco_e_devolvem_os_hifens_so_na_provisoria()
    {
        RegrasDoAcessoDoPaciente.FormasDigitadas(" K7mP-4xQa-9w ", provisoria: true).Should().Equal(" K7mP-4xQa-9w ", "K7mP-4xQa-9w");
        RegrasDoAcessoDoPaciente.FormasDigitadas("K7mP4xQa9w", provisoria: true).Should().Equal("K7mP4xQa9w", "K7mP-4xQa-9w");
        RegrasDoAcessoDoPaciente.FormasDigitadas("K7mP 4xQa 9w", provisoria: true).Should().Equal("K7mP 4xQa 9w", "K7mP-4xQa-9w");
        RegrasDoAcessoDoPaciente.FormasDigitadas("K7mP4xQa9w", provisoria: false).Should().Equal(["K7mP4xQa9w"], "a senha criada pelo paciente vale como ele a criou");
        RegrasDoAcessoDoPaciente.FormasDigitadas("k7mp4xqa9w", provisoria: true).Should().NotContain("K7mP-4xQa-9w", "maiúscula e minúscula continuam diferentes");
    }

    private static async Task<(AmbienteComBanco A, Guid Paciente, AcessoGerado Gerado)> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 11, 27));
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var p = await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Clara Fictícia Senha", null, new DateOnly(1990, 5, 6), null,
            SexoDoPaciente.Feminino, "(11) 90000-0301", null, null, null, false, false, false, null, null, null, null, null, null));
        p.Sucesso.Should().BeTrue(p.Mensagem);
        var g = await a.Servico<IServicoDeAcessoDoPaciente>().GerarAsync(p.Valor);
        g.Sucesso.Should().BeTrue(g.Mensagem);
        return (a, p.Valor, g.Valor!);
    }

    [FatoComBanco]
    public async Task Caso_a_senha_colada_com_espaco_ou_sem_os_hifens_entra()
    {
        var (a, _, g) = await CenarioAsync();
        await using var _a = a;
        var semHifens = g.Senha.Replace("-", string.Empty, StringComparison.Ordinal);
        (await a.Servico<IServicoDoPortalDoPaciente>().EntrarAsync($" {g.Usuario.ToUpperInvariant()} ", $" {semHifens} ")).Sessao
            .Should().NotBeNull("o celular cola com espaço e a pessoa pula os hífens");
    }

    [FatoComBanco]
    public async Task Prova_negativa_senha_errada_conta_uma_tentativa_so_e_maiuscula_trocada_nao_entra()
    {
        var (a, pacienteId, g) = await CenarioAsync();
        await using var _a = a;
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        // A maiúscula automática do teclado troca a primeira letra: a senha não perde força, então não entra (o campo agora desliga).
        // A senha pode começar por algarismo ("4Nat-2Uxp-67"): troca a PRIMEIRA LETRA, senão a "trocada" é a própria senha (instável, v86).
        var i = g.Senha.IndexOf(g.Senha.First(char.IsLetter));
        var trocada = g.Senha[..i] + (char.IsUpper(g.Senha[i]) ? char.ToLowerInvariant(g.Senha[i]) : char.ToUpperInvariant(g.Senha[i])) + g.Senha[(i + 1)..];
        trocada.Should().NotBe(g.Senha);
        (await portal.EntrarAsync(g.Usuario, trocada)).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada);
        (await portal.EntrarAsync(g.Usuario, "Abcd-Efgh-23")).Sessao.Should().BeNull();
        var acesso = await a.Banco().Set<AcessoDoPaciente>().AsNoTracking().SingleAsync(x => x.PacienteId == pacienteId);
        acesso.FalhasSeguidas.Should().Be(2, "cada envio errado conta uma vez, mesmo conferindo três formas");
    }

    [FatoComBanco]
    public async Task Caso_b_gerar_nova_senha_invalida_a_folha_anterior()
    {
        var (a, pacienteId, primeira) = await CenarioAsync();
        await using var _a = a;
        var nova = await a.Servico<IServicoDeAcessoDoPaciente>().NovaSenhaAsync(pacienteId);
        nova.Sucesso.Should().BeTrue(nova.Mensagem);
        var portal = a.Servico<IServicoDoPortalDoPaciente>();
        (await portal.EntrarAsync(primeira.Usuario, primeira.Senha)).Frase.Should().Be(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada, "a folha da 1ª senha não vale mais");
        (await portal.EntrarAsync(nova.Valor!.Usuario, nova.Valor.Senha)).Sessao.Should().NotBeNull();
    }
}
