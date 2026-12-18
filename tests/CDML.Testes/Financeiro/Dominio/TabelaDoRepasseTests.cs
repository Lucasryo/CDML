using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;
using M = CDML.Aplicacao.Financeiro.Repasses.MontagemDaTabelaDoRepasse;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v121: a tabela dos valores do repasse (dono, 17/12/2026). A célula vazia mostra em cinza o que o motor usaria; mudar a célula
/// encerra a regra própria na véspera e cria a de hoje, com a mesma base. Dados inventados.
/// </summary>
public class TabelaDoRepasseTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly Guid ConvenioA = Guid.NewGuid();
    private static readonly ColunaDoRepasse Particular = new(null, "Particular", false);
    private static readonly ColunaDoRepasse Guia = new(ConvenioA, "Convênio Fictício A", true);
    private static readonly M.TipoNaTabela Consulta = new(Guid.NewGuid(), "Consulta clínica", TipoDeAgendamento.Consulta, "10101012");
    private static readonly M.TipoNaTabela SemCodigo = new(Guid.NewGuid(), "Retorno", TipoDeAgendamento.Retorno, null);

    private static RegraDeRepasse Geral(decimal percentual, Guid? convenio = null) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, convenio, null, null, TipoDeRepasse.Percentual, percentual, BaseDoRepasse.Recebido,
            new DateOnly(2026, 1, 1), convenio is null ? OrigemDaRegra.Particular : OrigemDaRegra.Convenio, null, CalculoDoParticular.Liquido, null), Renata, Agora);

    [Theory]
    [InlineData("40%", TipoDeRepasse.Percentual, 40)]
    [InlineData("150", TipoDeRepasse.ValorFixoPorAtendimento, 150)]
    [InlineData("R$ 150,50", TipoDeRepasse.ValorFixoPorAtendimento, 150.5)]
    public void Le_o_percentual_e_o_valor_por_atendimento_no_particular(string texto, TipoDeRepasse tipo, decimal valor) =>
        M.LerValor(texto, noParticular: true).Should().Be((tipo, valor));

    [Fact]
    public void No_convenio_o_valor_em_reais_e_por_item_e_o_vazio_tira_o_valor()
    {
        M.LerValor("150", noParticular: false).Should().Be((TipoDeRepasse.ValorFixo, 150m));
        M.LerValor("  ", noParticular: true).Should().BeNull();
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("10,555")]
    [InlineData("101%")]
    public void Recusa_o_que_nao_e_valor_com_a_frase_do_campo(string texto)
    {
        var ler = () => M.LerValor(texto, noParticular: true);
        ler.Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("valor");
    }

    [Fact]
    public void Celula_vazia_mostra_em_cinza_a_regra_que_vale_e_a_propria_em_preto()
    {
        var propria = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, Consulta.Nome, TipoDeRepasse.ValorFixoPorAtendimento, 80m,
            BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), OrigemDaRegra.Particular, null, CalculoDoParticular.Liquido, Consulta.Id), Renata, Agora);
        var linhas = M.Montar(Profissional, [Geral(50m), propria], [Particular], [Consulta, SemCodigo], [], Hoje);

        var consulta = linhas.Single(l => l.Chave == $"tipo:{Consulta.Id:N}").Celula(null)!;
        consulta.Propria.Should().BeTrue();
        consulta.Valor.Should().Be(Dinheiro.Formatar(80m));
        consulta.ParaEditar.Should().Be("80,00");

        var retorno = linhas.Single(l => l.Chave == $"tipo:{SemCodigo.Id:N}").Celula(null)!;
        retorno.Propria.Should().BeFalse();
        retorno.Valor.Should().Be("50%");
        retorno.Apoio.Should().Be("regra geral");
        retorno.Editavel.Should().BeTrue();

        // Prova negativa: sem a geral, a célula diz que nada vale.
        M.Montar(Profissional, [propria], [Particular], [SemCodigo], [], Hoje)[1].Celula(null)!.Apoio.Should().Be("sem regra");
    }

    [Fact]
    public void Mudar_encerra_a_propria_na_vespera_e_cria_a_de_hoje()
    {
        var geral = Geral(40m);

        var mudanca = M.Mudar([geral], Profissional, null, Particular, "50%", Hoje, Renata, Agora);

        mudanca.Encerrada.Should().BeSameAs(geral);
        geral.VigenteAte.Should().Be(Hoje.AddDays(-1));
        mudanca.Nova!.VigenteDe.Should().Be(Hoje);
        mudanca.Nova.Tipo.Should().Be(TipoDeRepasse.Percentual);
        mudanca.Nova.Valor.Should().Be(50m);
        mudanca.Nova.EhGeral.Should().BeTrue();
    }

    [Fact]
    public void Vale_desde_um_dia_passado_fecha_a_de_antes_na_vespera_dele_e_o_futuro_e_recusado()
    {
        var dia1 = new DateOnly(2026, 11, 1);
        M.ValeDesde(null, Hoje).Should().Be(Hoje, "vazio vale de hoje");
        M.ValeDesde(dia1, Hoje).Should().Be(dia1);
        var futuro = () => M.ValeDesde(Hoje.AddDays(1), Hoje);
        futuro.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "valeDesde" && e.Message.Contains("12/11/2026", StringComparison.Ordinal));

        var geral = Geral(40m);
        var mudanca = M.Mudar([geral], Profissional, null, Particular, "50%", M.ValeDesde(dia1, Hoje), Renata, Agora);

        geral.VigenteAte.Should().Be(new DateOnly(2026, 10, 31));
        mudanca.Nova!.VigenteDe.Should().Be(dia1);

        // Prova negativa: um valor próprio que começou depois do "Vale desde" não é atropelado; a frase diz o dia dele.
        var doDia5 = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, null, TipoDeRepasse.Percentual, 45m, BaseDoRepasse.Recebido,
            new DateOnly(2026, 11, 5), OrigemDaRegra.Particular, null, CalculoDoParticular.Liquido, null), Renata, Agora);
        var antes = () => M.Mudar([doDia5], Profissional, null, Particular, "50%", dia1, Renata, Agora);
        antes.Should().Throw<RegraVioladaException>().WithMessage("*05/11/2026*Vale desde*");
        M.Mudar([doDia5], Profissional, null, Particular, "50%", Hoje, Renata, Agora).Nova!.VigenteDe.Should().Be(Hoje);
    }

    [Fact]
    public void O_mesmo_valor_nao_muda_nada_e_o_tipo_sem_regra_propria_ganha_a_dele()
    {
        var geral = Geral(40m);
        M.Mudar([geral], Profissional, null, Particular, "40%", Hoje, Renata, Agora).Should().Be(new M.MudancaDaCelula(null, null));
        geral.VigenteAte.Should().BeNull();

        var doTipo = M.Mudar([geral], Profissional, Consulta, Particular, "80", Hoje, Renata, Agora);
        doTipo.Encerrada.Should().BeNull();
        geral.VigenteAte.Should().BeNull();
        doTipo.Nova!.TipoDeAtendimentoId.Should().Be(Consulta.Id);
        doTipo.Nova.Tipo.Should().Be(TipoDeRepasse.ValorFixoPorAtendimento);
    }

    [Fact]
    public void Na_guia_o_valor_vai_pelo_codigo_e_o_tipo_sem_codigo_e_recusado()
    {
        var naGuia = M.Mudar([Geral(60m, ConvenioA)], Profissional, Consulta, Guia, "40%", Hoje, Renata, Agora);
        naGuia.Nova!.CodigoDoProcedimento.Should().Be("10101012");
        naGuia.Nova.ConvenioId.Should().Be(ConvenioA);
        naGuia.Nova.TipoDeAtendimentoId.Should().BeNull();

        var semCodigo = () => M.Mudar([], Profissional, SemCodigo, Guia, "40%", Hoje, Renata, Agora);
        semCodigo.Should().Throw<RegraVioladaException>().WithMessage("*código TUSS*");
        M.Montar(Profissional, [Geral(60m, ConvenioA)], [Guia], [SemCodigo], [], Hoje)[1].Celula(ConvenioA)!.Editavel.Should().BeFalse();
    }

    [Fact]
    public void Pacote_so_le_e_aponta_a_linha_da_sessao()
    {
        var sessao = new M.TipoNaTabela(Guid.NewGuid(), "Sessão de psicoterapia", TipoDeAgendamento.Sessao, null);
        var pacote = new M.PacoteNaTabela(Guid.NewGuid(), "Pacote de 10 sessões", TipoDeAgendamento.Sessao, null, sessao.Id);

        var linha = M.Montar(Profissional, [Geral(50m)], [Particular, Guia], [sessao], [pacote], Hoje).Single(l => l.Grupo == GrupoDeServicos.Pacotes);

        linha.Celula(null)!.Editavel.Should().BeFalse();
        linha.Celula(null)!.Valor.Should().Be("50%");
        linha.Celula(null)!.PorQueNao.Should().Contain("Sessão de psicoterapia");
        linha.Celula(ConvenioA)!.PorQueNao.Should().Be("O pacote é só do particular.");
    }
}
