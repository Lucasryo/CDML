using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao;
using CDML.Dominio.Cadastros;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Implantacao;

/// <summary>A exportação completa em formato aberto: o que entra, o que fica de fora (acesso e prontuário) e o CSV.</summary>
public class ExportacaoCompletaTests
{
    [Fact]
    public void Entram_as_entidades_do_dominio_menos_acesso_e_prontuario()
    {
        var nomes = ServicoDaExportacaoCompleta.Entidades.Select(t => t.FullName!).ToList();
        nomes.Should().Contain(["CDML.Dominio.Cadastros.Contraparte", "CDML.Dominio.Financeiro.Titulo", "CDML.Dominio.Recepcao.Agendamento", "CDML.Dominio.Recepcao.Paciente"]);
        nomes.Should().NotContain(n => n.StartsWith("CDML.Dominio.Acesso", StringComparison.Ordinal), "usuário, senha e sessão nunca saem");
        nomes.Should().NotContain(n => n.StartsWith("CDML.Dominio.Consultorio", StringComparison.Ordinal), "o prontuário é dado de saúde (LGPD)");
    }

    [Theory]
    [InlineData("SenhaHash", true)]
    [InlineData("ChavePix", true)]
    [InlineData("TokenDeAcesso", true)]
    [InlineData("CarimboDeSeguranca", true)]   // G19: o carimbo do acesso do portal invalida a sessão; é segredo como o hash
    [InlineData("Nome", false)]
    [InlineData("Documento", false)]
    [InlineData("SenhaDaAutorizacao", false)]  // teste do gestor (24/11): código de autorização da operadora é dado da clínica
    [InlineData("ValidadeDaSenha", false)]
    [InlineData("Senha", true)]
    public void Coluna_com_nome_de_segredo_sai_vazia(string coluna, bool segredo) => ServicoDaExportacaoCompleta.Segredo(coluna).Should().Be(segredo);

    [Fact]
    public void A_senha_de_autorizacao_da_operadora_sai_e_a_senha_do_portal_nao()
    {
        ServicoDaExportacaoCompleta.Segredo(typeof(CDML.Dominio.Recepcao.AutorizacaoDoAgendamento), "Senha").Should().BeFalse();
        ServicoDaExportacaoCompleta.Segredo(typeof(CDML.Dominio.Portal.AcessoDoPaciente), "HashDaSenha").Should().BeTrue();
        ServicoDaExportacaoCompleta.Segredo(typeof(CDML.Dominio.Portal.AcessoDoPaciente), "CarimboDeSeguranca").Should().BeTrue();
    }

    private sealed class Linha
    {
        public Guid Id { get; init; } = Guid.Parse("00000000-0000-0000-0000-000000000001");
        public string Nome { get; init; } = "Ana; \"Exemplo\"";
        public decimal Valor { get; init; } = 1234.5m;
        public DateOnly Data { get; init; } = new(2026, 11, 18);
        public string ChavePix { get; init; } = "nao-sai";
        public List<int> Itens { get; init; } = [1];
    }

    [Fact]
    public void Csv_com_ponto_e_virgula_virgula_decimal_e_texto_escapado()
    {
        var csv = ServicoDaExportacaoCompleta.Csv(typeof(Linha), [new Linha()]).Split("\r\n");
        csv[0].Should().Be("Id;Nome;Valor;Data;ChavePix", "só colunas simples: a lista fica de fora");
        csv[1].Should().Be("00000000-0000-0000-0000-000000000001;\"Ana; \"\"Exemplo\"\"\";1234,50;18/11/2026;");
    }

    /// <summary>G18: o banco devolve UTC e a tela grava em -03:00; na planilha, tudo no horário da clínica, com o fuso.</summary>
    [Fact]
    public void Data_com_hora_sai_no_horario_de_Brasilia_com_o_fuso()
    {
        ServicoDaExportacaoCompleta.NaClinica(new DateTimeOffset(2026, 11, 19, 21, 21, 0, TimeSpan.Zero)).Should().Be("19/11/2026 18:21:00 -03:00");
        ServicoDaExportacaoCompleta.NaClinica(new DateTimeOffset(2026, 11, 19, 18, 21, 0, TimeSpan.FromHours(-3))).Should().Be("19/11/2026 18:21:00 -03:00");
        ServicoDaExportacaoCompleta.Csv(typeof(ComHora), [new ComHora()]).Split("\r\n")[1].Should().Be("19/11/2026 18:21:00 -03:00");
    }

    private sealed class ComHora
    {
        public DateTimeOffset Em { get; init; } = new(2026, 11, 19, 21, 21, 0, TimeSpan.Zero);
    }

    [FatoComBanco]
    public async Task No_banco_gera_um_csv_por_tabela_com_leia_me_e_sem_acesso()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        await a.ContraparteAsync("Paciente Exemplo da Exportação", TipoDeContraparte.Paciente);
        var r = await new ServicoDaExportacaoCompleta(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).GerarAsync();
        r.Sucesso.Should().BeTrue(r.Mensagem);

        using var zip = new ZipArchive(new MemoryStream(r.Valor!.Conteudo));
        var nomes = zip.Entries.Select(e => e.FullName).ToList();
        nomes.Should().Contain(["LEIA-ME.txt", "cadastros/contraparte.csv", "financeiro/titulo.csv", "recepcao/agendamento.csv"]);
        nomes.Should().NotContain(n => n.StartsWith("acesso/", StringComparison.Ordinal) || n.StartsWith("consultorio/", StringComparison.Ordinal));
        using var leitor = new StreamReader(zip.GetEntry("cadastros/contraparte.csv")!.Open(), Encoding.UTF8);
        (await leitor.ReadToEndAsync()).Should().Contain("Paciente Exemplo da Exportação");
        using var leiaMe = new StreamReader(zip.GetEntry("LEIA-ME.txt")!.Open(), Encoding.UTF8);
        (await leiaMe.ReadToEndAsync()).Should().Contain("cadastros/contraparte.csv: 1 linhas").And.Contain("prontuário");
    }
}
