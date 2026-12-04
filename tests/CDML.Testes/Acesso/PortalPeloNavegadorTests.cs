using System.Net;
using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Portal;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Portal;
using CDML.Infraestrutura.Persistencia;
using CDML.Testes.Acesso.Apoio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Acesso;

/// <summary>
/// O portal do paciente pelas páginas de verdade (HTTP, cookie próprio, antiforgery), sobre PostgreSQL: entra, é obrigado a
/// criar a senha, navega pelas quatro abas, não abre o sistema da equipe e sai. Dados fictícios.
/// </summary>
public class PortalPeloNavegadorTests
{
    private const string Usuario = "ana.portal@exemplo.invalid";
    private const string Provisoria = "Prov!soria2345Ab";
    private const string Nova = "minha frase de sol de verao";

    private static async Task SemearAsync(HospedeiroDeTeste hospedeiro)
    {
        using var escopo = hospedeiro.Servicos.CreateScope();
        var banco = escopo.ServiceProvider.GetRequiredService<BancoCdml>();
        var hash = escopo.ServiceProvider.GetRequiredService<IHashDeSenha>();
        var agora = hospedeiro.Relogio.Agora;
        var paciente = Contraparte.Criar(TipoDeContraparte.Paciente, "Ana Fictícia Portal", null, agora);
        banco.Add(paciente);
        banco.Add(AcessoDoPaciente.Criar(paciente.Id, Usuario, hash.Calcular(Provisoria), "Joana Recepção", agora));
        await banco.SaveChangesAsync();
    }

    [FatoComPostgres]
    public async Task Paciente_entra_cria_a_senha_navega_nao_abre_a_equipe_e_sai()
    {
        await using var hospedeiro = await HospedeiroDeTeste.CriarAsync();
        await SemearAsync(hospedeiro);
        using var navegador = hospedeiro.NovoNavegador();

        (await navegador.AbrirAsync("/portal")).Destino.Should().StartWith("/portal/entrar", "sem sessão, o portal manda para a entrada");
        (await navegador.AbrirAsync("/portal/entrar")).Html.Should().Contain("Portal do paciente");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", "errada!Senha123")))
            .Html.Should().Contain(ServicoDoPortalDoPaciente.FraseDaEntradaRecusada);

        await navegador.AbrirAsync("/portal/entrar");
        (await navegador.EnviarAsync("/portal/entrar", ("Dados.Usuario", Usuario), ("Dados.Senha", Provisoria))).Destino.Should().Be("/portal/nova-senha");
        (await navegador.AbrirAsync("/portal/documentos")).Destino.Should().Be("/portal/nova-senha", "com a troca pendente, só a nova senha abre");

        (await navegador.AbrirAsync("/portal/nova-senha")).Html.Should().Contain("Crie a sua senha");
        (await navegador.EnviarAsync("/portal/nova-senha", ("Dados.Atual", Provisoria), ("Dados.Nova", Nova), ("Dados.Confirmacao", "outra coisa")))
            .Html.Should().Contain("A confirmação não é igual");
        await navegador.AbrirAsync("/portal/nova-senha");
        (await navegador.EnviarAsync("/portal/nova-senha", ("Dados.Atual", Provisoria), ("Dados.Nova", Nova), ("Dados.Confirmacao", Nova))).Destino.Should().Be("/portal?senha=1");

        var inicio = await navegador.AbrirAsync("/portal?senha=1");
        inicio.Situacao.Should().Be(HttpStatusCode.OK);
        inicio.Html.Should().Contain("Olá, Ana").And.Contain("Senha salva").And.Contain("Você não tem consulta marcada")
            .And.MatchRegex(@"css/portal(\.[^""./]+)?\.css"); // .NET 10: com os arquivos estáticos no hospedeiro de teste, o nome leva a versão
        (await navegador.AbrirAsync("/portal/consultas")).Html.Should().Contain("Minhas consultas").And.Contain("Você ainda não tem consultas");
        (await navegador.AbrirAsync("/portal/documentos")).Html.Should().Contain("Ainda não há documentos");
        (await navegador.AbrirAsync("/portal/pagar")).Html.Should().Contain("Nada em aberto");
        (await navegador.AbrirAsync($"/portal/documentos/receita/{Guid.NewGuid()}")).Html.Should().Contain("Documento não encontrado");

        (await navegador.AbrirAsync("/recepcao/pacientes")).Destino.Should().StartWith("/entrar", "a sessão do paciente não abre o sistema da equipe");

        (await navegador.AbrirAsync("/portal/sair")).Destino.Should().Be("/portal/entrar?saiu=1");
        (await navegador.AbrirAsync("/portal")).Destino.Should().StartWith("/portal/entrar");
    }
}
