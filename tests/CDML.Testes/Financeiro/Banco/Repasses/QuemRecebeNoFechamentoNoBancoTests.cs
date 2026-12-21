using CDML.Aplicacao.Cadastros;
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
/// Quem fecha o repasse não escolhe quem recebe: o profissional sem cadastro para pagamento ganha um no próprio fechamento (dia,
/// lote do dia e mês), no mesmo salvamento da conta a pagar. Dados inventados; hoje é 12/11/2026.
/// </summary>
public class QuemRecebeNoFechamentoNoBancoTests
{
    private static readonly DateOnly Hoje = CenarioDoRepasseDoDia.Hoje;

    private static async Task<ProfissionalDaClinica> MedicaAsync(CenarioDoRepasseDoDia c) =>
        await c.A.Banco().Set<ProfissionalDaClinica>().AsNoTracking().SingleAsync(p => p.Id == c.Medica);

    private static async Task<Contraparte> CadastroCriadoAsync(CenarioDoRepasseDoDia c)
    {
        var cadastro = await c.A.Banco().Set<Contraparte>().SingleAsync(x => x.Tipo == TipoDeContraparte.Profissional);
        (cadastro.Nome, cadastro.Documento, cadastro.Ativa).Should().Be((CenarioDoRepasseDoDia.MedicaNaGuia.Nome, (string?)null, true));
        var medica = await MedicaAsync(c);
        (medica.ContraparteId, medica.Especialidade).Should().Be((cadastro.Id, "Clínica geral"), "ligar o cadastro não mexe no resto do profissional");
        var criada = await c.A.Banco().Set<RegistroDeAuditoria>().SingleAsync(t => t.Acao == "contraparte.criada" && t.EntidadeId == cadastro.Id);
        (criada.Resumo, criada.UsuarioNome).Should().Be(($"Cadastro para pagamento de {cadastro.Nome} criado pelo fechamento por Renata Gestora", "Renata Gestora"));
        (await c.A.Banco().Set<RegistroDeAuditoria>().CountAsync(t => t.Acao == "profissional.ligado")).Should().Be(1);
        return cadastro;
    }

    [FatoComBanco]
    public async Task Fechar_o_dia_de_quem_nao_tem_cadastro_cria_liga_e_nao_duplica_ao_fechar_de_novo()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        await c.AtendidoEPagoAsync(Hoje, 9);
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Impedimento.Should().BeNull();
        (await c.A.Banco().Set<Contraparte>().CountAsync(x => x.Tipo == TipoDeContraparte.Profissional)).Should().Be(0, "ver não grava nada");

        var primeiro = await c.FecharDiaAsync(Hoje);

        var cadastro = await CadastroCriadoAsync(c);
        primeiro.ContraparteId.Should().Be(cadastro.Id);
        (await c.A.Banco().Set<Titulo>().SingleAsync(t => t.Id == primeiro.TituloId)).ContraparteId.Should().Be(cadastro.Id);

