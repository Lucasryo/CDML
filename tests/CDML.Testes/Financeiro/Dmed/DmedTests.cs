using System.Text;
using CDML.Dominio.Financeiro;
using FluentAssertions;
using Gerador = CDML.Dominio.Financeiro.Dmed;

namespace CDML.Testes.Financeiro.Dmed;

/// <summary>
/// O arquivo da Dmed no leiaute do Anexo Único do ADE Cofis nº 27/2025 (PGD Dmed 2026), com dados fictícios (CPFs e CNPJ de
/// exemplo, com dígito válido): ordem dos registros, delimitador, valores em centavos e o que vira pendência.
/// </summary>
public class DmedTests
{
    private static readonly DeclaranteDaDmed Clinica = new("11.222.333/0001-81", "Clínica Exemplo Ltda", "529.982.247-25", "1234567",
        "111.444.777-35", "Contador Exemplo", "21", "990001234", "contador@exemplo.invalid");

    private static PagamentoParticular Proprio(string nome, string? cpf, decimal valor) => new(Guid.NewGuid(), nome, cpf, new DateOnly(1980, 5, 2), null, null, valor);

    [Fact]
    public void Gera_os_registros_na_ordem_do_leiaute_com_pipe_no_fim_de_cada_campo()
    {
        var a = Gerador.Gerar(2025, Clinica,
        [
            Proprio("Ana Exemplo Souza", "529.982.247-25", 280m),
            Proprio("Bruno Exemplo Lima", "111.444.777-35", 1234.5m),
            new(Guid.NewGuid(), "Caio Exemplo Lima", null, new DateOnly(2018, 3, 9), "Bruno Exemplo Lima", "11144477735", 150m),
        ]);

        a.Conteudo.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().Equal(
            "Dmed|2026|2025|N|||",
            "RESPO|11144477735|Contador Exemplo|21|990001234|||contador@exemplo.invalid|",
            "DECPJ|11222333000181|Clínica Exemplo Ltda|1||1234567|52998224725|N|||",
            "PSS|",
            "RPPSS|11144477735|Bruno Exemplo Lima|123450|",
            "BRPPSS||20180309|Caio Exemplo Lima|15000|",
            "RPPSS|52998224725|Ana Exemplo Souza|28000|",
            "FIMDmed|");
        (a.Responsaveis, a.Beneficiarios, a.Total, a.Pendencias.Count).Should().Be((2, 1, 1664.5m, 0));
    }

    [Fact]
    public void Sem_cpf_de_quem_pagou_vira_pendencia_e_nao_entra_no_arquivo()
    {
        var a = Gerador.Gerar(2025, Clinica, [Proprio("Dora Exemplo", null, 90m), Proprio("Ana Exemplo Souza", "52998224725", 280m)]);
        a.Pendencias.Should().ContainSingle().Which.Should().Match<PendenciaDaDmed>(p => p.Paciente == "Dora Exemplo" && p.Motivo == "Falta o CPF do paciente." && p.Valor == 90m);
        a.Conteudo.Should().NotContain("Dora");
    }

    [Theory]
    [InlineData(0.01, "1")]
    [InlineData(280, "28000")]
    [InlineData(1234.5, "123450")]
    [InlineData(9999999.99, "999999999")]
    public void Valor_em_centavos_sem_separador_nem_zero_a_esquerda(double valor, string esperado) => Gerador.Valor((decimal)valor).Should().Be(esperado);

    [Fact]
    public void Ano_fora_do_pgd_2026_e_recusado_no_campo()
    {
        var ato = () => Gerador.Gerar(2026, Clinica, []);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "ano" && e.Message.Contains("2020 a 2025"));
    }

    [Fact]
    public void Arquivo_em_iso_8859_1_sem_bom()
    {
        var bytes = Gerador.Gerar(2025, Clinica, [Proprio("João Exemplo", "52998224725", 10m)]).Bytes;
        bytes.Take(4).Should().Equal(Encoding.ASCII.GetBytes("Dmed"));
        Encoding.Latin1.GetString(bytes).Should().Contain("João Exemplo");
    }

    [Theory]
    [InlineData("contador")]
    [InlineData("contador@exemplo")]
    [InlineData("conta dor@exemplo.invalid")]
    public void E_mail_de_quem_preenche_errado_e_recusado_no_campo(string email)
    {
        var acao = () => Gerador.Gerar(2025, Clinica with { Email = email }, [Proprio("Ana Exemplo Souza", "529.982.247-25", 280m)]);
        acao.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("email");
    }
}
