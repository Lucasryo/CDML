using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Faturamento;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v106 (decisão do dono, 02/12/2026): o profissional INATIVO some das listas e filtros do dia a dia (seletor do consultório,
/// filtro dos relatórios, agenda e Agendar), mas o histórico continua: o atendimento dele na fila e na agenda, e a linha dele no
/// relatório do período. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private const string Inativo = "Dr. Bruno Exemplo";

    [FatoComBanco]
    public async Task Profissional_inativo_sai_dos_filtros_e_fica_no_historico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ChegouComOutroAsync(c, 15); // o Dr. Bruno atendeu hoje, antes de sair da clínica

        await DesativarAsync(a, c.OutroProfissional);

        Master(c);
        // Não é oferecido para escolher: seletor do consultório, filtro dos relatórios, agenda e Agendar.
        (await Visao(a).LerAsync()).Profissionais.Select(p => p.Nome).Should().Contain("Dra. Ana Exemplo").And.NotContain(Inativo);
        (await a.Servico<ICentralDeRelatorios>().OpcoesAsync()).Profissionais.Select(p => p.Nome).Should().Contain("Dra. Ana Exemplo").And.NotContain(Inativo);
        (await a.Servico<IConsultasDaRecepcao>().ProfissionaisAsync()).Select(p => p.Nome).Should().NotContain(Inativo);

        // O histórico continua: a fila de hoje mostra o atendimento dele; o relatório do período traz o nome na linha.
        (await Leituras(a).FilaAsync()).Linhas.Select(l => l.Profissional).Should().Contain(Inativo);
        var relatorio = await a.Servico<ICentralDeRelatorios>().GerarAsync(new PedidoDeRelatorio(TipoDeRelatorio.Atendimentos, Hoje.AddDays(-1), Hoje));
        FormatoDoRelatorio.Csv(relatorio).Should().Contain(Inativo);
    }

    [FatoComBanco]
    public async Task O_inativo_ja_escolhido_no_seletor_continua_na_lista_para_a_tela_nao_mostrar_valor_fora_dela()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Master(c);
        await Visao(a).EscolherAsync(c.OutroProfissional);

        await DesativarAsync(a, c.OutroProfissional);

        var visao = await Visao(a).LerAsync();
        visao.ProfissionalId.Should().Be(c.OutroProfissional);
        visao.Profissionais.Select(p => p.Nome).Should().Contain(Inativo);
        await Visao(a).EscolherAsync(null);
    }

    private static async Task DesativarAsync(AmbienteComBanco a, Guid profissionalId)
    {
        var banco = a.Banco();
        (await banco.Set<ProfissionalDaClinica>().SingleAsync(p => p.Id == profissionalId)).Desativar();
        await banco.SaveChangesAsync();
    }
}
