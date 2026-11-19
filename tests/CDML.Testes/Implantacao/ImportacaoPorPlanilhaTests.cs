using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Implantacao;

/// <summary>A importação por planilha da implantação: a leitura do CSV, a prévia linha a linha e a gravação pelos serviços de sempre.</summary>
public class ImportacaoPorPlanilhaTests
{
    [Fact]
    public void Le_o_csv_do_excel_com_ponto_e_virgula_aspas_e_cabecalho_com_acento()
    {
        var (cabecalho, linhas) = Planilha.Ler("﻿Nome;Data de Nascimento;E-mail\r\n\"Silva; Ana\";01/02/1990;ana@exemplo.com\r\n\r\nBeto;;\r\n");
        cabecalho.Should().Equal("nome", "data de nascimento", "e-mail");
        linhas.Should().HaveCount(2, "linha em branco não conta");
        linhas[0].Numero.Should().Be(2);
        linhas[0].Campos[0].Should().Be("Silva; Ana", "o separador dentro de aspas é texto");
        linhas[1].Numero.Should().Be(4, "o número é o da linha na planilha, para a pessoa achar");
    }

    [Fact]
    public void Le_o_csv_com_virgula_quando_o_cabecalho_usa_virgula()
    {
        var (cabecalho, linhas) = Planilha.Ler("tipo,descricao,valor\nconsulta,Consulta,\"250,00\"\n");
        cabecalho.Should().Equal("tipo", "descricao", "valor");
        linhas[0].Campos[2].Should().Be("250,00");
    }

    [Theory]
    [InlineData("250,00", 250.0)]
    [InlineData("R$ 1.250,50", 1250.5)]
    [InlineData("abc", null)]
    public void Valor_em_reais_do_jeito_brasileiro(string texto, double? esperado) =>
        Planilha.Dinheiro(texto).Should().Be(esperado is { } e ? (decimal)e : null);

    [Theory]
    [InlineData("15/03/1980", 1980, 3, 15)]
    [InlineData("1980-03-15", 1980, 3, 15)]
    [InlineData("5/3/1980", 1980, 3, 5)]
    public void Data_em_dd_mm_aaaa_ou_iso(string texto, int ano, int mes, int dia) => Planilha.Data(texto).Should().Be(new DateOnly(ano, mes, dia));

    private static readonly DateOnly Hoje = new(2026, 11, 19);

    private static async Task<AmbienteComBanco> AmbienteAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        a.Usuario.Entrar("Renata Implantação", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Ver,
            PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        return a;
    }

