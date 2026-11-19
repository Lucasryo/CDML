using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dmed;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// A DMED num PostgreSQL de verdade (dados fictícios): todo dinheiro de paciente no ano conta uma vez (duas parcelas pagas somam;
/// o recebimento estornado não conta), e o paciente sem CPF vira pendência, fora do arquivo.
/// </summary>
public class DmedNoBancoTests
{
    [FatoComBanco]
    public async Task Soma_o_que_o_paciente_pagou_no_ano_sem_o_estornado_e_quem_nao_tem_cpf_fica_de_fora_com_pendencia()
    {
        await using var a = await AmbienteComBanco.CriarAsync(new DateOnly(2026, 2, 10));
        await a.PlanoInicialAsync();
        var banco = await a.ContaAsync("Banco · conta movimento", data: new DateOnly(2025, 1, 1));
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente]);
        var comCpf = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Dmed", null, new DateOnly(1975, 8, 20),
            RecepcaoNoBancoTests.Cpf("518237466"), SexoDoPaciente.Masculino, "(11) 90000-0006", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        var semCpf = await a.ContraparteAsync("Paciente Exemplo Sem Documento");
        var categoria = await a.CategoriaAsync("1.01");

        async Task<Guid> PagarAsync(Guid paciente, decimal valor, DateOnly dia)
        {
            var (_, parcela) = await a.TituloAsync(new NovoTitulo(NaturezaDoTitulo.Receber, paciente, "Consulta particular", null, categoria, dia, [new ParcelaInformada(valor, dia)]));
            var baixa = await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, banco, dia, valor));
            baixa.Sucesso.Should().BeTrue(baixa.Mensagem);
            return baixa.Valor;
        }

        await PagarAsync(comCpf, 350m, new DateOnly(2025, 3, 10));
        await PagarAsync(comCpf, 200m, new DateOnly(2025, 9, 2));
        var estornado = await PagarAsync(comCpf, 999m, new DateOnly(2025, 10, 5));
        (await a.Servico<IServicoDeMovimentos>().EstornarAsync(estornado, "Pagamento devolvido ao paciente")).Sucesso.Should().BeTrue();
        await PagarAsync(semCpf, 120m, new DateOnly(2025, 11, 1));
        await PagarAsync(comCpf, 80m, new DateOnly(2026, 1, 15));   // outro ano: não entra na de 2025

        var conferencia = await a.Servico<IServicoDaDmed>().ConferirAsync(2025);
        (conferencia.Total, conferencia.Pacientes, conferencia.TotalNoArquivo).Should().Be((670m, 2, 550m));
        conferencia.Pendencias.Should().ContainSingle().Which.Should().Match<PendenciaDaDmed>(p => p.Paciente == "Paciente Exemplo Sem Documento" && p.Valor == 120m);
        conferencia.Pronta.Should().BeFalse();

        var declarante = new DeclaranteDaDmed("11222333000181", "Clínica Exemplo Ltda", "52998224725", null, "52998224725", "Responsável Exemplo", "11", "900000000", null);
        var arquivo = await a.Servico<IServicoDaDmed>().GerarAsync(2025, declarante);
        arquivo.Sucesso.Should().BeTrue(arquivo.Mensagem);
        arquivo.Valor!.Total.Should().Be(550m);
        arquivo.Valor.Conteudo.Should().Contain("|55000|", "valor em centavos, sem separador").And.NotContain("99900");

        a.Usuario.Entrar("Só Vê", [PermissoesDoFinanceiro.Ver]);
        (await a.Servico<IServicoDaDmed>().GerarAsync(2025, declarante)).Sucesso.Should().BeFalse("gerar o arquivo pede Financeiro.Exportar");
    }
}