        c.A.Relogio.Hora = new TimeOnly(15, 0);
        await c.AtendidoEPagoAsync(Hoje, 14);
        (await c.FecharDiaAsync(Hoje)).ContraparteId.Should().Be(cadastro.Id);
        (await CadastroCriadoAsync(c)).Id.Should().Be(cadastro.Id);
    }

    [FatoComBanco]
    public async Task Lote_do_dia_fecha_quem_nao_tinha_cadastro_e_deixa_ligado()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        await c.AtendidoEPagoAsync(Hoje, 9);

        var previa = await c.Repasses.PreverLoteDoDiaAsync(Hoje);
        previa.Prontos.Select(p => (p.ProfissionalId, p.Valor)).Should().Equal((c.Medica, 140m));

        var r = await c.Repasses.FecharDiaEmLoteAsync(new PedidoDeFechamentoDoDiaEmLote(Hoje, Hoje, [c.Medica], Guid.NewGuid(),
            new Dictionary<Guid, decimal> { [c.Medica] = 140m }));

        r.Valor!.Itens.Should().ContainSingle().Which.Desfecho.Should().Be(DesfechoNoLote.Fechado);
        var cadastro = await CadastroCriadoAsync(c);
        (await c.A.Banco().Set<Titulo>().SingleAsync(t => t.Origem == OrigemDoTitulo.Repasse)).ContraparteId.Should().Be(cadastro.Id);
    }

    [FatoComBanco]
    public async Task Fechar_o_mes_de_quem_nao_tem_cadastro_cria_e_liga()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync(semCadastroDePagamento: true);
        await c.AtendidoEPagoAsync(Hoje, 9);
        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);

        var r = await c.Repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Medica, 2026, 11, new DateOnly(2026, 12, 10)));

        r.Sucesso.Should().BeTrue(r.Mensagem);
        var cadastro = await CadastroCriadoAsync(c);
        (await c.A.Banco().Set<Titulo>().SingleAsync(t => t.Origem == OrigemDoTitulo.Repasse)).ContraparteId.Should().Be(cadastro.Id);
    }

    [FatoComBanco]
    public async Task Cadastro_ligado_e_desativado_aparece_antes_de_confirmar_no_dia_no_mes_e_nos_lotes()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9);
        (await c.A.Servico<IServicoDeContrapartes>().DefinirAtivaAsync(c.QuemRecebe, false)).Sucesso.Should().BeTrue();
        var frase = $"O cadastro de {CenarioDoRepasseDoDia.MedicaNaGuia.Nome} para pagamento está desativado: reative em Configuração › Financeiro: cadastros › aba Clientes e fornecedores.";

        (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais.Single(p => p.ProfissionalId == c.Medica).Motivo.Should().Be("cadastro para pagamento desativado");
        (await c.Repasses.CalcularPreviaDoDiaAsync(c.Medica, Hoje))!.Impedimento.Should().Be(frase);
        (await c.Repasses.FecharDiaAsync(new PedidoDeFechamentoDoDia(c.Medica, Hoje, Hoje))).Mensagem.Should().Be(frase);
        (await c.Repasses.PreverLoteDoDiaAsync(Hoje)).DeFora.Single(f => f.ProfissionalId == c.Medica).Frase.Should().Be(frase);

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);
        (await c.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(p => p.ProfissionalId == c.Medica).CadastroDesativado.Should().BeTrue();
        (await c.Repasses.CalcularPreviaAsync(c.Medica, 2026, 11))!.Impedimento.Should().Be(frase);
        (await c.ContasDeRepasseAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Dia_sem_valor_diz_o_motivo_na_linha_e_o_mes_separa_o_que_e_de_convenio()
    {
        await using var c = await CenarioDoRepasseDoDia.CriarAsync();
        await c.AtendidoEPagoAsync(Hoje, 9, c.SemRegra);
        await c.AtendidoAsync(Hoje, 10);

        var doDia = (await c.Repasses.ResumirDiaAsync(Hoje)).Profissionais;
        doDia.Single(p => p.ProfissionalId == c.SemRegra).Should().BeEquivalentTo(
            new { Motivo = "1 sem regra de repasse", MotivoPrincipal = (MotivoDoParticularDeFora?)MotivoDoParticularDeFora.SemRegra });
        doDia.Single(p => p.ProfissionalId == c.Medica).Should().BeEquivalentTo(
            new { Motivo = $"1 sem pagamento no balcão ({Dinheiro.Formatar(350m)})", MotivoPrincipal = (MotivoDoParticularDeFora?)MotivoDoParticularDeFora.AguardandoPagamento });

        c.A.Relogio.Hoje = new DateOnly(2026, 12, 1);
        var doMes = (await c.Repasses.ResumirAsync(2026, 11)).Profissionais.Single(p => p.ProfissionalId == c.SemRegra);
        (doMes.GuiasSemRegra, doMes.SemRegraDoConvenio).Should().Be((1, 0), "o que falta aqui é regra do particular");
    }
}
