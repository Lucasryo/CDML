using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio.V8;

/// <summary>As regras do consultório v8 no domínio, sem banco (dados fictícios). Hoje é quinta, 12/11/2026.</summary>
public class RegrasDoConsultorioV8Tests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Dra = new(Guid.NewGuid(), "Dra. Exemplo V8");

    private static AtendimentoClinico Aberto()
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);
        a.RegistrarChegada(Hoje, Dra, Agora);
        return AtendimentoClinico.Abrir(a, Hoje, Dra, Agora);
    }

    private static PrecoDoParticular Preco(string? codigo, decimal valor, Guid? profissional = null, DateOnly? de = null) =>
        PrecoDoParticular.Criar(TipoDeAgendamento.Consulta, codigo, profissional, codigo is null ? "Consulta" : $"Procedimento {codigo}", valor, de ?? new DateOnly(2026, 1, 1), Dra, Agora);

    [Fact]
    public void Procedimento_congela_o_valor_e_multiplica_pela_quantidade()
    {
        var p = ProcedimentoNoAtendimento.Marcar(Aberto(), Preco("30101310", 45.55m), 3, Dra, Agora);
        (p.ValorUnitario, p.Valor, p.Ativo).Should().Be((45.55m, 136.65m, true));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void Quantidade_fora_de_1_a_20_e_recusada_no_campo(int quantidade)
    {
        var ato = () => ProcedimentoNoAtendimento.Marcar(Aberto(), Preco("30101310", 10m), quantidade, Dra, Agora);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "quantidade");
    }

    [Fact]
    public void Consulta_sem_codigo_nao_e_procedimento()
    {
        var ato = () => ProcedimentoNoAtendimento.Marcar(Aberto(), Preco(null, 280m), 1, Dra, Agora);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "procedimento" && e.Message.Contains("a consulta já entra sozinha"));
    }

    [Fact]
    public void Removido_fica_guardado_e_sai_da_soma()
    {
        var at = Aberto();
        var a = ProcedimentoNoAtendimento.Marcar(at, Preco("30101310", 45.5m), 2, Dra, Agora);
        var b = ProcedimentoNoAtendimento.Marcar(at, Preco("40101010", 62.9m), 1, Dra, Agora);
        b.Remover(at, Dra, Agora);
        (b.Ativo, b.RemovidoPorNome).Should().Be((false, "Dra. Exemplo V8"));
        RegrasDosProcedimentos.Soma([a, b]).Should().Be(91m);
        var outraVez = () => b.Remover(at, Dra, Agora);
        outraVez.Should().Throw<RegraVioladaException>();
    }

    [Theory]
    [InlineData(280.0, 91.0, 371.0)]
    [InlineData(null, 91.0, 91.0)]
    [InlineData(280.0, 0.0, 280.0)]
    [InlineData(null, 0.0, null)]
    public void Valor_no_balcao_e_a_consulta_mais_os_procedimentos(double? consulta, double procedimentos, double? esperado)
    {
        var at = Aberto();
        var lista = procedimentos == 0 ? [] : new[] { ProcedimentoNoAtendimento.Marcar(at, Preco("30101310", (decimal)procedimentos), 1, Dra, Agora) };
        RegrasDosProcedimentos.ValorNoBalcao((decimal?)consulta, lista).Should().Be((decimal?)esperado);
    }

    [Fact]
    public void Opcoes_da_tabela_sao_os_procedimentos_vigentes_do_profissional_o_mais_especifico_de_cada_codigo()
    {
        var eu = Guid.NewGuid();
        var geral = Preco("30101310", 45m);
        var meu = Preco("30101310", 50m, eu);
        var deOutro = Preco("40101010", 60m, Guid.NewGuid());
        var futuro = Preco("40301010", 30m, null, Hoje.AddDays(5));
        RegrasDosProcedimentos.Opcoes([Preco(null, 280m), geral, meu, deOutro, futuro], eu, Hoje).Should().Equal(meu);
    }

    [Theory]
    [InlineData(82.4, 160, 32.2)]
    [InlineData(61.0, 172, 20.6)]
    public void Imc_com_uma_casa(double peso, int altura, double esperado) =>
        RegrasDosSinais.Imc((decimal)peso, altura).Should().Be((decimal)esperado);

    [Fact]
    public void Imc_sem_altura_nao_se_inventa()
    {
        RegrasDosSinais.Imc(80m, null).Should().BeNull();
        RegrasDosSinais.AlturaParaImc(null, 168).Should().Be(168, "adulto não mede a altura toda vez: vale a última");
    }

    [Theory]
    [InlineData(9)]
    [InlineData(1001)]
    public void Glicemia_fora_da_faixa_e_recusada(int valor)
    {
        var ato = () => GlicemiaNoAtendimento.Registrar(Aberto(), valor, false, Dra, Agora);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "glicemia");
    }
}
