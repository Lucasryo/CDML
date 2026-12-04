using CDML.Aplicacao.Cadastros.Profissionais;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Faturamento;
using FluentAssertions;
using Xunit;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111 (dono, 04/12/2026): a regra que diz se dois cadastros de profissional são a mesma pessoa. Casos de tabela, com os limites.
/// Dados fictícios.
/// </summary>
public class ProfissionaisParecidosTests
{
    [Theory]
    [InlineData("Ana Maria de Souza Exemplo", "ana souza exemplo", true)]            // sem nomes do meio, sem caixa
    [InlineData("Dra. Ana Maria de Souza Exemplo", "Ana Maria Souza Exemplo", true)] // título e "de" não contam
    [InlineData("José Antônio Exemplo", "Jose Antonio Exemplo", true)]               // sem acento
    [InlineData("Ana Souza Exemplo", "Ana Souza Exemplo Filha", true)]               // o mais curto dentro do mais longo
    [InlineData("Ana Souza Exemplo", "Ana Lima Exemplo", false)]                     // o nome do meio diferente não cabe no outro
    [InlineData("Ana Souza Exemplo", "Bia Souza Exemplo", false)]                    // o primeiro nome manda
    [InlineData("Ana", "Ana Souza Exemplo", false)]                                  // um nome só não basta
    [InlineData("Dra. Ana", "Dr. Ana", false)]
    [InlineData("", "Ana Souza Exemplo", false)]
    public void Nomes_parecidos(string a, string b, bool parecem)
    {
        ProfissionaisParecidos.NomesParecidos(a, b).Should().Be(parecem);
        ProfissionaisParecidos.NomesParecidos(b, a).Should().Be(parecem, "a ordem não muda a resposta");
    }

    [Theory]
    [InlineData("123456", "123456", true)]
    [InlineData("52.12345-6", "52123456", true)]     // só os números
    [InlineData("52 123456", "123456", true)]        // o prefixo de dois números da UF
    [InlineData("00123456", "123456", true)]         // zeros à esquerda
    [InlineData("52 123", "123", false)]             // curto demais para tirar prefixo (menos de 4 números)
    [InlineData("9123456", "123456", false)]         // um número a mais não é prefixo de UF
    [InlineData("521123456", "123456", false)]       // três a mais também não
    [InlineData("123456", "123457", false)]
    [InlineData("A INF 123456", "123456", false)]    // o importado sem número nunca é igual
    [InlineData("", "", false)]
    public void Mesmo_numero_no_conselho(string a, string b, bool mesmo)
    {
        ProfissionaisParecidos.MesmoNumero(a, b).Should().Be(mesmo);
        ProfissionaisParecidos.MesmoNumero(b, a).Should().Be(mesmo);
    }

    [Theory]
    [InlineData("Outro Nome Exemplo", "CRM", "52 900111", "RJ", SemelhancaDeProfissional.MesmoRegistro)] // conselho, número e UF
    [InlineData("Outro Nome Exemplo", "CRM", "900111", "SP", SemelhancaDeProfissional.Parecido)]         // a UF digitada diferente
    [InlineData("Outro Nome Exemplo", "CRP", "900111", "RJ", SemelhancaDeProfissional.Nenhuma)]          // outro conselho, outro profissional
    [InlineData("Carla Exemplo", null, null, null, SemelhancaDeProfissional.Parecido)]                   // só o nome, sem os do meio
    [InlineData("Carla Outra Pessoa", "CRM", "900112", "RJ", SemelhancaDeProfissional.Nenhuma)]
    public void Comparar_com_um_cadastro(string nome, string? conselho, string? numero, string? uf, SemelhancaDeProfissional esperado)
    {
        var cadastro = ProfissionalDaClinica.Criar("Dra. Carla Dias Exemplo", "CRM", "900111", "RJ", "225125", null, null, DateTimeOffset.UnixEpoch);
        ProfissionaisParecidos.Comparar(nome, conselho, numero, uf, cadastro).Should().Be(esperado);
    }

