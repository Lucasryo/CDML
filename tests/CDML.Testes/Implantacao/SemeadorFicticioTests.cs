using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CDML.Testes.Implantacao;

/// <summary>
/// O semeador de dados fictícios (pedido do dono, 19/11/2026): enche uma base vazia pelos serviços de verdade, nunca muda a
/// configuração da clínica, recusa sem a palavra de confirmação e não roda duas vezes sem --forcar. Dados fictícios.
/// </summary>
public class SemeadorFicticioTests
{
    [Fact]
    public async Task Sem_a_palavra_de_confirmacao_recusa_e_nao_toca_no_banco()
    {
        var erro = new StringWriter();
        var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Clinica"] = "Host=localhost;Database=nao_usado" }).Build();
        (await ComandosDoSemeador.SemearAsync(configuracao, [], TextWriter.Null, erro)).Should().Be(2);
        (await ComandosDoSemeador.SemearAsync(configuracao, ["--confirmar", "sim"], TextWriter.Null, erro)).Should().Be(2);
        erro.ToString().Should().Contain("--confirmar FICTICIO");
        (await ComandosDoSemeador.CriarUsuariosAsync(configuracao, Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(new Microsoft.Extensions.DependencyInjection.ServiceCollection()), ["--saida", "x"], TextWriter.Null, erro))
            .Should().Be(2);
    }

    [Fact]
    public void Cpf_do_semeador_tem_digitos_verificadores_validos()
    {
        var sorte = new Random(1);
        for (var i = 0; i < 50; i++)
        {
            var cpf = SemeadorFicticio.Cpf(sorte);
            DocumentoFiscal.CpfValido(cpf).Should().BeTrue(cpf);
        }
    }