    [FatoComBanco]
    public async Task Pacientes_previa_diz_o_que_entra_o_que_ja_existe_e_o_erro_e_a_importacao_grava_so_as_prontas()
    {
        await using var a = await AmbienteAsync();
        var cpfExistente = RecepcaoNoBancoTests.Cpf("518237460");
        (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Já Cadastrada", null, new DateOnly(1970, 1, 1), cpfExistente,
            SexoDoPaciente.Feminino, null, null, null, null, false, false, false, null, null, null, null, null, null))).Sucesso.Should().BeTrue();
        var cpfNovo = RecepcaoNoBancoTests.Cpf("418237461");
        var planilha = string.Join("\r\n",
            "Nome;Nascimento;CPF;Telefone;Sexo",
            $"Paciente Nova Exemplo;10/10/1990;{cpfNovo};(11) 90000-0002;F",
            "Paciente Sem Documento;;;;",
            $"Outra Pessoa;;{cpfExistente};;",                  // mesmo CPF de quem já está no cadastro
            "paciente já cadastrada;01/01/1970;;;",              // mesmo nome e nascimento (sem acento e caixa)
            "Paciente Nova Exemplo;10/10/1990;;;",                // repetida dentro da planilha
            "Paciente Data Errada;31/02/1990;;;",
            "Paciente Cpf Errado;;123.456.789-00;;",
            ";01/01/2000;;;",
            "Paciente Sexo Estranho;;;;X");
        var servico = a.Servico<IImportacaoPorPlanilha>();

        var previa = await servico.PreverPacientesAsync(planilha);
        previa.ColunasQueFaltam.Should().BeEmpty();
        previa.Linhas.Select(l => (l.Numero, l.Situacao)).Should().Equal(
            (2, SituacaoDaLinha.Pronta), (3, SituacaoDaLinha.Pronta), (4, SituacaoDaLinha.JaExiste), (5, SituacaoDaLinha.JaExiste), (6, SituacaoDaLinha.JaExiste),
            (7, SituacaoDaLinha.Erro), (8, SituacaoDaLinha.Erro), (9, SituacaoDaLinha.Erro), (10, SituacaoDaLinha.Erro));
        previa.Linhas.Single(l => l.Numero == 8).Motivo.Should().Contain("CPF");
        previa.Linhas.Single(l => l.Numero == 7).Motivo.Should().Contain("dd/mm/aaaa");
        (await a.Banco().Set<Paciente>().CountAsync()).Should().Be(1, "a prévia não grava nada");

        var feita = await servico.ImportarPacientesAsync(planilha);
        feita.Gravadas.Should().Be(2);
        feita.Recusadas.Should().HaveCount(4);
        var nomes = await a.Banco().Set<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente).Select(c => c.Nome).ToListAsync();
        nomes.Should().BeEquivalentTo("Paciente Já Cadastrada", "Paciente Nova Exemplo", "Paciente Sem Documento");

        // Importar de novo a mesma planilha não duplica ninguém.
        (await servico.PreverPacientesAsync(planilha)).Prontas.Should().Be(0);
    }

    [FatoComBanco]
    public async Task Planilha_sem_a_coluna_nome_diz_a_coluna_que_falta()
    {
        await using var a = await AmbienteAsync();
        var previa = await a.Servico<IImportacaoPorPlanilha>().PreverPacientesAsync("cpf;telefone\r\n123;456\r\n");
        previa.ColunasQueFaltam.Should().Equal("nome");
        previa.Linhas.Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_de_cadastrar_paciente_nao_le_nem_grava()
    {
        await using var a = await AmbienteAsync();
        a.Usuario.Entrar("Visitante", [PermissoesDaRecepcao.Ver]);
        var servico = a.Servico<IImportacaoPorPlanilha>();
        await servico.Invoking(s => s.PreverPacientesAsync("nome\r\nAna\r\n")).Should().ThrowAsync<UnauthorizedAccessException>();
        await servico.Invoking(s => s.ImportarPrecosAsync("tipo;descricao;valor\r\nconsulta;Consulta;100\r\n")).Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Tabela_do_particular_entra_pela_tabela_de_sempre_com_vigencia()
    {
        await using var a = await AmbienteAsync();
        var planilha = string.Join("\r\n",
            "Tipo;Descrição;Valor;Código;Desde",
            "Consulta;Consulta clínica;250,00;10101012;01/01/2027",
            "retorno;Retorno;R$ 0,00;;",
            "Exame;Eletrocardiograma;\"1.120,50\";40101010;",
            "cirurgia;Pequena cirurgia;900,00;;",
            "Consulta;Consulta clínica (outra);260,00;10101012;");
        var servico = a.Servico<IImportacaoPorPlanilha>();

        var previa = await servico.PreverPrecosAsync(planilha);
        previa.Linhas.Select(l => l.Situacao).Should().Equal(SituacaoDaLinha.Pronta, SituacaoDaLinha.Erro, SituacaoDaLinha.Pronta, SituacaoDaLinha.Erro, SituacaoDaLinha.JaExiste);
        previa.Linhas[1].Motivo.Should().Contain("150,00");
        previa.Linhas[3].Motivo.Should().Contain("consulta, retorno ou exame");

        var feita = await servico.ImportarPrecosAsync(planilha);
        feita.Gravadas.Should().Be(2);
        var precos = await a.Servico<IDadosDoFinanceiro>().ListarAsync(a.Servico<IDadosDoFinanceiro>().Ler<PrecoDoParticular>().OrderBy(p => p.Valor));
        precos.Select(p => (p.Tipo, p.Valor)).Should().Equal((TipoDeAgendamento.Consulta, 250m), (TipoDeAgendamento.Exame, 1120.50m));
        precos[0].VigenteDe.Should().Be(new DateOnly(2027, 1, 1));
        precos[1].VigenteDe.Should().Be(Hoje, "sem a coluna \"desde\", vale a partir de hoje");

        // A mesma planilha de novo: a prévia já diz que o preço em vigor começa no mesmo dia (não "Entra" para depois recusar).
        var deNovo = await servico.PreverPrecosAsync(planilha);
        deNovo.Prontas.Should().Be(0);
        deNovo.Linhas[0].Motivo.Should().Contain("01/01/2027").And.Contain("desde");

        // Com data depois: substitui, e a prévia diz qual preço fecha.
        var reajuste = await servico.PreverPrecosAsync("tipo;descricao;valor;codigo;desde\r\nexame;Eletrocardiograma;1.200,00;40101010;01/12/2026\r\nexame;Curto;10,00;123;\r\n");
        reajuste.Linhas[0].Situacao.Should().Be(SituacaoDaLinha.Pronta);
        reajuste.Linhas[0].Motivo.Should().Contain("Substitui").And.Contain("30/11/2026");
        reajuste.Linhas[1].Motivo.Should().Contain("6 a 10 números");
    }
}
