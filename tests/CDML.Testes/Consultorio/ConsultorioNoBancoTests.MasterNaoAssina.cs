using CDML.Dominio.Consultorio;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// Documentos profissionais (dono, 26/11/2026; Shared/CDML/documentos-pro/CONTRATO.md): o Master passa a PREPARAR documento em nome do
/// profissional, mas continua sem assinar o prontuário. Dentro do atendimento da Dra., o Master não prescreve, não escreve a evolução e
/// não finaliza; nada é gravado no nome dele (dados fictícios, PostgreSQL de verdade).
/// </summary>
public partial class ConsultorioNoBancoTests
{
    [FatoComBanco]
    public async Task Master_nao_assina_evolucao_nem_prescricao_dentro_do_atendimento_da_Dra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Escrita pela Dra."))).Sucesso.Should().BeTrue();

        Master(c);
        (await Atos(a).SalvarEvolucaoAsync(id, Evolucao("Tentativa do Master"))).Sucesso.Should().BeFalse("o Master não escreve a evolução");
        (await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 6/6 h se dor"], null, confirmouAlergia: true)).Sucesso
            .Should().BeFalse("o Master não prescreve dentro do atendimento (o prontuário é só do médico)");
        (await Atos(a).FinalizarAsync(id, Evolucao("Tentativa do Master"))).Sucesso.Should().BeFalse("o Master não finaliza o atendimento da Dra.");

        var banco = a.Banco();
        (await banco.Set<Prescricao>().CountAsync()).Should().Be(0, "nenhuma receita no nome do Master");
        var evolucao = await banco.Set<AtendimentoClinico>().Where(x => x.Id == id).Select(x => x.Evolucao).SingleAsync();
        evolucao.Should().Be("Escrita pela Dra.", "a evolução continua a da Dra.");
    }
}
