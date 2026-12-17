using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// A ficha cadastral impressa (dono, 17/12/2026, issue #10): identificação, endereço, contato e convênio, para a clínica do exame.
/// Nada clínico; o que falta sai "—", nunca palpite; só com Recepcao.ImprimirFicha, e cada impressão fica na trilha.
/// </summary>
public class FichaImpressaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 15, 9, 40, 0, TimeSpan.FromHours(-3));

    private static DadosDoPaciente Dados(string? observacao = null, string? responsavel = null, string? parentesco = null, string? endereco = null,
        SexoDoPaciente sexo = SexoDoPaciente.NaoInformado, string? email = null) =>
        new("Marta Fictícia Teste", null, new DateOnly(1984, 5, 2), null, sexo, "(21) 90000-0001", null, email, endereco, false, false, false, null,
            responsavel, parentesco, null, null, observacao);

    private static FichaDoPaciente Ficha(DadosDoPaciente d, string? cpf = null, int? idade = 42, bool menor = false, params CarteirinhaNaFicha[] carteirinhas) =>
        new(Guid.NewGuid(), d, cpf, idade, menor, null, null, carteirinhas, [], "Recepção Fictícia", Agora);

    private static string Valor(FichaImpressa f, string marcador) => f.Linhas.Single(l => l.Marcador == marcador).Valor;

    [Fact]
    public void Campo_que_o_cadastro_nao_tem_sai_travessao_e_sem_convenio_e_particular()
    {
        var f = RegrasDaFichaImpressa.Montar(Ficha(Dados()), Agora);

        foreach (var m in new[] { "cpf", "sexo", "rg", "mae", "endereco", "email", "carteirinha" }) Valor(f, m).Should().Be("—", m);
        Valor(f, "nome").Should().Be("Marta Fictícia Teste");
        Valor(f, "nascimento").Should().Be("02/05/1984 (42 anos)");
        Valor(f, "telefones").Should().Be("(21) 90000-0001");
        Valor(f, "convenio").Should().Be("Particular");
        f.Linhas.Should().NotContain(l => l.Marcador == "responsavel" || l.Marcador == "nome-social", "adulto sem responsável e sem nome social");
    }

    [Fact]
    public void Rg_vem_da_observacao_da_importacao_e_a_mae_so_quando_a_responsavel_e_a_mae()
    {
        var d = Dados("Prefere manhã · RG: 12.345.678-9 SSP/RJ · Nome de registro na Amplimed", "Ana Fictícia Teste", "mãe", "Rua Fictícia, 10 · Centro · Saquarema/RJ",
            SexoDoPaciente.Feminino, "marta@exemplo.invalid");
        var f = RegrasDaFichaImpressa.Montar(Ficha(d, "123.456.789-09", carteirinhas: new CarteirinhaNaFicha(Guid.NewGuid(), Guid.NewGuid(), "Convênio Fictício BR", "BR-0042", new DateOnly(2027, 3, 31), false, true)), Agora);

        Valor(f, "rg").Should().Be("12.345.678-9 SSP/RJ");
        Valor(f, "mae").Should().Be("Ana Fictícia Teste");
        Valor(f, "sexo").Should().Be("Feminino");
        Valor(f, "cpf").Should().Be("123.456.789-09");
        Valor(f, "endereco").Should().Be("Rua Fictícia, 10 · Centro · Saquarema/RJ");
        Valor(f, "convenio").Should().Be("Convênio Fictício BR");
        Valor(f, "carteirinha").Should().Be("BR-0042 · validade 31/03/2027");
        Valor(f, "responsavel").Should().StartWith("Ana Fictícia Teste · mãe");

        RegrasDaFichaImpressa.Mae("João Fictício Teste", "Pai").Should().BeNull("o pai não é a mãe: nunca palpite");
        RegrasDaFichaImpressa.Rg("Prefere manhã").Should().BeNull();
    }

    [Fact]
    public void A_ficha_impressa_nao_leva_nada_clinico_nem_a_observacao_administrativa()
    {
        var f = RegrasDaFichaImpressa.Montar(Ficha(Dados("Alergia a dipirona · RG: 1234567")), Agora);

        f.Linhas.Select(l => l.Rotulo).Should().Equal("Nome completo", "CPF", "Nascimento", "Sexo", "RG", "Nome da mãe", "Endereço", "Telefones", "E-mail", "Convênio", "Carteirinha");
        f.Linhas.Should().NotContain(l => l.Valor.Contains("dipirona", StringComparison.OrdinalIgnoreCase), "a observação nunca sai da clínica inteira");
        Valor(f, "rg").Should().Be("1234567");
    }

    [Fact]
    public void A_permissao_nasce_com_a_recepcao_e_o_gerente_e_nao_com_o_profissional()
    {
        var catalogo = new CatalogoDePermissoes(CatalogoDePermissoes.AssembliesDoSistema());
        catalogo.Existe(PermissoesDaRecepcao.ImprimirFicha).Should().BeTrue();
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Recepcao, catalogo).Should().Contain(PermissoesDaRecepcao.ImprimirFicha);
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Gerente, catalogo).Should().Contain(PermissoesDaRecepcao.ImprimirFicha);
        PerfisDoSistema.PermissoesDePartida(PerfilDePartida.Profissional, catalogo).Should().NotContain(PermissoesDaRecepcao.ImprimirFicha);
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_recusa_e_com_ela_monta_a_ficha_e_grava_quem_imprimiu_na_trilha()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var pacientes = a.Servico<IServicoDePacientes>();
        var id = (await pacientes.CadastrarAsync(Dados(endereco: "Rua Fictícia, 10"))).Valor;

        var recusada = await pacientes.ImprimirFichaAsync(id);
        recusada.Sucesso.Should().BeFalse("sem Recepcao.ImprimirFicha");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "paciente.ficha-impressa")).Should().Be(0);

        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ImprimirFicha]);
        var r = await pacientes.ImprimirFichaAsync(id);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        Valor(r.Valor!, "endereco").Should().Be("Rua Fictícia, 10");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().SingleAsync(x => x.Acao == "paciente.ficha-impressa");
        (trilha.UsuarioNome, trilha.EntidadeId).Should().Be(("Joana Recepção", id));

        (await pacientes.ImprimirFichaAsync(Guid.NewGuid())).Sucesso.Should().BeFalse("paciente que não existe");
    }
}