    [Fact]
    public void O_cadastro_juntado_fica_desativado_e_aponta_para_o_que_ficou()
    {
        var fica = ProfissionalDaClinica.Criar("Dra. Carla Dias Exemplo", "CRM", "900111", "RJ", "225125", null, null, DateTimeOffset.UnixEpoch);
        var sai = ProfissionalDaClinica.Criar("Carla Exemplo", "CRM", "52 900111", "RJ", "225125", null, null, DateTimeOffset.UnixEpoch);
        sai.MarcarJuntado(fica.Id);
        sai.Ativo.Should().BeFalse();
        sai.JuntadoEmId.Should().Be(fica.Id);
        FluentActions.Invoking(() => fica.MarcarJuntado(fica.Id)).Should().Throw<RegraVioladaException>();
    }

    [Fact]
    public void E_outra_pessoa_fica_guardado_e_nao_repete()
    {
        var a = ProfissionalDaClinica.Criar("Ana Souza Exemplo", "CRM", "900121", "RJ", "225125", null, null, DateTimeOffset.UnixEpoch);
        var outro = Guid.NewGuid();
        a.EDiferenteDe(outro).Should().BeFalse();
        a.MarcarDiferenteDe(outro);
        a.MarcarDiferenteDe(outro);
        a.EDiferenteDe(outro).Should().BeTrue();
        a.DiferentesDe.Should().Be(outro.ToString("N"));
        a.MarcarDiferenteDe(a.Id);
        a.EDiferenteDe(a.Id).Should().BeFalse("o próprio cadastro não entra");
    }

    [Fact]
    public void O_incompleto_que_fica_ganha_o_registro_e_a_assinatura_do_que_sai()
    {
        var fica = ProfissionalDaClinica.ImportarIncompleto("Carla Dias Exemplo", null, null, null, null, "77", DateTimeOffset.UnixEpoch);
        var sai = ProfissionalDaClinica.Criar("Carla Exemplo", "CRM", "900111", "RJ", "225125", null, null, DateTimeOffset.UnixEpoch);
        sai.TrocarAssinatura("assinaturas/ficticia.png", "image/png", DateTimeOffset.UnixEpoch);
        fica.CompletarCom(sai);
        fica.Incompleto.Should().BeFalse();
        ServicoDeProfissionaisDuplicados.Registro(fica).Should().Be("CRM 900111/RJ");
        fica.AssinaturaArquivo.Should().Be("assinaturas/ficticia.png");
        sai.AssinaturaArquivo.Should().BeNull("a imagem tem um dono só");
    }

    /// <summary>
    /// A rede para a tabela nova: toda entidade do domínio com um "…ProfissionalId" precisa estar numa das três listas do serviço
    /// de juntar (passa, passa se o que fica não tem, ou não passa com o porquê). Tabela esquecida deixaria histórico para trás.
    /// </summary>
    [Fact]
    public void Toda_entidade_com_ProfissionalId_esta_no_juntar()
    {
        var comProfissional = typeof(ProfissionalDaClinica).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.GetConstructors().All(c => c.GetParameters().Length == 0 || !c.IsPublic || t.GetProperty("Id") is not null))
            .Where(t => t.GetProperties().Any(p => p.Name.Contains("ProfissionalId", StringComparison.Ordinal) && (p.PropertyType == typeof(Guid) || p.PropertyType == typeof(Guid?))
                && p.SetMethod is { IsPublic: false }))
            .ToList();
        var cobertos = ServicoDeProfissionaisDuplicados.Passagens.Select(p => p.Tipo.Name)
            .Concat(ServicoDeProfissionaisDuplicados.PassamSeOQueFicaNaoTem.Select(p => p.Tipo.Name))
            .Concat(ServicoDeProfissionaisDuplicados.NaoPassam.Keys).ToHashSet();
        comProfissional.Should().HaveCountGreaterThan(25);
        comProfissional.Select(t => t.Name).Where(n => !cobertos.Contains(n)).Should().BeEmpty("entidade com ProfissionalId fora do juntar deixa dado no cadastro que sai");
        ServicoDeProfissionaisDuplicados.Passagens.Select(p => p.Tipo).Should().OnlyHaveUniqueItems();
    }
}