    [FatoComBanco]
    public async Task Enche_a_base_vazia_pelos_servicos_sem_mudar_a_configuracao_e_nao_roda_duas_vezes()
    {
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        a.Usuario.EntrarComoGestor();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, "chave-ficticia@exemplo.invalid", "CLINICA REAL FICTICIA",
            "Cidade Fictícia", null, "Rua Real Fictícia, 1", NomeDaClinica: "Clínica Real (fictícia)", RazaoSocial: "Razão Social Real Fictícia Ltda."))).Sucesso.Should().BeTrue();
        var antes = await a.Banco().Set<ConfiguracaoDoFinanceiro>().AsNoTracking().SingleAsync();
        var pasta = Directory.CreateTempSubdirectory("cdml-semeador-").FullName;
        try
        {
            var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Clinica"] = a.Banco().Database.GetConnectionString(),
                ["Arquivos:Pasta"] = pasta,
                ["Financeiro:TarefasLigadas"] = "false",
                ["Cobranca:TarefaLigada"] = "false",
            }).Build();
            var saida = new StringWriter();
            var codigo = await ComandosDoSemeador.SemearAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], saida, saida);
            codigo.Should().Be(0, saida.ToString());

            var banco = a.Banco();
            banco.ChangeTracker.Clear();
            (await banco.Set<Contraparte>().CountAsync(c => c.Tipo == TipoDeContraparte.Paciente)).Should().BeGreaterThanOrEqualTo(45, saida.ToString());
            (await banco.Set<Agendamento>().CountAsync()).Should().BeGreaterThan(100, saida.ToString());
            (await banco.Set<Agendamento>().CountAsync(x => x.Situacao == SituacaoDoAgendamento.Atendido)).Should().BeGreaterThan(40, saida.ToString());
            (await banco.Set<Titulo>().CountAsync(t => t.Natureza == NaturezaDoTitulo.Pagar)).Should().BeGreaterThanOrEqualTo(25, saida.ToString());
            (await banco.Set<Titulo>().CountAsync(t => t.Natureza == NaturezaDoTitulo.Receber)).Should().BeGreaterThan(20, saida.ToString());
            (await banco.Set<RecebimentoNoBalcao>().CountAsync()).Should().BeGreaterThan(30, saida.ToString());
            (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "semeador.ficticio")).Should().Be(2);
            (await banco.Set<AgendaDoProfissional>().Where(g => g.SalaPadraoId == null).CountAsync())
                .Should().Be(0, "sem sala padrão o Chamar do consultório não sabe para onde chamar (B53)");
            (await banco.Set<Contraparte>().Where(c => c.Email != null).Select(c => c.Email!).ToListAsync())
                .Should().OnlyContain(e => e.EndsWith("@exemplo.invalid") || e == "chave-ficticia@exemplo.invalid", "e-mail só do domínio reservado de teste");

            var depois = await banco.Set<ConfiguracaoDoFinanceiro>().AsNoTracking().SingleAsync();
            (depois.NomeDaClinica, depois.RazaoSocial, depois.ChavePix, depois.NomeDoRecebedor, depois.EnderecoNoRecibo)
                .Should().Be((antes.NomeDaClinica, antes.RazaoSocial, antes.ChavePix, antes.NomeDoRecebedor, antes.EnderecoNoRecibo), "o semeador nunca muda a configuração da clínica");
            a.Email.Enviadas.Should().BeEmpty("nada sai para fora");

            var deNovo = new StringWriter();
            (await ComandosDoSemeador.SemearAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], deNovo, deNovo)).Should().Be(3);
            deNovo.ToString().Should().Contain("--forcar");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    [FatoComBanco]
    public async Task Com_a_conta_do_PIX_ja_escolhida_preenche_a_receita_do_particular_e_os_cartoes_sem_trocar_o_PIX()
    {
        // Produção, 19/11: a clínica já tinha a conta do PIX; o semeador pulava as contas do balcão inteiras, a categoria da receita
        // ficava nula e o balcão não recebia nada até a gerência escolher "1.01 Consultas particulares" à mão.
        await using var a = await AmbienteComBanco.CriarAsync(DateOnly.FromDateTime(DateTime.Today));
        a.Usuario.EntrarComoGestor();
        var pixDaClinica = await a.ContaAsync("Banco da clínica (fictício)", TipoDeContaFinanceira.Banco);
        await a.Usuario.ComAsync(CDML.Aplicacao.Recepcao.PermissoesDoParticular.ConfigurarTabelaDoParticular, async () =>
        {
            var r = await a.Servico<CDML.Aplicacao.Recepcao.IServicoDaTabelaDoParticular>().DefinirContasAsync(pixDaClinica, null, null);
            r.Sucesso.Should().BeTrue(r.Mensagem);
        });
        var pasta = Directory.CreateTempSubdirectory("cdml-semeador-").FullName;
        try
        {
            var configuracao = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Clinica"] = a.Banco().Database.GetConnectionString(),
                ["Arquivos:Pasta"] = pasta,
                ["Financeiro:TarefasLigadas"] = "false",
                ["Cobranca:TarefaLigada"] = "false",
            }).Build();
            var saida = new StringWriter();
            (await ComandosDoSemeador.SemearAsync(configuracao, ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], saida, saida)).Should().Be(0, saida.ToString());

            var banco = a.Banco();
            banco.ChangeTracker.Clear();
            var balcao = await banco.Set<ConfiguracaoDoBalcao>().AsNoTracking().SingleAsync();
            balcao.ContaDoPixId.Should().Be(pixDaClinica, "o que a clínica escolheu não muda");
            balcao.ContaDosCartoesId.Should().NotBeNull();
            var receita = await banco.Set<Categoria>().AsNoTracking().SingleAsync(c => c.Id == balcao.CategoriaDaReceitaId);
            receita.Codigo.Should().Be(SemeadorFicticio.CodigoDaReceitaDoParticular);
            (await banco.Set<RecebimentoNoBalcao>().CountAsync()).Should().BeGreaterThan(30, "com a categoria, o balcão recebe: " + saida);
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }
}
