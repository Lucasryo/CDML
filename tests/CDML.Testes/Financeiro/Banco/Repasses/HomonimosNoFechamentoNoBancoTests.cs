using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco.RepasseDoDia;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.Banco;

/// <summary>
/// Dois profissionais com o mesmo nome são pessoas diferentes: o fechamento só reaproveita um cadastro de pagamento que nenhum
/// outro profissional usa; senão cria um novo. Dados inventados; hoje é 12/11/2026.
/// </summary>
public class HomonimosNoFechamentoNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;
    private static readonly string NomeIgual = CenarioDoRepasseDoDia.MedicaNaGuia.Nome;

    /// <summary>A segunda pessoa passa a ter o mesmo nome da primeira, com regra do particular, e as duas atendem e recebem hoje.</summary>
    private static async Task<CenarioDoRepasseDoDia> DoisComOMesmoNomeAsync()
    {
        var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        await c.A.Banco().Set<ProfissionalDaClinica>().Where(p => p.Id == c.SemRegra).ExecuteUpdateAsync(s => s.SetProperty(p => p.Nome, NomeIgual));
        (await c.Repasses.IncluirRegraAsync(new NovaRegraDeRepasse(c.SemRegra, null, null, TipoDeRepasse.Percentual, 30m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular))).Sucesso.Should().BeTrue();
        await c.AtendidoEPagoAsync(Hoje, 9);
        await c.AtendidoEPagoAsync(Hoje, 10, c.SemRegra);
        return c;
    }

    private static async Task<Guid?> CadastroDoAsync(CenarioDoRepasseDoDia c, Guid profissional) =>
        (await c.A.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == profissional)).ContraparteId;

    [FatoComBanco]
    public async Task Homonimo_ja_ligado_a_outro_profissional_nao_e_reaproveitado()
    {
        await using var c = await DoisComOMesmoNomeAsync();
        var daPrimeira = await c.A.ContraparteAsync(NomeIgual, TipoDeContraparte.Profissional);
        await c.A.Banco().Set<ProfissionalDaClinica>().Where(p => p.Id == c.Medica).ExecuteUpdateAsync(s => s.SetProperty(p => p.ContraparteId, (Guid?)daPrimeira));

        var daSegunda = await c.FecharDiaAsync(Hoje, c.SemRegra);

        daSegunda.ContraparteId.Should().NotBe(daPrimeira, "o cadastro é de outra pessoa");
        (await CadastroDoAsync(c, c.SemRegra)).Should().Be(daSegunda.ContraparteId);
        (await CadastroDoAsync(c, c.Medica)).Should().Be(daPrimeira, "quem já tinha cadastro segue com ele");
        (await c.FecharDiaAsync(Hoje, c.Medica)).ContraparteId.Should().Be(daPrimeira);
        (await c.A.Banco().Set<Contraparte>().CountAsync(x => x.Tipo == TipoDeContraparte.Profissional)).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Dois_homonimos_sem_cadastro_fecham_e_ficam_com_cadastros_diferentes()
    {
        await using var c = await DoisComOMesmoNomeAsync();

        var primeiro = await c.FecharDiaAsync(Hoje, c.Medica);
        var segundo = await c.FecharDiaAsync(Hoje, c.SemRegra);

        segundo.ContraparteId.Should().NotBe(primeiro.ContraparteId);
        (await CadastroDoAsync(c, c.Medica)).Should().Be(primeiro.ContraparteId);
        (await CadastroDoAsync(c, c.SemRegra)).Should().Be(segundo.ContraparteId);
        (await c.A.Banco().Set<Contraparte>().CountAsync(x => x.Tipo == TipoDeContraparte.Profissional)).Should().Be(2);
    }

    [FatoComBanco]
    public async Task Dois_ou_mais_homonimos_livres_nao_adivinham_e_o_sistema_cria_um_novo()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        var livre1 = await c.A.ContraparteAsync(NomeIgual, TipoDeContraparte.Profissional);
        var livre2 = await c.A.ContraparteAsync(NomeIgual.ToUpperInvariant(), TipoDeContraparte.Profissional);
        await c.AtendidoEPagoAsync(Hoje, 9);

        var fechamento = await c.FecharDiaAsync(Hoje);

        fechamento.ContraparteId.Should().NotBe(livre1).And.NotBe(livre2);
        (await CadastroDoAsync(c, c.Medica)).Should().Be(fechamento.ContraparteId);
        (await c.A.Banco().Set<Contraparte>().CountAsync(x => x.Tipo == TipoDeContraparte.Profissional)).Should().Be(3);
    }

    [FatoComBanco]
    public async Task Um_unico_homonimo_livre_continua_sendo_reaproveitado()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        var livre = await c.A.ContraparteAsync(NomeIgual, TipoDeContraparte.Profissional);
        await c.AtendidoEPagoAsync(Hoje, 9);

        (await c.FecharDiaAsync(Hoje)).ContraparteId.Should().Be(livre);
        (await c.A.Banco().Set<Contraparte>().CountAsync(x => x.Tipo == TipoDeContraparte.Profissional)).Should().Be(1);
    }
}
