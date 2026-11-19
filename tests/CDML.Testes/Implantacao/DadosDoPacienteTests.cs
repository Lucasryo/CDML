using System.IO.Compression;
using System.Text;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Implantacao;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Implantacao;

/// <summary>"Dados deste paciente" (LGPD, art. 18): só as linhas do paciente, um nível de filhas, e nada de outra pessoa.</summary>
public class DadosDoPacienteTests
{
    private static readonly Guid Ana = Guid.Parse("00000000-0000-4000-8000-00000000a001");
    private static readonly Guid Bruno = Guid.Parse("00000000-0000-4000-8000-00000000b001");

    private sealed class Pessoa
    {
        public Guid Id { get; init; }
    }

    private sealed class Cobranca
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public Guid ContraparteId { get; init; }
    }

    private sealed class Pagamento
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public Guid CobrancaId { get; init; }
        public Guid? PacienteId { get; init; }
    }

    private sealed class Neta
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public Guid PagamentoId { get; init; }
    }

    [Fact]
    public void Entra_o_que_e_dele_e_as_filhas_e_nunca_a_linha_de_outra_pessoa()
    {
        var cobrancaDaAna = new Cobranca { ContraparteId = Ana };
        var cobrancaDoBruno = new Cobranca { ContraparteId = Bruno };
        var pagamentoDaAna = new Pagamento { CobrancaId = cobrancaDaAna.Id };
        var pagamentoMarcadoDoBruno = new Pagamento { CobrancaId = cobrancaDaAna.Id, PacienteId = Bruno };
        var pagamentoDoBruno = new Pagamento { CobrancaId = cobrancaDoBruno.Id };
        var neta = new Neta { PagamentoId = pagamentoDaAna.Id };
        var tabelas = new Dictionary<Type, IReadOnlyList<object>>
        {
            [typeof(Pessoa)] = [new Pessoa { Id = Ana }, new Pessoa { Id = Bruno }],
            [typeof(Cobranca)] = [cobrancaDaAna, cobrancaDoBruno],
            [typeof(Pagamento)] = [pagamentoDaAna, pagamentoMarcadoDoBruno, pagamentoDoBruno],
            [typeof(Neta)] = [neta],
        };

        var dela = ServicoDosDadosDoPaciente.Selecionar(Ana, tabelas);

        dela[typeof(Pessoa)].Should().ContainSingle().Which.Should().BeOfType<Pessoa>().Which.Id.Should().Be(Ana);
        dela[typeof(Cobranca)].Should().Equal(cobrancaDaAna);
        dela[typeof(Pagamento)].Should().Equal([pagamentoDaAna], "a filha da cobrança dela entra; a que diz ser de outro paciente, não");
        dela.Should().NotContainKey(typeof(Neta), "só um nível abaixo: a neta já não se sabe de quem é");
    }

    [Fact]
    public void Paciente_sem_nada_alem_do_cadastro_tem_so_a_linha_dele()
    {
        var tabelas = new Dictionary<Type, IReadOnlyList<object>>
        {
            [typeof(Pessoa)] = [new Pessoa { Id = Ana }],
            [typeof(Cobranca)] = [new Cobranca { ContraparteId = Bruno }],
        };

        var dela = ServicoDosDadosDoPaciente.Selecionar(Ana, tabelas);

        dela.Keys.Should().Equal(typeof(Pessoa));
    }

    [FatoComBanco]
    public async Task No_banco_o_zip_tem_o_cadastro_e_o_titulo_dele_e_nada_do_outro_paciente()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        var ana = await a.ContraparteAsync("Ana Exemplo dos Dados", TipoDeContraparte.Paciente);
        var bruno = await a.ContraparteAsync("Bruno Exemplo de Outro", TipoDeContraparte.Paciente);
        var categoria = await a.CategoriaAsync("1.01");
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, ana, "Consulta da Ana", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(150m, new DateOnly(2026, 11, 10))]));
        await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, bruno, "Consulta do Bruno", null, categoria, new DateOnly(2026, 11, 1), [new ParcelaInformada(90m, new DateOnly(2026, 11, 10))]));

        await a.Usuario.ComAsync(PermissoesDoTermoEDosDocumentos.TermoDeDados, async () =>
        {
            var r = await new ServicoDosDadosDoPaciente(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).GerarAsync(ana);
            r.Sucesso.Should().BeTrue(r.Mensagem);

            using var zip = new ZipArchive(new MemoryStream(r.Valor!.Conteudo));
            var nomes = zip.Entries.Select(e => e.FullName).ToList();
            nomes.Should().Contain(["LEIA-ME.txt", "cadastros/contraparte.csv", "financeiro/titulo.csv"]);
            nomes.Should().NotContain(n => n.StartsWith("acesso/", StringComparison.Ordinal) || n.StartsWith("consultorio/", StringComparison.Ordinal));
            var tudo = new StringBuilder();
            foreach (var e in zip.Entries)
            {
                using var leitor = new StreamReader(e.Open(), Encoding.UTF8);
                tudo.Append(await leitor.ReadToEndAsync());
            }

            tudo.ToString().Should().Contain("Ana Exemplo dos Dados").And.Contain("Consulta da Ana").And.Contain("prontuário")
                .And.NotContain("Bruno Exemplo de Outro").And.NotContain("Consulta do Bruno");
        });
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_do_termo_nao_gera()
    {
        await using var a = await AmbienteComBanco.CriarAsync();
        var ana = await a.ContraparteAsync("Ana Exemplo dos Dados", TipoDeContraparte.Paciente);
        a.Usuario.Entrar("Pessoa Fictícia sem Termo", []);

        var r = await new ServicoDosDadosDoPaciente(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).GerarAsync(ana);

        r.Sucesso.Should().BeFalse();
    }
}
