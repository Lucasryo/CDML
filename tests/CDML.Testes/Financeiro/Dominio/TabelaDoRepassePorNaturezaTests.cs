using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;
using M = CDML.Aplicacao.Financeiro.Repasses.MontagemDaTabelaDoRepasse;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v122 (A11, A12): a tabela dos valores do repasse tem as linhas de Equipe › Nova regra (os tipos do cadastro e as naturezas que o
/// cadastro não tem com o mesmo nome), e a célula sem regra nenhuma diz que fica fora do repasse. Dados inventados.
/// </summary>
public class TabelaDoRepassePorNaturezaTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly ColunaDoRepasse Particular = new(null, "Particular", false);
    private static readonly ColunaDoRepasse Guia = new(Guid.NewGuid(), "Convênio Fictício A", true);
    private static readonly M.TipoNaTabela ConsultaClinica = new(Guid.NewGuid(), "Consulta clínica", TipoDeAgendamento.Consulta, "10101012");
    private static readonly M.TipoNaTabela Retorno = new(Guid.NewGuid(), "Retorno", TipoDeAgendamento.Retorno, null);

    private static IReadOnlyList<M.TipoNaTabela> Tipos => M.ComAsNaturezas([ConsultaClinica, Retorno]);

    [Fact]
    public void As_linhas_sao_as_da_nova_regra_com_a_consulta_e_sem_repetir_o_nome_do_cadastro()
    {
        var linhas = M.Montar(Profissional, [], [Particular], Tipos, [], Hoje);

        linhas.Select(l => l.Nome).Should().BeEquivalentTo(["Todos os atendimentos", "Consulta", "Consulta clínica", "Retorno", "Exame", "Sessão"]);
        linhas.Single(l => l.Nome == "Consulta").Chave.Should().Be(EscolhaDoProcedimento.DaNatureza(TipoDeAgendamento.Consulta), "a mesma escolha da Nova regra");
        // Prova negativa: o "Retorno" do cadastro já responde pela natureza; não ganha uma segunda linha.
        linhas.Count(l => l.Nome == "Retorno").Should().Be(1);
        linhas.Single(l => l.Nome == "Retorno").Chave.Should().Be(EscolhaDoProcedimento.DoTipo(Retorno.Id!.Value));
    }

    [Fact]
    public void O_valor_da_consulta_vira_regra_por_natureza_e_vale_em_cinza_na_consulta_do_cadastro()
    {
        var consulta = Tipos.Single(t => t.Nome == "Consulta");

        var nova = M.Mudar([], Profissional, consulta, Particular, "90", Hoje, Renata, Agora).Nova!;

        nova.TipoDoAtendimento.Should().Be(TipoDeAgendamento.Consulta);
        nova.TipoDeAtendimentoId.Should().BeNull();
        nova.Origem.Should().Be(OrigemDaRegra.Particular);
        var linhas = M.Montar(Profissional, [nova], [Particular], Tipos, [], Hoje);
        linhas.Single(l => l.Nome == "Consulta").Celula(null)!.Propria.Should().BeTrue();
        var doCadastro = linhas.Single(l => l.Nome == "Consulta clínica").Celula(null)!;
        doCadastro.Propria.Should().BeFalse("a regra é da natureza, não do tipo do cadastro");
        doCadastro.Apoio.Should().Be("como Consulta");
        // Prova negativa: a natureza Consulta não alcança o Retorno.
        linhas.Single(l => l.Nome == "Retorno").Celula(null)!.Valor.Should().BeNull();
    }

    [Fact]
    public void Na_guia_a_linha_da_natureza_so_le_e_recusa_com_a_frase_do_codigo()
    {
        var consulta = Tipos.Single(t => t.Nome == "Consulta");
        var celula = M.Montar(Profissional, [], [Guia], Tipos, [], Hoje).Single(l => l.Nome == "Consulta").Celula(Guia.ConvenioId)!;

        celula.Editavel.Should().BeFalse();
        celula.PorQueNao.Should().Contain("código TUSS");
        var mudar = () => M.Mudar([], Profissional, consulta, Guia, "40%", Hoje, Renata, Agora);
        mudar.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
    }

    [Fact]
    public void A_celula_sem_regra_diz_que_fica_fora_e_a_herdada_diz_de_onde_vem()
    {
        var semRegra = M.Montar(Profissional, [], [Particular], Tipos, [], Hoje).Single(l => l.Nome == "Retorno").Celula(null)!;
        semRegra.EmFrase().Should().Be("sem regra: fica fora do repasse");

        var geral = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, null, TipoDeRepasse.Percentual, 50m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), OrigemDaRegra.Particular, null, CalculoDoParticular.Liquido, null), Renata, Agora);
        var herdada = M.Montar(Profissional, [geral], [Particular], Tipos, [], Hoje).Single(l => l.Nome == "Retorno").Celula(null)!;
        // Prova negativa: com regra de cima, a frase segue dizendo que vem de outra regra.
        herdada.EmFrase().Should().Be("50% regra geral (vem de outra regra)");
    }
}
